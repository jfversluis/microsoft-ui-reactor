using System.Runtime.InteropServices;

namespace Reactor.Maui.DeviceTests;

// Spec 906 §2 (4e): the input drivers and readers of the desktop-interaction characterization.
//
// Drivers, by platform, and what each one proves:
// - Mac Catalyst: AppKit events built in process (+[NSEvent mouseEventWithType:…], +[NSEvent keyEventWithType:…]) and
//   sent through -[NSApplication sendEvent:], the path a real event takes after the window server. They don't move the
//   real cursor (this Mac is shared) and need no Accessibility permission; the window server never sees them, so AppKit
//   machinery that reads the real cursor (tracking areas, tooltips, drag sessions) may not react. Menus are driven
//   through -[NSMenu performActionForItemAtIndex:], the action a real click performs.
// - iOS simulators: real XCUITest input from host-gestures.py (taps, holds, long-press drags, pinches; hardware-keyboard
//   keys on the iPad through `mobile: keys`).
// - Android: real input from run.sh (`adb shell input`: keys, key combinations, drag and drop, mouse, holds) and, where
//   the shell has no command (two fingers, hover, a secondary button), events dispatched in process to the decor view.
public static class DesktopPlatform
{
    private static int s_requests = 7000;

    /// <summary>Whether the iOS host driver runs for this run (host-gestures.py, REACTOR_HOST_GESTURES=1).</summary>
    public static bool HostIos => A11yPlatform.HostGestures;

    /// <summary>Whether the host can answer this platform's requests (iOS with the host driver; Android always, through run.sh).</summary>
    public static bool HostInput => HostIos || DeviceInfo.Platform == DevicePlatform.Android;

    /// <summary>The skip reason without a host driver. Windows has WI3's in-process drivers (spec 908 4g-2): a fixture that
    /// still skips with this there names no inventoried reason, so a gate run refuses it.</summary>
    public static string NoHostInput => DeviceInfo.Platform == DevicePlatform.WinUI
        ? "no Windows driver for this input (spec 908 WI3)"
        : "no host input driver (iOS: REACTOR_HOST_GESTURES=1)";

    public static bool IsPad => DeviceInfo.Idiom == DeviceIdiom.Tablet && DeviceInfo.Platform == DevicePlatform.iOS;

    /// <summary>A view's presented frame in window coordinates (device-independent units).</summary>
    public static Rect Frame(IView view) => A11yPlatform.Presented(view);

    // ── Host requests ───────────────────────────────────────────────────────

    /// <summary>
    /// A window point as the host addresses it: iOS window points (XCUITest's coordinates); Android screen pixels.
    /// </summary>
    private static (int X, int Y) HostPoint(IView anyView, Point windowPoint)
    {
#if ANDROID
        if (A11yPlatform.Outer(anyView) is Android.Views.View v)
        {
            var d = v.Context?.Resources?.DisplayMetrics?.Density ?? 1;
            var decor = v.RootView ?? v;
            var origin = new int[2];
            decor.GetLocationOnScreen(origin);
            return ((int)Math.Round(origin[0] + windowPoint.X * d), (int)Math.Round(origin[1] + windowPoint.Y * d));
        }
#endif
        return ((int)Math.Round(windowPoint.X), (int)Math.Round(windowPoint.Y));
    }

    private static bool Request(string line)
    {
        if (!HostInput) return false;
        Console.WriteLine(line);
        return true;
    }

    /// <summary>A real tap at a window point.</summary>
    public static bool HostTap(IView anyView, Point at)
    {
        var (x, y) = HostPoint(anyView, at);
        return Request($"REACTOR-TAP {++s_requests} {x} {y}");
    }

    /// <summary>A real press held for <paramref name="ms"/> at a window point (iOS touchAndHold; Android a zero-length swipe).</summary>
    public static bool HostHold(IView anyView, Point at, int ms)
    {
        var (x, y) = HostPoint(anyView, at);
        return Request($"REACTOR-HOLD {++s_requests} {x} {y} {ms}");
    }

    /// <summary>A real long-press drag: pressed for <paramref name="pressMs"/>, then moved over <paramref name="moveMs"/>.</summary>
    public static bool HostLongDrag(IView anyView, Point from, Point to, int pressMs, int moveMs)
    {
        var (x1, y1) = HostPoint(anyView, from);
        var (x2, y2) = HostPoint(anyView, to);
        return Request($"REACTOR-LDRAG {++s_requests} {x1} {y1} {x2} {y2} {pressMs} {moveMs}");
    }

    /// <summary>A real two-finger pinch on the element whose accessibility id is <c>reactor-pinch-target</c> (iOS only).</summary>
    public static bool HostPinch(double scale, double velocity)
    {
        if (!HostIos) return false;
        return Request($"REACTOR-PINCH {++s_requests} {(int)Math.Round(scale * 100)} {(int)Math.Round(velocity * 100)}");
    }

    /// <summary>
    /// A real hardware-keyboard key: iPad `mobile: keys` (key names: TAB, ESC, RETURN, a letter or digit; modifiers:
    /// XCUIKeyModifierFlags); Android `input keyevent`/`keycombination` (Android key codes, <paramref name="key"/> unused).
    /// </summary>
    public static bool HostKey(string key, int appleModifiers = 0, params int[] androidKeyCodes)
    {
        if (DeviceInfo.Platform == DevicePlatform.Android)
        {
            if (androidKeyCodes.Length == 0) return false;
            return Request(androidKeyCodes.Length == 1
                ? $"REACTOR-KEY {++s_requests} {androidKeyCodes[0]}"
                : $"REACTOR-KEYCOMBO {++s_requests} {string.Join(' ', androidKeyCodes)}");
        }
        if (!HostIos || !IsPad) return false;
        return Request($"REACTOR-KEYS {++s_requests} {appleModifiers} {key}");
    }

    /// <summary>iOS host driver: the home button, then the app activated again after <paramref name="seconds"/>.</summary>
    public static bool HostBackground(int seconds) => HostIos && Request($"REACTOR-BACKGROUND {++s_requests} {seconds}");

    /// <summary>A real mouse event from the host: Android `input mouse motionevent` (MOVE, DOWN, UP); iPad a W3C mouse move (tried).</summary>
    public static bool HostMouse(IView anyView, string action, Point at)
    {
        var (x, y) = HostPoint(anyView, at);
        if (DeviceInfo.Platform == DevicePlatform.Android) return Request($"REACTOR-MOUSE {++s_requests} {action} {x} {y}");
        if (HostIos && action == "MOVE") return Request($"REACTOR-HOVER {++s_requests} {x} {y}");
        return false;
    }

    /// <summary>A real drag and drop from the host: Android `input draganddrop`.</summary>
    public static bool HostDragAndDrop(IView anyView, Point from, Point to, int ms)
    {
        if (DeviceInfo.Platform != DevicePlatform.Android) return false;
        var (x1, y1) = HostPoint(anyView, from);
        var (x2, y2) = HostPoint(anyView, to);
        return Request($"REACTOR-DND {++s_requests} {x1} {y1} {x2} {y2} {ms}");
    }

