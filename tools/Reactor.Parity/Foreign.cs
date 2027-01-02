using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>PR3/N6 (V-5): is something other than the app in front at an observation? Each platform's own notion of the
/// foreground: Android's focused window's package, iOS's active app and any alert, Mac Catalyst's frontmost process,
/// Windows' foreground window's process. Returns null when the app is in front, else what is.</summary>
public static partial class Foreign
{
    /// <summary>The device a run drives (adb -s / simctl), set by the mode from --udid.</summary>
    public static string? DeviceUdid { get; set; }

    public static string? Detect(AppiumDriver d, PlatformKind p, string appId, string? udid, int? appPid)
    {
        try
        {
            switch (p)
            {
                case PlatformKind.Android:
                {
                    // dumpsys sometimes answers without an mCurrentFocus line (run 53244691588: "foreign window … : " at 3
                    // observations, one in calibration), or with mCurrentFocus=null mid-transition: asked again, and if it
                    // never names a window it is a detector error (fail closed), never a foreign window
                    var focus = "";
                    for (var i = 0; i < 5; i++)
                    {
                        if (i > 0) Thread.Sleep(400);
                        focus = (Run("adb", $"{(udid is null ? "" : $"-s {udid} ")}shell dumpsys window").Split('\n').FirstOrDefault(l => l.Contains("mCurrentFocus")) ?? "").Trim();
                        if (focus.Length > 0 && !focus.EndsWith("=null", StringComparison.Ordinal)) break;
                    }
                    if (focus.Length == 0 || focus.EndsWith("=null", StringComparison.Ordinal)) return $"detector error: dumpsys named no focused window ({(focus.Length == 0 ? "no mCurrentFocus line" : focus)}; fail closed)";
                    return focus.Contains(appId, StringComparison.Ordinal) ? null : focus;
                }
                case PlatformKind.Ios:
                {
                    var info = d.ExecuteScript("mobile: activeAppInfo") as IDictionary<string, object>;
                    var bundle = info?.TryGetValue("bundleId", out var b) == true ? b?.ToString() : null;
                    if (bundle != appId) return $"active app {bundle}";
                    try { var text = d.ExecuteScript("mobile: alert", new Dictionary<string, object> { ["action"] = "getText" }); return text is null ? null : $"alert: {text}"; }
                    catch (WebDriverException) { return null; }
                }
                case PlatformKind.MacCatalyst:
                {
                    // System Events sometimes names no frontmost process for a moment (run 53224664399: "frontmost " at
                    // 4 observations in ~40 sessions); an empty answer is asked again, and if it stays empty it is a
                    // detector error (fail closed), never a foreign window
                    var front = "";
                    for (var i = 0; i < 5 && front.Length == 0; i++)
                    {
                        if (i > 0) Thread.Sleep(400);
                        front = Run("osascript", "-e \"tell application \\\"System Events\\\" to get bundle identifier of first application process whose frontmost is true\"").Trim();
                    }
                    if (front.Length == 0) return "detector error: System Events named no frontmost process (fail closed)";
                    if (front != appId) return $"frontmost {front}";
                    // rev 3.1 (H3): the dialog's owner and its text, so only the runner agent's prompt ("hosted-compute-")
                    // can match PK1's allowlist; an app-named prompt is an assertion
                    var dialogs = Run("osascript", MacDialogScript(appId).SelectMany(line => new[] { "-e", line })).Trim();
                    return dialogs.Length > 0 && !dialogs.StartsWith("execution error", StringComparison.Ordinal) ? $"dialog in {dialogs}" : null;
                }
                default:
                {
                    if (!OperatingSystem.IsWindows()) return null;
                    var hwnd = GetForegroundWindow();
                    GetWindowThreadProcessId(hwnd, out var pid);
                    if (appPid is not { } app) return "detector error: the app's process is unknown (fail closed)";
                    if (pid != app) return $"foreground pid {pid} ({SafeName((int)pid)})";
                    // A system alert needn't take the foreground (the foreground lock; V-5 run 53171677888: shown 10/10,
                    // foreground 0/10), so also: any other process's visible window above the app's and over it.
                    return WindowAbove(app);
                }
            }
        }
        catch (Exception ex) { return $"detector error: {ex.Message.Split('\n')[0]}"; }
    }

