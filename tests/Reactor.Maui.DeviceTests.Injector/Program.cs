using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using Windows.UI.Input.Preview.Injection;

// Protocol, one line per command on stdin, one reply line per event on stdout (numbers invariant):
//   gesture <id> <stepMs> <contacts> <frames> <keep 0|1> <window> x y x y ...   (frames × contacts screen points,
//     physical px; window: the handle of the app window the gesture is for, 0 for the one given at start)
//     the first frame presses, each later one follows stepMs after the one before; without keep, the release follows one
//     step after the last frame. Replies "moved <id> <maxGapMs> <qpc per frame…>" after the last move, and "released <id>
//     <maxGapMs> <qpc>" after the release (the largest interval between two injections, press to release).
//   up <id>   releases a kept gesture (its last frame is repeated every 16 ms until then, for at most 10 s).
//   A gesture that can't go on (a bad command, an injection that threw, no valid target window, the target gone, a window
//   in front that isn't the target's or one it owns, no window in front for 3 checks, the hold's 10 s cap) is released (cancelled once pressed) and answered "error <id> <reason>" instead of its later replies.
// Arguments: <app pid> <app window handle>. The injector ends, releasing any contact it holds, when its input ends (the
// app closed it or died) or when the app's process exits; the app also puts it in a kill-on-close job object.
// The shared memory "Local\ReactorTouchInjector-<parent pid>" holds the current gesture's id, press and release QPC, so
// the app can read, at any moment and without a reply, whether its contacts are down.
[DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(nint value);
[DllImport("user32.dll")] static extern bool IsWindow(nint window);
[DllImport("user32.dll")] static extern nint GetForegroundWindow();
[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint processId);
[DllImport("user32.dll")] static extern nint GetAncestor(nint window, uint flags);
SetProcessDpiAwarenessContext(-4); // per-monitor aware v2: the points are physical pixels, as the app computes them

var parent = args.Length > 0 ? args[0] : "0";
var appPid = uint.TryParse(parent, System.Globalization.CultureInfo.InvariantCulture, out var parsedPid) ? parsedPid : 0;
var appWindow = args.Length > 1 && long.TryParse(args[1], System.Globalization.CultureInfo.InvariantCulture, out var parsedWindow) ? (nint)parsedWindow : 0;
const double HoldCapMs = 10_000;
// Set when the app is gone (its input ended, or its process exited): every loop releases and the process ends.
var ending = new CancellationTokenSource();
if (appPid != 0)
{
    new Thread(() =>
    {
        try
        {
            using var app = Process.GetProcessById((int)appPid);
            app.WaitForExit();
        }
        catch (ArgumentException)
        {
            // Already gone.
        }
        ending.Cancel();
    }) { IsBackground = true, Name = "app watch" }.Start();
}
using var shared = MemoryMappedFile.CreateOrOpen($"Local\\ReactorTouchInjector-{parent}", 64);
using var state = shared.CreateViewAccessor();
var injector = InputInjector.TryCreate() ?? throw new InvalidOperationException("InputInjector.TryCreate returned null");
var commands = new System.Collections.Concurrent.BlockingCollection<string>();
new Thread(() =>
{
    while (Console.In.ReadLine() is { } line) commands.Add(line);
    commands.CompleteAdding();
    ending.Cancel();
}) { IsBackground = true }.Start();
Console.Out.WriteLine("ready");
Console.Out.Flush();

const InjectedInputPointerOptions Contact = InjectedInputPointerOptions.InRange | InjectedInputPointerOptions.InContact;
static InjectedInputTouchInfo Info(uint id, (int X, int Y) p, InjectedInputPointerOptions options) => new()
{
    Contact = new InjectedInputRectangle { Left = 2, Right = 2, Top = 2, Bottom = 2 },
    PointerInfo = new InjectedInputPointerInfo
    {
        PointerId = id,
        PointerOptions = options,
        PixelLocation = new InjectedInputPoint { PositionX = p.X, PositionY = p.Y },
    },
    Pressure = 1.0,
    TouchParameters = InjectedInputTouchParameters.Pressure | InjectedInputTouchParameters.Contact,
};

// Why the gesture can't go on now (null: it can; PR #43 verification round 1). The target is the gesture's window, or the
// one given at start; without a valid one the gesture fails closed. The window in front must be the target's or one it
// owns (a popup, a flyout: the same root owner) and belong to the app: another window of the app in front cancels too.
// No window in front (an activation handing over) is unknown: it cancels only after MissingFrontLimit checks in a row.
const int MissingFrontLimit = 3;
const uint GA_ROOTOWNER = 3;
string? Stop(nint window, ref int missingFront)
{
    if (ending.IsCancellationRequested) return "the app is gone";
    if (window == 0) window = appWindow;
    if (window == 0 || !IsWindow(window)) return window == 0 ? "no target window" : "the app's window is gone";
    var front = GetForegroundWindow();
    if (front == 0)
        return ++missingFront >= MissingFrontLimit ? $"no window in front for {MissingFrontLimit} checks" : null;
    missingFront = 0;
    GetWindowThreadProcessId(front, out var owner);
    if (owner != appPid) return "another process's window is in front";
    return GetAncestor(front, GA_ROOTOWNER) == GetAncestor(window, GA_ROOTOWNER) ? null : "another window of the app is in front";
}

void Reply(string line)
{
    Console.Out.WriteLine(line);
    Console.Out.Flush();
}

try
{
    foreach (var line in commands.GetConsumingEnumerable(ending.Token))
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts is not ["gesture", ..]) continue;
        if (parts.Length < 2 || !long.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var id))
        {
            Reply("error 0 a gesture without an id");
            continue;
        }
        try
        {
            Run(id, parts);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Reply($"error {id} {e.GetType().Name}: {e.Message.ReplaceLineEndings(" ")}");
        }
    }
}
catch (OperationCanceledException)
{
}
return;