    // ── Android, in process ─────────────────────────────────────────────────

#if ANDROID
    private static Android.Views.View Decor(Window window) =>
        ((Android.App.Activity)window.Handler!.PlatformView!).Window!.DecorView;

    private static (float X, float Y, float D) DecorPoint(Window window, Point at)
    {
        var decor = Decor(window);
        var d = decor.Context?.Resources?.DisplayMetrics?.Density ?? 1;
        var origin = new int[2];
        decor.GetLocationInWindow(origin);
        return ((float)(at.X * d) - origin[0], (float)(at.Y * d) - origin[1], d);
    }
#endif

    /// <summary>
    /// Hover in process (Android): mouse-source HOVER_MOVE events dispatched to the decor view along a path, then a
    /// HOVER_EXIT. The view system synthesizes each child's enter and exit from the moves, as for a real mouse.
    /// </summary>
    public static async Task<string> AndroidHoverPath(Window window, IReadOnlyList<Point> path, int stepMs = 30)
    {
#if ANDROID
        var decor = Decor(window);
        var t0 = Android.OS.SystemClock.UptimeMillis();
        void Send(Android.Views.MotionEventActions action, Point p, long t)
        {
            var (x, y, _) = DecorPoint(window, p);
            using var e = Android.Views.MotionEvent.Obtain(t0, t, action, x, y, 0)!;
            e.SetSource(Android.Views.InputSourceType.Mouse);
            decor.DispatchGenericMotionEvent(e);
        }
        var t = t0;
        Send(Android.Views.MotionEventActions.HoverEnter, path[0], t);
        foreach (var p in path)
        {
            t += stepMs;
            Send(Android.Views.MotionEventActions.HoverMove, p, t);
            await Task.Delay(stepMs);
        }
        Send(Android.Views.MotionEventActions.HoverExit, path[^1], t + stepMs);
        return "android hover events (in process, mouse source)";
#else
        await Task.CompletedTask;
        return "n/a";
#endif
    }

    /// <summary>A mouse press in process (Android): DOWN then UP with the given button state, mouse source.</summary>
    public static async Task<string> AndroidMouseClick(Window window, Point at, bool secondary)
    {
#if ANDROID
        var decor = Decor(window);
        var (x, y, _) = DecorPoint(window, at);
        var t0 = Android.OS.SystemClock.UptimeMillis();
        var buttons = secondary ? Android.Views.MotionEventButtonState.Secondary : Android.Views.MotionEventButtonState.Primary;
        Android.Views.MotionEvent Make(Android.Views.MotionEventActions action, long t, Android.Views.MotionEventButtonState state)
        {
            var props = new[] { new Android.Views.MotionEvent.PointerProperties { Id = 0, ToolType = Android.Views.MotionEventToolType.Mouse } };
            var coords = new[] { new Android.Views.MotionEvent.PointerCoords { X = x, Y = y, Pressure = 1, Size = 1 } };
            return Android.Views.MotionEvent.Obtain(t0, t, action, 1, props, coords, 0, state, 1, 1, 0, 0, Android.Views.InputSourceType.Mouse, 0)!;
        }
        using (var down = Make(Android.Views.MotionEventActions.Down, t0, buttons)) decor.DispatchTouchEvent(down);
        await Task.Delay(80);
        using (var up = Make(Android.Views.MotionEventActions.Up, t0 + 80, 0)) decor.DispatchTouchEvent(up);
        return $"android mouse {(secondary ? "secondary" : "primary")} click (in process)";
#else
        await Task.CompletedTask;
        return "n/a";
#endif
    }

    /// <summary>
    /// A two-finger pinch in process (Android): DOWN, POINTER_DOWN, moves spreading or closing the fingers about
    /// <paramref name="center"/>, POINTER_UP, UP, dispatched to the decor view; ScaleGestureDetector sees them as touches.
    /// </summary>
    public static async Task<string> AndroidPinch(Window window, Point center, double startSpan, double endSpan, int steps = 10, int stepMs = 16, bool vertical = false,
        Action<int, double>? onStep = null, int cancelAt = 0)
    {
#if ANDROID
        var decor = Decor(window);
        var (cx, cy, d) = DecorPoint(window, center);
        var t0 = Android.OS.SystemClock.UptimeMillis();
        var props = new[]
        {
            new Android.Views.MotionEvent.PointerProperties { Id = 0, ToolType = Android.Views.MotionEventToolType.Finger },
            new Android.Views.MotionEvent.PointerProperties { Id = 1, ToolType = Android.Views.MotionEventToolType.Finger },
        };
        Android.Views.MotionEvent.PointerCoords[] Coords(double span)
        {
            var half = (float)(span * d / 2);
            return vertical
                ?
                [
                    new Android.Views.MotionEvent.PointerCoords { X = cx, Y = cy - half, Pressure = 1, Size = 1 },
                    new Android.Views.MotionEvent.PointerCoords { X = cx, Y = cy + half, Pressure = 1, Size = 1 },
                ]
                :
                [
                    new Android.Views.MotionEvent.PointerCoords { X = cx - half, Y = cy, Pressure = 1, Size = 1 },
                    new Android.Views.MotionEvent.PointerCoords { X = cx + half, Y = cy, Pressure = 1, Size = 1 },
                ];
        }
        void Send(int action, int count, long t, double span)
        {
            using var e = Android.Views.MotionEvent.Obtain(t0, t, (Android.Views.MotionEventActions)action, count, props, Coords(span), 0, 0, 1, 1, 0, 0, Android.Views.InputSourceType.Touchscreen, 0)!;
            decor.DispatchTouchEvent(e);
        }
        var t = t0;
        Send((int)Android.Views.MotionEventActions.Down, 1, t, startSpan);
        t += 10;
        Send((int)Android.Views.MotionEventActions.PointerDown | (1 << 8), 2, t, startSpan);
        onStep?.Invoke(0, startSpan);
        for (var i = 1; i <= steps; i++)
        {
            await Task.Delay(stepMs);
            t += stepMs;
            var span = startSpan + (endSpan - startSpan) * i / steps;
            // Before the dispatch, so a callback the move raises sees its step.
            onStep?.Invoke(i, span);
            if (i == cancelAt)
            {
                // The platform aborts the gesture (a window losing touch focus): ACTION_CANCEL, no ups.
                Send((int)Android.Views.MotionEventActions.Cancel, 2, t, span);
                await Task.Delay(50);
                return $"android pinch cancelled at step {i}";
            }
            Send((int)Android.Views.MotionEventActions.Move, 2, t, span);
        }
        t += 10;
        Send((int)Android.Views.MotionEventActions.PointerUp | (1 << 8), 2, t, endSpan);
        t += 10;
        Send((int)Android.Views.MotionEventActions.Up, 1, t, endSpan);
        await Task.Delay(50);
        return $"android two-finger touch events (in process), {(vertical ? "vertical" : "horizontal")} span {startSpan:0} → {endSpan:0} in {steps} steps";
#else
        await Task.CompletedTask;
        return "n/a";
#endif
    }