    /// <summary>Walks the z-order from the top to the app's first visible top-level window; any visible, uncloaked,
    /// non-minimized window of another process before it whose rectangle overlaps the app's is reported.</summary>
    static string? WindowAbove(int appPid)
    {
        var above = new List<IntPtr>();
        for (var h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2 /* GW_HWNDNEXT */))
        {
            if (!Showing(h)) continue;
            GetWindowThreadProcessId(h, out var pid);
            if (pid != appPid) { above.Add(h); continue; }
            var app = Bounds(h);
            foreach (var w in above)
            {
                var r = Bounds(w);
                var ix = Math.Min(app.Right, r.Right) - Math.Max(app.Left, r.Left);
                var iy = Math.Min(app.Bottom, r.Bottom) - Math.Max(app.Top, r.Top);
                if (ix <= 0 || iy <= 0) continue;
                GetWindowThreadProcessId(w, out var wp);
                return $"window above the app: pid {wp} ({SafeName((int)wp)}) {r.Right - r.Left}x{r.Bottom - r.Top} at {r.Left},{r.Top}";
            }
            return null;
        }
        return null;
    }

    /// <summary>The visible frame (DWMWA_EXTENDED_FRAME_BOUNDS): a maximized window's GetWindowRect reaches 8 px past
    /// the work area, under the taskbar.</summary>
    static Rect Bounds(IntPtr h)
    {
        if (DwmGetWindowAttribute(h, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out Rect r, Marshal.SizeOf<Rect>()) == 0) return r;
        GetWindowRect(h, out r);
        return r;
    }

    static bool Showing(IntPtr h)
    {
        if (!IsWindowVisible(h) || IsIconic(h)) return false;
        return DwmGetWindowAttribute(h, 14 /* DWMWA_CLOAKED */, out int cloaked, sizeof(int)) != 0 || cloaked == 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetTopWindow(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(IntPtr hWnd, uint attribute, out int value, int size);

    [LibraryImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static partial int DwmGetWindowAttribute(IntPtr hWnd, uint attribute, out Rect value, int size);

    internal static int? ProcessOf(IntPtr hwnd) { GetWindowThreadProcessId(hwnd, out var pid); return pid == 0 ? null : (int)pid; }

    static string SafeName(int pid) { try { return Process.GetProcessById(pid).ProcessName; } catch { return "?"; } }

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    /// <summary>Bounded: an injected window (a message box, notepad) can inherit the output pipe and keep it open, so the
    /// output is read asynchronously and the wait is capped (the first Windows V-5 run hung on ReadToEnd).</summary>
    // every visible process's dialog windows, as "<process>: <its static texts> ; " (rev 3.1, H3) — but the app's own:
    // an in-app alert is behaviour, compared by the oracles (PK3; rev 3.2)
    static string[] MacDialogScript(string appId) =>
    [
        "set out to \"\"",
        "tell application \"System Events\"",
        $"repeat with p in (every process whose visible is true and bundle identifier is not \"{appId.Replace("\"", "", StringComparison.Ordinal)}\")",
        "repeat with w in (windows of p)",
        "try",
        "if subrole of w is \"AXDialog\" then set out to out & (name of p) & \": \" & ((value of every static text of w) as text) & \" ; \"",
        "end try",
        "end repeat",
        "end repeat",
        "end tell",
        "return out",
    ];

    internal static string Run(string file, string args) => Run(new ProcessStartInfo(file, args));

    internal static string Run(string file, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(file);
        foreach (var a in args) psi.ArgumentList.Add(a);
        return Run(psi);
    }

    /// <summary>The exit code and the output (rev 3.2, J4: a theme switch must succeed, not just print).</summary>
    internal static (int Exit, string Output) RunWithExit(string file, IEnumerable<string> args)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var proc = Process.Start(psi)!;
            var stdout = proc.StandardOutput.ReadToEndAsync();
            var stderr = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(30000)) { try { proc.Kill(entireProcessTree: true); } catch { } return (-1, "timed out after 30 s"); }
            return (proc.ExitCode, stdout.Result + stderr.Result);
        }
        catch (Exception ex) { return (-1, "error: " + ex.Message); }
    }

    static string Run(ProcessStartInfo psi)
    {
        try
        {
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.UseShellExecute = false;
            using var proc = new Process { StartInfo = psi };
            var sb = new System.Text.StringBuilder();
            proc.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (sb) sb.AppendLine(e.Data); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (sb) sb.AppendLine(e.Data); };
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            if (!proc.WaitForExit(15000)) { lock (sb) sb.AppendLine("(still running after 15 s; not waited for)"); }
            // the timed wait doesn't wait for the redirected output to drain; this does (run 53282773000: Mac PX1 read an
            // empty answer from an osascript that had answered)
            else proc.WaitForExit();
            lock (sb) return sb.ToString();
        }
        catch (Exception ex) { return "error: " + ex.Message; }
    }

    /// <summary>V-5's injections: a foreground change (another app brought to the front) and a system alert from another
    /// process. Returns what was done, for the record.</summary>
    public static string Inject(PlatformKind p, string kind, string? udid)
    {
        var adb = $"{(udid is null ? "" : $"-s {udid} ")}";
        return (p, kind) switch
        {
            (PlatformKind.Android, "foreground") => Run("adb", adb + "shell am start -a android.settings.SETTINGS"),
            (PlatformKind.Android, "alert") => Run("adb", adb + "shell am start -a android.intent.action.DELETE -d package:com.android.chrome"),
            (PlatformKind.Ios, "foreground") => Run("xcrun", $"simctl launch {udid ?? "booted"} com.apple.Preferences"),
            (PlatformKind.Ios, "alert") => Run("xcrun", $"simctl openurl {udid ?? "booted"} tel:5551234"),
            (PlatformKind.MacCatalyst, "foreground") => Run("open", "-a TextEdit"),
            (PlatformKind.MacCatalyst, "alert") => Run("sh", "-c \"osascript -e 'tell application \\\"System Events\\\" to display dialog \\\"parity V-5\\\" giving up after 20' >/dev/null 2>&1 &\""),
            (_, "foreground") => Run("cmd", "/c start notepad"),
            _ => WindowsAlert(),
        };
    }

    const string AlertTitle = "parity V-5";

    /// <summary>A message box owned by another process, top-most (the first attempt, a WPF MessageBox from a detached
    /// powershell with nested quoting, never appeared). The script is a file, the box a WinForms MessageBox with
    /// ServiceNotification (top-most, on the interactive desktop); whether it showed is checked by its window title.</summary>
    static string WindowsAlert()
    {
        var script = Path.Combine(Path.GetTempPath(), "parity-v5-alert.ps1");
        File.WriteAllText(script, "Add-Type -AssemblyName System.Windows.Forms\n"
            + $"[System.Windows.Forms.MessageBox]::Show('An alert from another process', '{AlertTitle}', 'OK', 'Information', 'Button1', 'ServiceNotification') | Out-Null\n");
        Process.Start(new ProcessStartInfo("powershell", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"") { UseShellExecute = false, CreateNoWindow = true });
        for (int i = 0; i < 20; i++)
        {
            if (OperatingSystem.IsWindows() && FindWindowW(null, AlertTitle) != IntPtr.Zero) return "alert window shown";
            Thread.Sleep(500);
        }
        return "alert window NOT found";
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr FindWindowW(string? lpClassName, string lpWindowName);

    /// <summary>Undoes an injection so the next one starts clean.</summary>
    public static void Clear(PlatformKind p, string? udid)
    {
        switch (p)
        {
            case PlatformKind.Android: Run("adb", $"{(udid is null ? "" : $"-s {udid} ")}shell input keyevent KEYCODE_BACK"); break;
            case PlatformKind.MacCatalyst: Run("osascript", "-e \"tell application \\\"TextEdit\\\" to quit saving no\""); Run("pkill", "-f \"display dialog\""); break;
            case PlatformKind.Windows:
                foreach (var pr in Process.GetProcessesByName("notepad").Concat(Process.GetProcessesByName("powershell").Where(pr => pr.MainWindowTitle == AlertTitle)))
                { try { pr.Kill(); } catch { } }
                if (OperatingSystem.IsWindows() && FindWindowW(null, AlertTitle) is var h && h != IntPtr.Zero) PostMessageW(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
                break;
        }
    }
}