void Run(long id, string[] parts)
{
    var stepMs = double.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
    var contacts = int.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture);
    var count = int.Parse(parts[4], System.Globalization.CultureInfo.InvariantCulture);
    var keep = parts[5] == "1";
    var window = (nint)long.Parse(parts[6], System.Globalization.CultureInfo.InvariantCulture);
    var frames = new (int X, int Y)[count][];
    for (var f = 0; f < count; f++)
    {
        frames[f] = new (int, int)[contacts];
        for (var c = 0; c < contacts; c++)
        {
            var at = 7 + (f * contacts + c) * 2;
            frames[f][c] = (int.Parse(parts[at], System.Globalization.CultureInfo.InvariantCulture), int.Parse(parts[at + 1], System.Globalization.CultureInfo.InvariantCulture));
        }
    }
    var missingFront = 0;
    if (Stop(window, ref missingFront) is { } before)
    {
        Reply($"error {id} {before}");
        return;
    }
    void Frame((int X, int Y)[] points, InjectedInputPointerOptions options) =>
        injector.InjectTouchInput([.. points.Select((p, i) => Info((uint)i + 1, p, options))]);

    injector.InitializeTouchInjection(InjectedInputVisualizationMode.None);
    var times = new long[count];
    var maxGap = 0.0;
    var last = 0L;
    var pressed = false;
    void Tick(long now)
    {
        if (last != 0) maxGap = Math.Max(maxGap, Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
        last = now;
    }
    // Up in the shared state first: from then on the app doesn't count the contacts as down.
    void Lift(bool cancel)
    {
        var up = Stopwatch.GetTimestamp();
        state.Write(16, up);
        Frame(frames[^1], InjectedInputPointerOptions.PointerUp | (cancel ? InjectedInputPointerOptions.Canceled : InjectedInputPointerOptions.None));
        Tick(Stopwatch.GetTimestamp());
        pressed = false;
        if (!cancel) Reply(FormattableString.Invariant($"released {id} {maxGap:0.0} {up}"));
    }
    try
    {
        // Press time and release cleared before the id changes: the app never reads the previous gesture's times as this one's.
        state.Write(8, 0L);
        state.Write(16, 0L);
        state.Write(0, id);
        Frame(frames[0], InjectedInputPointerOptions.PointerDown | Contact | InjectedInputPointerOptions.New);
        pressed = true;
        times[0] = Stopwatch.GetTimestamp();
        state.Write(8, times[0]);
        Tick(times[0]);
        for (var f = 1; f < count; f++)
        {
            while (Stopwatch.GetElapsedTime(times[f - 1]).TotalMilliseconds < stepMs) Thread.Sleep(1);
            if (Stop(window, ref missingFront) is { } why)
            {
                Lift(cancel: true);
                Reply($"error {id} {why} (frame {f})");
                return;
            }
            Frame(frames[f], InjectedInputPointerOptions.Update | Contact);
            times[f] = Stopwatch.GetTimestamp();
            Tick(times[f]);
        }
        Reply(FormattableString.Invariant($"moved {id} {maxGap:0.0} {string.Join(' ', times)}"));
        if (keep)
        {
            // Held until the app says up: the last frame again every 16 ms, so the contact is never left without one.
            var held = Stopwatch.GetTimestamp();
            while (true)
            {
                string? why = Stop(window, ref missingFront);
                if (why is null && Stopwatch.GetElapsedTime(held).TotalMilliseconds > HoldCapMs) why = $"held past {HoldCapMs:0} ms";
                if (why is not null)
                {
                    Lift(cancel: true);
                    Reply($"error {id} {why}");
                    return;
                }
                if (commands.TryTake(out var next, 16))
                {
                    if (next.StartsWith("up ", StringComparison.Ordinal)) break;
                    continue;
                }
                Frame(frames[^1], InjectedInputPointerOptions.Update | Contact);
                Tick(Stopwatch.GetTimestamp());
            }
        }
        else
        {
            while (Stopwatch.GetElapsedTime(last).TotalMilliseconds < stepMs) Thread.Sleep(1);
        }
        Lift(cancel: false);
    }
    finally
    {
        if (pressed)
        {
            try
            {
                Lift(cancel: true);
            }
            catch (Exception)
            {
                // The injection itself failed: nothing more to release.
            }
        }
        injector.UninitializeTouchInjection();
    }
}