    /// <summary>The view that has input focus: Android the activity's focused view; Apple the first responder among the views.</summary>
    public static string Focused(Window window, IEnumerable<(string Name, IView View)> views)
    {
#if ANDROID
        var current = ((Android.App.Activity)window.Handler!.PlatformView!).CurrentFocus;
        if (current is null) return "none";
        foreach (var (name, view) in views)
        {
            if (A11yPlatform.Native(view) is Android.Views.View v && (ReferenceEquals(v, current) || IsDescendant(current, v))) return name;
        }
        return current.GetType().Name;
#elif IOS || MACCATALYST
        foreach (var (name, view) in views)
        {
            if (A11yPlatform.Native(view) is UIKit.UIView v && (v.IsFirstResponder || v.Subviews.Any(s => s.IsFirstResponder))) return name;
        }
        if (window.Handler?.PlatformView is UIKit.UIWindow w && OperatingSystem.IsIOSVersionAtLeast(15) && UIKit.UIFocusSystem.Create(w) is { } fs && fs.FocusedItem is { } item)
        {
            foreach (var (name, view) in views)
                if (A11yPlatform.Native(view) is UIKit.UIView v2 && ReferenceEquals(item, v2)) return name + " (focus system)";
            return "focus system: " + item.GetType().Name;
        }
        return "none";
#else
        return "n/a";
#endif
    }

#if ANDROID
    private static bool IsDescendant(Android.Views.View child, Android.Views.View ancestor)
    {
        for (var p = child.Parent; p is not null; p = p.Parent)
            if (ReferenceEquals(p, ancestor)) return true;
        return false;
    }
#endif

    // ── Native readers ──────────────────────────────────────────────────────

    /// <summary>
    /// What MAUI (or a prototype) attached to the native view: iOS and Mac Catalyst the outer and inner views' recognizers
    /// and interactions and user interaction; Android the listeners' observable effects (clickable, long-clickable, focusable,
    /// tooltip text, hover).
    /// </summary>
    public static string Attached(IView view)
    {
#if IOS || MACCATALYST
        var inner = A11yPlatform.Native(view) as UIKit.UIView;
        var outer = A11yPlatform.Outer(view) as UIKit.UIView;
        if (inner is null) return "no native";
        string Of(UIKit.UIView v) =>
            $"{v.GetType().Name}[ui {(v.UserInteractionEnabled ? 1 : 0)}; rec {string.Join(",", (v.GestureRecognizers ?? []).Select(r => r.GetType().Name))}; int {string.Join(",", v.Interactions.Select(i => i.GetType().Name == "UIInteractionWrapper" ? (ObjCRuntime.Runtime.GetNSObject(((ObjCRuntime.INativeObject)i).Handle)?.Class.Name ?? "?") : i.GetType().Name))}]";
        return outer is not null && !ReferenceEquals(outer, inner) ? $"{Of(outer)} > {Of(inner)}" : Of(inner);
#elif ANDROID
        if (A11yPlatform.Outer(view) is not Android.Views.View v) return "no native";
        var tip = OperatingSystem.IsAndroidVersionAtLeast(26) ? v.TooltipText?.ToString() : null;
        return $"{v.GetType().Name}[click {(v.Clickable ? 1 : 0)} long {(v.LongClickable ? 1 : 0)} focusable {(v.Focusable ? 1 : 0)} fitm {(v.FocusableInTouchMode ? 1 : 0)} tooltip '{tip}']";
#else
        return "-";
#endif
    }

    /// <summary>The native tooltip: iOS and Mac Catalyst UIToolTipInteraction.DefaultToolTip; Android View.TooltipText.</summary>
    public static string? NativeToolTip(IView view)
    {
#if IOS || MACCATALYST
        if (A11yPlatform.Outer(view) is not UIKit.UIView v || !OperatingSystem.IsIOSVersionAtLeast(15)) return "-";
        var all = v.Interactions.Concat((A11yPlatform.Native(view) as UIKit.UIView)?.Interactions ?? []);
        var tips = all.OfType<UIKit.UIToolTipInteraction>().Distinct().ToList();
        return tips.Count == 0 ? null : string.Join("|", tips.Select(t => $"'{t.DefaultToolTip}'{(t.Enabled ? "" : " disabled")}"));
#elif ANDROID
        if (A11yPlatform.Outer(view) is not Android.Views.View v || !OperatingSystem.IsAndroidVersionAtLeast(26)) return "-";
        return v.TooltipText?.ToString();
#elif WINDOWS
        // MAUI's Windows tooltip: ToolTipService on the platform view (or its wrapper), W8.
        foreach (var element in new[] { A11yPlatform.Outer(view), A11yPlatform.Native(view) }.OfType<Microsoft.UI.Xaml.DependencyObject>().Distinct())
        {
            switch (Microsoft.UI.Xaml.Controls.ToolTipService.GetToolTip(element))
            {
                case string text:
                    return text;
                case Microsoft.UI.Xaml.Controls.ToolTip tip:
                    return tip.Content?.ToString();
                case { } other:
                    return other.ToString();
            }
        }
        return null;
#else
        return "-";
#endif
    }

    // ── Mac Catalyst: AppKit events in process ─────────────────────────────

#if MACCATALYST
    private const string Objc = "/usr/lib/libobjc.dylib";

    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern IntPtr Msg(IntPtr receiver, IntPtr selector);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern IntPtr MsgP(IntPtr receiver, IntPtr selector, IntPtr a);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern IntPtr MsgN(IntPtr receiver, IntPtr selector, nint a);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern nint MsgNint(IntPtr receiver, IntPtr selector);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern nuint MsgNuint(IntPtr receiver, IntPtr selector);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern byte MsgBool(IntPtr receiver, IntPtr selector);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern CoreGraphics.CGRect MsgRect(IntPtr receiver, IntPtr selector);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern void MsgVoidP(IntPtr receiver, IntPtr selector, IntPtr a);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern void MsgVoid(IntPtr receiver, IntPtr selector);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern void MsgVoidN(IntPtr receiver, IntPtr selector, nint a);

    [DllImport(Objc, EntryPoint = "objc_msgSend")]
    private static extern IntPtr MouseEvent(IntPtr cls, IntPtr sel, nuint type, CoreGraphics.CGPoint location, nuint flags, double timestamp,
        nint windowNumber, IntPtr context, nint eventNumber, nint clickCount, float pressure);

    [DllImport(Objc, EntryPoint = "objc_msgSend")]
    private static extern IntPtr KeyEvent(IntPtr cls, IntPtr sel, nuint type, CoreGraphics.CGPoint location, nuint flags, double timestamp,
        nint windowNumber, IntPtr context, IntPtr characters, IntPtr charactersIgnoringModifiers, byte isARepeat, ushort keyCode);

    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    private static extern byte CGPreflightPostEventAccess();

    private const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    [DllImport(CG)] private static extern IntPtr CGEventCreateMouseEvent(IntPtr source, uint type, CoreGraphics.CGPoint location, uint button);
    [DllImport(CG)] private static extern IntPtr CGEventCreateKeyboardEvent(IntPtr source, ushort keyCode, byte keyDown);
    [DllImport(CG)] private static extern void CGEventSetFlags(IntPtr ev, ulong flags);
    [DllImport(CG)] private static extern void CGEventSetIntegerValueField(IntPtr ev, uint field, long value);
    [DllImport(CG, CharSet = CharSet.Unicode)] private static extern void CGEventKeyboardSetUnicodeString(IntPtr ev, nuint length, string text);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")] private static extern void CFRelease(IntPtr cf);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern void MsgVoidPBool(IntPtr receiver, IntPtr selector, IntPtr a, byte b);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern byte MsgBoolN(IntPtr receiver, IntPtr selector, nuint a);

