using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using Windows.UI.Input.Preview.Injection;

// Protocol, one line per command on stdin, one reply line per event on stdout (numbers invariant):
//   gesture <id> <stepMs> <contacts> <frames> <keep 0|1> x y x y ...   (frames × contacts screen points, physical px)
//     the first frame presses, each later one follows stepMs after the one before; without keep, the release follows one
//     step after the last frame. Replies "moved <id> <maxGapMs> <qpc per frame…>" after the last move, and "released <id>
//     <maxGapMs> <qpc>" after the release (the largest interval between two injections, press to release).
//   up <id>   releases a kept gesture (its last frame is repeated every 16 ms until then).
// The shared memory "Local\ReactorTouchInjector-<parent pid>" holds the current gesture's id, press and release QPC, so
// the app can read, at any moment and without a reply, whether its contacts are down.
[DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(nint value);
SetProcessDpiAwarenessContext(-4); // per-monitor aware v2: the points are physical pixels, as the app computes them

var parent = args.Length > 0 ? args[0] : "0";
using var shared = MemoryMappedFile.CreateOrOpen($"Local\\ReactorTouchInjector-{parent}", 64);
using var state = shared.CreateViewAccessor();
var injector = InputInjector.TryCreate() ?? throw new InvalidOperationException("InputInjector.TryCreate returned null");
var commands = new System.Collections.Concurrent.BlockingCollection<string>();
new Thread(() =>
{
    while (Console.In.ReadLine() is { } line) commands.Add(line);
    commands.CompleteAdding();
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

foreach (var line in commands.GetConsumingEnumerable())
{
    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    if (parts is not ["gesture", ..]) continue;
    var id = long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
    var stepMs = double.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
    var contacts = int.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture);
    var count = int.Parse(parts[4], System.Globalization.CultureInfo.InvariantCulture);
    var keep = parts[5] == "1";
    var frames = new (int X, int Y)[count][];
    for (var f = 0; f < count; f++)
    {
        frames[f] = new (int, int)[contacts];
        for (var c = 0; c < contacts; c++)
        {
            var at = 6 + (f * contacts + c) * 2;
            frames[f][c] = (int.Parse(parts[at], System.Globalization.CultureInfo.InvariantCulture), int.Parse(parts[at + 1], System.Globalization.CultureInfo.InvariantCulture));
        }
    }
    void Frame((int X, int Y)[] points, InjectedInputPointerOptions options) =>
        injector.InjectTouchInput([.. points.Select((p, i) => Info((uint)i + 1, p, options))]);

    injector.InitializeTouchInjection(InjectedInputVisualizationMode.None);
    var times = new long[count];
    var maxGap = 0.0;
    var last = 0L;
    void Tick(long now)
    {
        if (last != 0) maxGap = Math.Max(maxGap, Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
        last = now;
    }
    try
    {
        // Press time and release cleared before the id changes: the app never reads the previous gesture's times as this one's.
        state.Write(8, 0L);
        state.Write(16, 0L);
        state.Write(0, id);
        Frame(frames[0], InjectedInputPointerOptions.PointerDown | Contact | InjectedInputPointerOptions.New);
        times[0] = Stopwatch.GetTimestamp();
        state.Write(8, times[0]);
        Tick(times[0]);
        for (var f = 1; f < count; f++)
        {
            while (Stopwatch.GetElapsedTime(times[f - 1]).TotalMilliseconds < stepMs) Thread.Sleep(1);
            Frame(frames[f], InjectedInputPointerOptions.Update | Contact);
            times[f] = Stopwatch.GetTimestamp();
            Tick(times[f]);
        }
        Console.Out.WriteLine(FormattableString.Invariant($"moved {id} {maxGap:0.0} {string.Join(' ', times)}"));
        Console.Out.Flush();
        if (keep)
        {
            // Held until the app says up: the last frame again every 16 ms, so the contact is never left without one.
            while (true)
            {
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
        // Up in the shared state first: from here on the app doesn't count the contacts as down.
        var up = Stopwatch.GetTimestamp();
        state.Write(16, up);
        Frame(frames[^1], InjectedInputPointerOptions.PointerUp);
        Tick(Stopwatch.GetTimestamp());
        Console.Out.WriteLine(FormattableString.Invariant($"released {id} {maxGap:0.0} {up}"));
        Console.Out.Flush();
    }
    finally
    {
        injector.UninitializeTouchInjection();
    }
}