    private static IntPtr Sel(string name) => ObjCRuntime.Selector.GetHandle(name);
    private static IntPtr Cls(string name) => ObjCRuntime.Class.GetHandle(name);
    private static IntPtr NSApp => Msg(Cls("NSApplication"), Sel("sharedApplication"));
    private static int s_eventNumber = 100;
#endif

    public const nuint LeftDown = 1, LeftUp = 2, RightDown = 3, RightUp = 4, MouseMoved = 5, LeftDragged = 6, KeyDown = 10, KeyUp = 11;
    public const nuint ShiftFlag = 1 << 17, ControlFlag = 1 << 18, OptionFlag = 1 << 19, CommandFlag = 1 << 20;

    /// <summary>Whether this process may post events through the window server (Accessibility permission); logged, never requested.</summary>
    public static string MacPostAccess()
    {
#if MACCATALYST
        try { return CGPreflightPostEventAccess() != 0 ? "granted" : "not granted"; }
        catch (Exception e) { return "unknown: " + e.GetType().Name; }
#else
        return "n/a";
#endif
    }

#if MACCATALYST
    /// <summary>The AppKit window hosting the UIWindow, its number, and the UIKit-to-AppKit point scale (the iPad idiom scales to 77%).</summary>
    private static (IntPtr Window, nint Number, double Scale, double ContentHeight, string Describe) MacWindow(Window window) => MacWindowFull(window).Basic;

    private static ((IntPtr Window, nint Number, double Scale, double ContentHeight, string Describe) Basic, CoreGraphics.CGRect Frame) MacWindowFull(Window window)
    {
        var app = NSApp;
        var ns = Msg(app, Sel("keyWindow"));
        if (ns == IntPtr.Zero) ns = Msg(app, Sel("mainWindow"));
        if (ns == IntPtr.Zero)
        {
            var windows = Msg(app, Sel("windows"));
            var count = MsgNint(windows, Sel("count"));
            for (nint i = 0; i < count && ns == IntPtr.Zero; i++)
            {
                var w = MsgN(windows, Sel("objectAtIndex:"), i);
                if (MsgBool(w, Sel("isVisible")) != 0) ns = w;
            }
        }
        if (ns == IntPtr.Zero) throw new InvalidOperationException("no AppKit window");
        var content = Msg(ns, Sel("contentView"));
        var cf = MsgRect(content, Sel("frame"));
        var ui = (UIKit.UIWindow)window.Handler!.PlatformView!;
        var scale = ui.Bounds.Width > 0 ? cf.Width / ui.Bounds.Width : 1;
        var number = MsgNint(ns, Sel("windowNumber"));
        var name = ObjCRuntime.Class.GetHandle("NSObject") != IntPtr.Zero ? new ObjCRuntime.Class(Msg(ns, Sel("class"))).Name : "?";
        var frame = MsgRect(ns, Sel("frame"));
        return ((ns, number, scale, cf.Height, $"{name} #{number} frame {frame.X:0},{frame.Y:0} {frame.Width:0}x{frame.Height:0}, content {cf.Width:0}x{cf.Height:0}, UIWindow {ui.Bounds.Width:0}x{ui.Bounds.Height:0}, scale {scale:0.###}, app active {MsgBool(NSApp, Sel("isActive"))}"), frame);
    }

    private static double MainScreenHeight()
    {
        var screens = Msg(Cls("NSScreen"), Sel("screens"));
        var first = MsgN(screens, Sel("objectAtIndex:"), 0);
        return MsgRect(first, Sel("frame")).Height;
    }
#endif

    /// <summary>Describes the AppKit window and the point mapping the Mac driver uses.</summary>
    public static string MacDescribe(Window window)
    {
#if MACCATALYST
        try { return MacWindow(window).Describe; }
        catch (Exception e) { return "unavailable: " + e.Message; }
#else
        return "n/a";
#endif
    }

    /// <summary>
    /// Sends one AppKit mouse event at a UIKit window point through -[NSApplication sendEvent:] (Mac Catalyst).
    /// <paramref name="type"/> is an NSEventType (<see cref="LeftDown"/>, …).
    /// </summary>
    public static bool MacMouse(Window window, nuint type, Point uiPoint, nuint flags = 0)
    {
#if MACCATALYST
        if (MacUseCGEvents) return MacMouseCG(window, type, uiPoint, flags);
        var (ns, number, scale, height, _) = MacWindow(window);
        var location = new CoreGraphics.CGPoint(uiPoint.X * scale, height - uiPoint.Y * scale);
        var clicks = type is LeftDown or LeftUp or RightDown or RightUp ? 1 : 0;
        var pressure = type is LeftDown or RightDown or LeftDragged ? 1f : 0f;
        var ev = MouseEvent(Cls("NSEvent"), Sel("mouseEventWithType:location:modifierFlags:timestamp:windowNumber:context:eventNumber:clickCount:pressure:"),
            type, location, flags, Foundation.NSProcessInfo.ProcessInfo.SystemUptime, number, IntPtr.Zero, ++s_eventNumber, clicks, pressure);
        if (ev == IntPtr.Zero) return false;
        MsgVoidP(NSApp, Sel("sendEvent:"), ev);
        return true;
#else
        return false;
#endif
    }

    /// <summary>
    /// Whether <see cref="MacMouse"/> builds its events as Quartz events (CGEventCreateMouseEvent, then
    /// +[NSEvent eventWithCGEvent:]) rather than with +[NSEvent mouseEventWithType:…]. Both go through -[NSApplication sendEvent:].
    /// </summary>
    public static bool MacUseCGEvents { get; set; }

    /// <summary>A Quartz mouse event at a UIKit window point, wrapped as an NSEvent and sent through -[NSApplication sendEvent:].</summary>
    public static bool MacMouseCG(Window window, nuint type, Point uiPoint, nuint flags = 0)
    {
#if MACCATALYST
        var ((_, number, scale, height, _), frame) = MacWindowFull(window);
        var global = new CoreGraphics.CGPoint(frame.X + uiPoint.X * scale, MainScreenHeight() - (frame.Y + height - uiPoint.Y * scale));
        var button = type is RightDown or RightUp ? 1u : 0u;
        var cg = CGEventCreateMouseEvent(IntPtr.Zero, (uint)type, global, button);
        if (cg == IntPtr.Zero) return false;
        try
        {
            if (flags != 0) CGEventSetFlags(cg, flags);
            CGEventSetIntegerValueField(cg, 1, type is LeftDown or LeftUp or RightDown or RightUp ? 1 : 0);
            CGEventSetIntegerValueField(cg, 91, number);
            CGEventSetIntegerValueField(cg, 92, number);
            var ev = MsgP(Cls("NSEvent"), Sel("eventWithCGEvent:"), cg);
            if (ev == IntPtr.Zero) return false;
            MsgVoidP(NSApp, Sel("sendEvent:"), ev);
            return true;
        }
        finally
        {
            CFRelease(cg);
        }
#else
        return false;
#endif
    }

    /// <summary>A mouse path through -[NSApplication sendEvent:]: moves (or drags when <paramref name="moveType"/> is set) along the points.</summary>
    public static async Task MacPath(Window window, IReadOnlyList<Point> points, nuint moveType = MouseMoved, int stepMs = 30)
    {
        foreach (var p in points)
        {
            MacMouse(window, moveType, p);
            await Task.Delay(stepMs);
        }
    }

    /// <summary>
    /// Sends a key down and up through -[NSApplication sendEvent:] (Mac Catalyst): <paramref name="keyCode"/> is the
    /// virtual key code, <paramref name="characters"/> what it types.
    /// </summary>
    public static bool MacKey(Window window, ushort keyCode, string characters, nuint flags = 0)
    {
#if MACCATALYST
        // +[NSEvent keyEventWithType:…] events have no Carbon event, which UIKit's key handling requires (it throws
        // "Non-Unicode event without Carbon EventRef"); Quartz keyboard events wrapped by +[NSEvent eventWithCGEvent:] have one.
        // Modifiers are pressed and released as their own keys (flags-changed events), as a keyboard does: UIKit tracks
        // held modifiers from those, and a key command repeats while it believes its modifier is still down.
        bool Send(ushort code, byte down, ulong eventFlags, string? text)
        {
            var cg = CGEventCreateKeyboardEvent(IntPtr.Zero, code, down);
            if (cg == IntPtr.Zero) return false;
            try
            {
                CGEventSetFlags(cg, eventFlags);
                if (text is not null) CGEventKeyboardSetUnicodeString(cg, (nuint)text.Length, text);
                var ev = MsgP(Cls("NSEvent"), Sel("eventWithCGEvent:"), cg);
                if (ev == IntPtr.Zero) return false;
                MsgVoidP(NSApp, Sel("sendEvent:"), ev);
                return true;
            }
            finally
            {
                CFRelease(cg);
            }
        }
        var modifiers = new List<(ushort Code, ulong Flag)>();
        if ((flags & CommandFlag) != 0) modifiers.Add((55, CommandFlag));
        if ((flags & ShiftFlag) != 0) modifiers.Add((56, ShiftFlag));
        if ((flags & OptionFlag) != 0) modifiers.Add((58, OptionFlag));
        if ((flags & ControlFlag) != 0) modifiers.Add((59, ControlFlag));
        ulong held = 0;
        foreach (var (code, flag) in modifiers)
        {
            held |= flag;
            if (!Send(code, 1, held, null)) return false;
        }
        if (!Send(keyCode, 1, held, characters) || !Send(keyCode, 0, held, characters)) return false;
        for (var i = modifiers.Count - 1; i >= 0; i--)
        {
            held &= ~modifiers[i].Flag;
            if (!Send(modifiers[i].Code, 0, held, null)) return false;
        }
        return true;
#else
        return false;
#endif
    }

    /// <summary>
    /// Makes this app the active one (menu bars and key windows need it) and returns an action that re-activates the
    /// application that was frontmost before, so the shared Mac's focus goes back where it was.
    /// </summary>
    public static Action MacActivate()
    {
#if MACCATALYST
        var workspace = Msg(Cls("NSWorkspace"), Sel("sharedWorkspace"));
        var previous = Msg(workspace, Sel("frontmostApplication"));
        if (previous != IntPtr.Zero) Msg(previous, Sel("retain"));
        var current = Msg(Cls("NSRunningApplication"), Sel("currentApplication"));
        MsgBoolN(current, Sel("activateWithOptions:"), 0);
        return () =>
        {
            if (previous == IntPtr.Zero) return;
            if (previous != current) MsgBoolN(previous, Sel("activateWithOptions:"), 0);
            MsgVoid(previous, Sel("release"));
        };
#else
        return () => { };
#endif
    }

    /// <summary>
    /// The premise of keys sent in process (<see cref="MacKey"/>): AppKit delivers them to the key window of an active
    /// app. A locked screen keeps <see cref="MacActivate"/> from activating it, and every key then goes nowhere
    /// (Desktop_TabOrder_Apple read "e4 e4 e4 e4 e4" on a locked Mac: the flake ledger, round 4). Waits up to 2 s for the
    /// app to be active, then skips the fixture as inconclusive, naming the session's lock state, if it isn't.
    /// </summary>
    public static async Task RequireMacActive(FixtureContext c, string what)
    {
#if MACCATALYST
        for (var i = 0; i < 20 && MsgBool(NSApp, Sel("isActive")) == 0; i++) await c.Settle(100);
        if (MsgBool(NSApp, Sel("isActive")) != 0) return;
        throw new SkipException($"inconclusive: the app isn't active ({MacSessionState()}), so {what} would reach no window");
#else
        await Task.CompletedTask;
#endif
    }

#if MACCATALYST
    [DllImport(CG)] private static extern IntPtr CGSessionCopyCurrentDictionary();

    /// <summary>The login session's lock state, as Quartz reports it (CGSSessionScreenIsLocked).</summary>
    public static string MacSessionState()
    {
        var session = CGSessionCopyCurrentDictionary();
        if (session == IntPtr.Zero) return "no login session";
        try
        {
            var dictionary = ObjCRuntime.Runtime.GetNSObject<Foundation.NSDictionary>(session);
            return dictionary?["CGSSessionScreenIsLocked"] is Foundation.NSNumber { BoolValue: true } ? "the screen is locked" : "the screen isn't locked";
        }
        finally
        {
            CFRelease(session);
        }
    }
#endif

    /// <summary>
    /// Makes this app inactive (I15: a menu-bar change while inactive): hides it, so another application becomes frontmost.
    /// <see cref="MacActivate"/> brings it back.
    /// </summary>
    public static string MacDeactivate()
    {
#if MACCATALYST
        var app = Msg(Cls("NSApplication"), Sel("sharedApplication"));
        MsgVoid(app, Sel("deactivate"));
        return "NSApplication deactivate";
#else
        return "n/a";
#endif
    }

    /// <summary>Mac virtual key codes for the keys the characterization types.</summary>
    public static ushort MacKeyCode(char key) => char.ToLowerInvariant(key) switch
    {
        'a' => 0, 's' => 1, 'd' => 2, 'f' => 3, 'h' => 4, 'g' => 5, 'z' => 6, 'x' => 7, 'c' => 8, 'v' => 9, 'b' => 11, 'q' => 12,
        'w' => 13, 'e' => 14, 'r' => 15, 'y' => 16, 't' => 17, 'o' => 31, 'u' => 32, 'i' => 34, 'p' => 35, 'l' => 37, 'j' => 38,
        'k' => 40, 'n' => 45, 'm' => 46, '\t' => 48, ' ' => 49, '\r' => 36, '\u001b' => 53,
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    // ── Mac Catalyst: menus ─────────────────────────────────────────────────

    /// <summary>The main menu as AppKit holds it: each top-level menu's items, key equivalents, modifier masks and enabled state.</summary>
    public static List<string> MacMainMenu(int maxTop = 12)
    {
        var lines = new List<string>();
#if MACCATALYST
        var main = Msg(NSApp, Sel("mainMenu"));
        if (main == IntPtr.Zero) { lines.Add("no main menu"); return lines; }
        var count = MsgNint(main, Sel("numberOfItems"));
        for (nint i = 0; i < count && i < maxTop; i++)
        {
            var item = MsgN(main, Sel("itemAtIndex:"), i);
            var title = Str(Msg(item, Sel("title")));
            var sub = Msg(item, Sel("submenu"));
            lines.Add($"[{i}] {title}: {(sub == IntPtr.Zero ? "-" : MacMenuItems(sub))}");
        }
#endif
        return lines;
    }

    /// <summary>The items of one NSMenu: title, key equivalent and modifiers, enabled, submenu.</summary>
    public static string MacMenuItems(IntPtr menu)
    {
#if MACCATALYST
        MsgVoid(menu, Sel("update"));
        var count = MsgNint(menu, Sel("numberOfItems"));
        var parts = new List<string>();
        for (nint i = 0; i < count; i++)
        {
            var item = MsgN(menu, Sel("itemAtIndex:"), i);
            if (MsgBool(item, Sel("isSeparatorItem")) != 0) { parts.Add("—"); continue; }
            var title = Str(Msg(item, Sel("title")));
            var key = Str(Msg(item, Sel("keyEquivalent")));
            var mask = MsgNuint(item, Sel("keyEquivalentModifierMask"));
            var enabled = MsgBool(item, Sel("isEnabled")) != 0;
            var sub = Msg(item, Sel("submenu"));
            var mods = (mask & CommandFlag) != 0 ? "⌘" : "";
            mods += (mask & ShiftFlag) != 0 ? "⇧" : "";
            mods += (mask & ControlFlag) != 0 ? "⌃" : "";
            mods += (mask & OptionFlag) != 0 ? "⌥" : "";
            parts.Add($"{title}{(key.Length > 0 ? $" [{mods}{Printable(key)}]" : "")}{(enabled ? "" : " (disabled)")}{(sub != IntPtr.Zero ? " {" + MacMenuItems(sub) + "}" : "")}");
        }
        return string.Join("; ", parts);
#else
        return "";
#endif
    }

    private static string Printable(string key) => string.Concat(key.Select(ch => ch < ' ' || ch > '~' ? $"U+{(int)ch:X4}" : ch.ToString()));

    /// <summary>Performs the action of the item titled <paramref name="item"/> in the top-level menu titled <paramref name="menu"/> (what a real click does).</summary>
    public static string MacPerformMenuItem(string menu, string item)
    {
#if MACCATALYST
        var main = Msg(NSApp, Sel("mainMenu"));
        if (main == IntPtr.Zero) return "no main menu";
        var count = MsgNint(main, Sel("numberOfItems"));
        for (nint i = 0; i < count; i++)
        {
            var top = MsgN(main, Sel("itemAtIndex:"), i);
            if (Str(Msg(top, Sel("title"))) != menu) continue;
            var sub = Msg(top, Sel("submenu"));
            MsgVoid(sub, Sel("update"));
            var n = MsgNint(sub, Sel("numberOfItems"));
            for (nint j = 0; j < n; j++)
            {
                var it = MsgN(sub, Sel("itemAtIndex:"), j);
                if (Str(Msg(it, Sel("title"))) != item) continue;
                MsgVoidN(sub, Sel("performActionForItemAtIndex:"), j);
                return $"performed {menu} > {item} (index {j})";
            }
            return $"no item '{item}' in '{menu}'";
        }
        return $"no menu '{menu}'";
#else
        return "n/a";
#endif
    }

    /// <summary>
    /// Watches context menus AppKit opens (NSMenuDidBeginTrackingNotification): logs each menu's items, optionally performs
    /// the item titled <paramref name="perform"/>, and cancels tracking so the menu's modal loop ends. Dispose to stop.
    /// </summary>
    public static IDisposable MacWatchMenus(List<string> log, string? perform = null)
    {
#if MACCATALYST
        var center = Foundation.NSNotificationCenter.DefaultCenter;
        var began = center.AddObserver(new Foundation.NSString("NSMenuDidBeginTrackingNotification"), n =>
        {
            var menu = n.Object?.Handle ?? IntPtr.Zero;
            if (menu == IntPtr.Zero) return;
            log.Add($"menu opened: {MacMenuItems(menu)}");
            Msg(menu, Sel("retain"));
            // Later, on the main queue, which the run loop also serves while the menu tracks: what a click does, then close.
            CoreFoundation.DispatchQueue.MainQueue.DispatchAfter(new CoreFoundation.DispatchTime(CoreFoundation.DispatchTime.Now, 400_000_000), () =>
            {
                if (perform is not null)
                {
                    var count = MsgNint(menu, Sel("numberOfItems"));
                    for (nint i = 0; i < count; i++)
                    {
                        var it = MsgN(menu, Sel("itemAtIndex:"), i);
                        if (Str(Msg(it, Sel("title"))) != perform) continue;
                        MsgVoidN(menu, Sel("performActionForItemAtIndex:"), i);
                        log.Add($"performed '{perform}'");
                    }
                }
                MsgVoid(menu, Sel("cancelTracking"));
                MsgVoid(menu, Sel("release"));
            });
        });
        var ended = center.AddObserver(new Foundation.NSString("NSMenuDidEndTrackingNotification"), n => log.Add("menu closed"));
        return new Disposer(() => { center.RemoveObserver(began); center.RemoveObserver(ended); });
#else
        return new Disposer(() => { });
#endif
    }

    /// <summary>Whether a tooltip window is on screen (an AppKit window whose class names a tooltip).</summary>
    public static string MacToolTipWindows()
    {
#if MACCATALYST
        var windows = Msg(NSApp, Sel("windows"));
        var count = MsgNint(windows, Sel("count"));
        var names = new List<string>();
        for (nint i = 0; i < count; i++)
        {
            var w = MsgN(windows, Sel("objectAtIndex:"), i);
            var name = new ObjCRuntime.Class(Msg(w, Sel("class"))).Name ?? "?";
            if (MsgBool(w, Sel("isVisible")) != 0) names.Add(name);
        }
        return string.Join(",", names);
#else
        return "n/a";
#endif
    }

#if MACCATALYST
    private static string Str(IntPtr nsString) => nsString == IntPtr.Zero ? "" : Foundation.NSString.FromHandle(nsString) ?? "";
#endif

    private sealed class Disposer(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }

    // ── Apple: the dispatch-only driver for hover and pinch ────────────────

    /// <summary>
    /// Drives the hover and press recognizers MAUI attached (UIHoverGestureRecognizer, its press recognizer) through their
    /// states (dispatch only: the location a driven recognizer reports is not a pointer's).
    /// </summary>
    public static async Task<string> AppleDriveRecognizers(IView view, string kind)
    {
#if IOS || MACCATALYST
        var all = new List<UIKit.UIGestureRecognizer>();
        foreach (var v in new[] { A11yPlatform.Outer(view), A11yPlatform.Native(view) }.OfType<UIKit.UIView>().Distinct())
            all.AddRange(v.GestureRecognizers ?? []);
        var setState = ObjCRuntime.Selector.GetHandle("setState:");
        var driven = all.Where(r => kind switch
        {
            "hover" => r is UIKit.UIHoverGestureRecognizer,
            "pinch" => r is UIKit.UIPinchGestureRecognizer,
            _ => r.GetType().Name == kind,
        }).ToList();
        foreach (var r in driven)
        {
            foreach (var state in new[] { UIKit.UIGestureRecognizerState.Began, UIKit.UIGestureRecognizerState.Changed, UIKit.UIGestureRecognizerState.Ended })
            {
                SetState(r.Handle, setState, (nint)(long)state);
                await Task.Delay(30);
            }
            SetState(r.Handle, setState, (nint)(long)UIKit.UIGestureRecognizerState.Possible);
        }
        return driven.Count == 0 ? $"no {kind} recognizer ({string.Join(",", all.Select(a => a.GetType().Name))})" : $"dispatch-only: {driven.Count} {kind}";
#else
        await Task.CompletedTask;
        return "n/a";
#endif
    }

#if IOS || MACCATALYST
    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void SetState(IntPtr receiver, IntPtr selector, nint value);
#endif

    // ── Apple: a prototype key command (I9) ─────────────────────────────────

    /// <summary>What the app delegate's last BuildMenu produced (the root menu's tree), and how many times it ran.</summary>
    public static string LastBuiltMenu { get; set; } = "BuildMenu never ran";
    public static int BuildMenuCount { get; set; }

    /// <summary>How long MAUI's own BuildMenu took, the last time it ran (I15's cost).</summary>
    public static double LastBuildMenuMs { get; set; }

    /// <summary>
    /// When set, the app delegate's BuildMenu completes MAUI's menu-bar step for this window if MAUI skipped it because no
    /// window scene was active (a locked screen, an app in the background): it performs MAUI's own step (the window
    /// handler's MenuBar mapping while MAUI's menu builder is set), as MAUI does for an active window.
    /// </summary>
    public static Window? ForceMenuBarWindow { get; set; }

    /// <summary>Whether the last BuildMenu needed <see cref="ForceMenuBarWindow"/>'s completion.</summary>
    public static string LastBuildPath { get; set; } = "-";

#if IOS || MACCATALYST
    /// <summary>Called from the app delegate's BuildMenu after MAUI's.</summary>
    public static void AfterBuildMenu(MauiUIApplicationDelegate app, UIKit.IUIMenuBuilder builder)
    {
        var active = UIKit.UIApplication.SharedApplication.ConnectedScenes.OfType<UIKit.UIWindowScene>()
            .Any(s => s.TraitCollection.ActiveAppearance == UIKit.UIUserInterfaceActiveAppearance.Active);
        LastBuildPath = active ? "MAUI's own (a scene was active)" : "no active scene";
        if (!active && ForceMenuBarWindow is { Handler: { } handler })
        {
            var property = typeof(MauiUIApplicationDelegate).GetProperty("MenuBuilder", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            try
            {
                property?.SetValue(app, builder);
                handler.UpdateValue(nameof(IMenuBarElement.MenuBar));
                LastBuildPath = "no active scene: MAUI's menu-bar step performed for the window (prototype)";
            }
            catch (Exception e)
            {
                LastBuildPath = "no active scene: the prototype failed: " + e.GetType().Name;
            }
            finally
            {
                property?.SetValue(app, null);
            }
        }
        RecordBuiltMenu(builder);
    }

    /// <summary>Records the menu UIKit's builder holds after MAUI's BuildMenu (called from the app delegate's override).</summary>
    public static void RecordBuiltMenu(UIKit.IUIMenuBuilder builder)
    {
        BuildMenuCount++;
        try
        {
            var root = builder.GetMenu("com.apple.menu.root");
            LastBuiltCommands.Clear();
            void Collect(UIKit.UIMenuElement e)
            {
                if (e is UIKit.UICommand command) LastBuiltCommands.Add(command);
                else if (e is UIKit.UIMenu menu) foreach (var child in menu.Children) Collect(child);
            }
            if (root is not null)
                foreach (var m in root.Children.OfType<UIKit.UIMenu>().Where(m => m.Title.StartsWith("Reactor", StringComparison.Ordinal)))
                    Collect(m);
            LastBuiltMenu = root is null ? "no root menu" : string.Join("; ", root.Children.OfType<UIKit.UIMenu>()
                .Where(m => m.Title is "File" || m.Title.StartsWith("Reactor", StringComparison.Ordinal) || m.Title.StartsWith("Second", StringComparison.Ordinal) || m.Title.StartsWith("Shell", StringComparison.Ordinal))
                .Select(m => $"{m.Title} {{{string.Join(", ", m.Children.Select(DescribeMenuElement))}}}"));
        }
        catch (Exception e)
        {
            LastBuiltMenu = "unreadable: " + e.GetType().Name;
        }
    }

    private static string DescribeMenuElement(UIKit.UIMenuElement e) => e switch
    {
        UIKit.UIKeyCommand k => $"{k.Title} [{k.ModifierFlags} '{k.Input}']{(k.Attributes.HasFlag(UIKit.UIMenuElementAttributes.Disabled) ? " (disabled)" : "")}",
        UIKit.UICommand cmd => $"{cmd.Title}{(cmd.Attributes.HasFlag(UIKit.UIMenuElementAttributes.Disabled) ? " (disabled)" : "")}",
        UIKit.UIMenu m => $"{(string.IsNullOrEmpty(m.Title) ? "(inline)" : m.Title)} {{{string.Join(", ", m.Children.Select(DescribeMenuElement))}}}",
        _ => e.Title,
    };
#endif

    /// <summary>I18: raised by every prototype host of a probe menu command, with the host's name and the command.</summary>
    public static Action<string, object>? ProbeCommandFired { get; set; }

    /// <summary>I18: the UICommands MAUI's last BuildMenu put under the menus Reactor reads (its own, retained).</summary>
    public static List<object> LastBuiltCommands { get; } = [];

    /// <summary>
    /// Android (spec 906 §7 revision 2, B2): an input request the run script performs synchronously, in order, and then
    /// acknowledges by appending its id to the app's files/reactor-acks (run-as). Returns once acknowledged (or false after
    /// <paramref name="timeoutMs"/>). <paramref name="op"/>: TAP x y, HOLD x y ms, KEY code (screen pixels).
    /// </summary>
    public static async Task<bool> AndroidAcked(string op, int timeoutMs, params int[] args)
    {
#if ANDROID
        var id = ++s_requests;
        var file = System.IO.Path.Combine(Android.App.Application.Context.FilesDir!.AbsolutePath, "reactor-acks");
        Console.WriteLine($"REACTOR-SEQ {id} {op} {string.Join(' ', args)}");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < timeoutMs)
        {
            try
            {
                if (System.IO.File.Exists(file) && System.IO.File.ReadAllLines(file).Any(l => l.Trim() == id.ToString(System.Globalization.CultureInfo.InvariantCulture))) return true;
            }
            catch (System.IO.IOException) { }
            await Task.Delay(30);
        }
        return false;
#else
        await Task.CompletedTask;
        return false;
#endif
    }

    /// <summary>
    /// Android: a KEY or COMBO through <see cref="AndroidAcked"/>, then until the window has dispatched the key's release
    /// (its last code), at most 5 s. The run script's <c>input keyevent</c> returns once the app has finished each event,
    /// so a key the window dispatched arrives before the acknowledgement; one that arrives after it was taken by the
    /// keyboard app (IME), which sent it on later (the flake ledger, round 4: Gboard does this to hardware keys for a
    /// minute or two after the emulator boots, up to 3 s late, and may send a press after its release).
    /// </summary>
    public static async Task<AndroidKeyDelivery> AndroidKey(string op, params int[] args)
    {
#if ANDROID
        var code = args[^1];
        int mark;
        lock (s_keysGate) mark = s_keys.Count;
        var acked = await AndroidAcked(op, 20000, args);
        var ackAt = global::System.Diagnostics.Stopwatch.GetTimestamp();
        (int Code, bool Down, long At)[] Since()
        {
            lock (s_keysGate) return [.. s_keys.Skip(mark).Where(k => k.Code == code)];
        }
        var clock = global::System.Diagnostics.Stopwatch.StartNew();
        while (!Since().Any(k => !k.Down) && clock.ElapsedMilliseconds < 5000) await Task.Delay(20);
        var seen = Since();
        var up = Array.FindIndex(seen, k => !k.Down);
        var down = Array.FindIndex(seen, k => k.Down);
        var late = up >= 0 && seen[up].At > ackAt ? global::System.Diagnostics.Stopwatch.GetElapsedTime(ackAt, seen[up].At).TotalMilliseconds : 0;
        return new AndroidKeyDelivery(acked, up >= 0, up >= 0 && (down < 0 || down > up), late);
#else
        await Task.CompletedTask;
        return new AndroidKeyDelivery(false, false, false, 0);
#endif
    }

#if ANDROID
    private static readonly Lock s_keysGate = new();
    private static readonly List<(int Code, bool Down, long At)> s_keys = [];

    /// <summary>Called for each key event the window dispatches, with the event (the fixture's own reading of it).</summary>
    public static Action<Android.Views.KeyEvent>? AndroidKeyObserver { get; set; }

    /// <summary>The test host's activity reports each key event its window dispatches.</summary>
    public static void AndroidKeyDispatched(Android.Views.KeyEvent e)
    {
        lock (s_keysGate) s_keys.Add(((int)e.KeyCode, e.Action == Android.Views.KeyEventActions.Down, global::System.Diagnostics.Stopwatch.GetTimestamp()));
        AndroidKeyObserver?.Invoke(e);
    }
#endif

    /// <summary>Screen pixels for a window point (Android), for <see cref="AndroidAcked"/>.</summary>
    public static (int X, int Y) ScreenPoint(IView anyView, Point windowPoint) => HostPoint(anyView, windowPoint);

    /// <summary>Raised by the app delegate's <c>reactorDeviceTestKey:</c> when a prototype key command fires, with its input.</summary>
    public static Action<string>? KeyCommandFired { get; set; }

    /// <summary>
    /// Adds a key command (Tab, or Shift-Tab with <paramref name="shift"/>) to the page's view controller, whose action the
    /// app delegate implements; <c>wantsPriorityOverSystemBehavior</c> lets it take Tab before the focus system. Returns an
    /// undo action.
    /// </summary>
    public static Action AppleAddTabCommand(Page page, bool shift, bool priority)
    {
#if IOS || MACCATALYST
        if (page.Handler?.PlatformView is not UIKit.UIView view || view.NextResponder is not UIKit.UIViewController vc)
        {
            var controller = (page.Handler as IPlatformViewHandler)?.ViewController;
            if (controller is null) return () => { };
            vc = controller;
        }
        var command = UIKit.UIKeyCommand.Create(new Foundation.NSString("\t"), shift ? UIKit.UIKeyModifierFlags.Shift : 0, new ObjCRuntime.Selector("reactorDeviceTestKey:"));
        if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15)) command.WantsPriorityOverSystemBehavior = priority;
        vc.AddKeyCommand(command);
        return () => vc.RemoveKeyCommand(command);
#else
        return () => { };
#endif
    }

    /// <summary>
    /// What a starting drag's platform arguments let out of the process (review of #25, in process only): Android's drag
    /// flags and Apple's item provider's types, read from MAUI's internal fields after Reactor's handler ran.
    /// </summary>
    public static string DragRestriction(DragStartingEventArgs e)
    {
        if (e.PlatformArgs is not { } args) return "no platform args";
#if ANDROID
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        var flags = args.GetType().GetProperty("DragFlags", any)?.GetValue(args);
        return flags is null ? "flags unset (MAUI's default: global)" : $"flags {(int)(Android.Views.DragFlags)flags}";
#elif IOS || MACCATALYST
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        return args.GetType().GetProperty("ItemProvider", any)?.GetValue(args) is Foundation.NSItemProvider provider
            ? $"provider [{string.Join(",", provider.RegisteredTypeIdentifiers ?? [])}]"
            : "no provider (MAUI's default: text or a snapshot)";
#elif WINDOWS
        // MAUI's Windows handler writes into WinUI's package after the handlers ran: the formats are read once the start
        // returned (DragPackageFormats), from the package kept here.
        // Read during the drag (the start's dispatch has unwound, MAUI's writes are in): after the drop the target's OLE
        // feedback ("Paste Succeeded") is on the package too, which isn't the source's data.
        var package = args.DragStartingEventArgs.Data;
        s_formats = "no read during the drag";
        Application.Current?.Dispatcher.Dispatch(() => s_formats = DragPackageFormats(package));
        return "package kept";
#else
        return "headless";
#endif
    }

#if WINDOWS
    private static string s_formats = "no drag";

    /// <summary>The formats other apps could read from the last drag's WinUI package, read during the drag ("formats []": in process only).</summary>
    public static string DragPackageFormats() => s_formats;

    /// <summary>The formats other apps could read from <paramref name="package"/>.</summary>
    public static string DragPackageFormats(global::Windows.ApplicationModel.DataTransfer.DataPackage package) =>
        $"formats [{string.Join(",", package.GetView().AvailableFormats.ToArray())}]";
#endif
}

/// <summary>
/// How an injected key reached the app's window: <paramref name="Reached"/> its release was dispatched;
/// <paramref name="ReleaseFirst"/> the release came before the press (or without it); <paramref name="LateMs"/> how
/// long after the run script's acknowledgement the release came (0: before it, as the window dispatches a key).
/// </summary>
public sealed record AndroidKeyDelivery(bool Acked, bool Reached, bool ReleaseFirst, double LateMs)
{
    /// <summary>Taken by the keyboard app (IME) and sent on later: it reached the window after the acknowledgement.</summary>
    public bool HeldByTheIme => Reached && LateMs > 0;

    /// <summary>The seq suffix the TabOrder fixtures use: none when the key reached the window.</summary>
    public string Suffix => !Acked ? "(no ack)" : !Reached ? "(never reached the window)" : "";
}
