#if IOS || MACCATALYST
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// The test host's account of a "Failed to marshal the Objective-C object 0x…" exception, read by handle (the object has no
/// managed peer, so it can't be marshaled): its class and retain count, its native superview chain up to the window
/// (each with its class and whether it has a managed peer), and its subviews. Logged before the host aborts.
/// </summary>
internal static partial class MarshalDiagnostics
{
    // Each layout's native, by handle, as MAUI connected it: what it was for (its view's type, its parent's, the first
    // label text inside), kept as text so the record holds no object. Read when a marshal fails on a handle.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<IntPtr, string> s_connected = new();

    /// <summary>Records every layout native MAUI connects (REACTOR_MARSHAL_DIAG=1; a mapper key of its own).</summary>
    public static void RecordLayouts()
    {
        if (Environment.GetEnvironmentVariable("REACTOR_MARSHAL_DIAG") != "1") return;
        Microsoft.Maui.Handlers.LayoutHandler.Mapper.AppendToMapping("ReactorMarshalDiagnostics", static (handler, layout) =>
        {
            if (handler.PlatformView is not { } native) return;
            static string? FirstText(Microsoft.Maui.IView view) => view switch
            {
                Microsoft.Maui.ILabel { Text: { } t } => t,
                Microsoft.Maui.ILayout children => children.Select(FirstText).FirstOrDefault(t => t is not null),
                _ => null,
            };
            var parent = (layout as Microsoft.Maui.Controls.Element)?.Parent?.GetType().Name ?? "-";
            s_connected[native.Handle] = $"{layout.GetType().Name} (parent {parent}, {layout.Count} children, first text '{FirstText(layout)}') connected at {DateTime.Now:HH:mm:ss.fff}";
        });
    }

    private static string Recorded(IntPtr handle) => s_connected.TryGetValue(handle, out var what) ? " = " + what : "";

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport("/usr/lib/libobjc.dylib")]
    private static extern IntPtr object_getClass(IntPtr obj);

    [DllImport("/usr/lib/libobjc.dylib")]
    private static extern IntPtr class_getName(IntPtr cls);

    private static readonly IntPtr s_superview = ObjCRuntime.Selector.GetHandle("superview");
    private static readonly IntPtr s_subviews = ObjCRuntime.Selector.GetHandle("subviews");
    private static readonly IntPtr s_count = ObjCRuntime.Selector.GetHandle("count");
    private static readonly IntPtr s_objectAtIndex = ObjCRuntime.Selector.GetHandle("objectAtIndex:");
    private static readonly IntPtr s_retainCount = ObjCRuntime.Selector.GetHandle("retainCount");
    private static readonly IntPtr s_window = ObjCRuntime.Selector.GetHandle("window");

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendIndex(IntPtr receiver, IntPtr selector, nuint index);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SendIsKind(IntPtr receiver, IntPtr selector, IntPtr cls);

    private static readonly IntPtr s_isKindOfClass = ObjCRuntime.Selector.GetHandle("isKindOfClass:");
    private static readonly IntPtr s_viewClass = ObjCRuntime.Class.GetHandle("UIView");

    // Only a view answers superview, subviews and window (PR #43 review, L6): the failed object may be any NSObject.
    private static bool IsView(IntPtr handle) => handle != IntPtr.Zero && SendIsKind(handle, s_isKindOfClass, s_viewClass);

    [GeneratedRegex(@"Objective-C object (0x[0-9a-fA-F]+)")]
    private static partial Regex Handle();

    private static string Describe(IntPtr handle)
    {
        var cls = Marshal.PtrToStringAnsi(class_getName(object_getClass(handle))) ?? "?";
        var managed = ObjCRuntime.Runtime.TryGetNSObject(handle);
        var peer = managed is null ? "no peer" : managed.GetType().Name;
        // What MAUI view a live native is for (its cross-platform view and the element type Reactor gave it).
        if (managed is Microsoft.Maui.Platform.LayoutView { CrossPlatformLayout: { } layout }) peer += $" for {layout.GetType().Name}{Children(layout)}";
        else if (managed is Microsoft.Maui.Platform.ContentView { CrossPlatformLayout: { } content }) peer += $" for {content.GetType().Name}";
        return $"{cls} 0x{handle:x} [{peer}, retain {(nint)Send(handle, s_retainCount)}]{Recorded(handle)}";
    }

    private static string Children(object layout) =>
        layout is Microsoft.Maui.ILayout children ? $" ({string.Join(", ", children.Take(4).Select(c => c.GetType().Name + (c is Microsoft.Maui.ILabel { Text: { } t } ? $" '{t}'" : "")))})" : "";

    private static void Subtree(IntPtr handle, int depth, List<string> into)
    {
        if (!IsView(handle)) return;
        var subviews = Send(handle, s_subviews);
        var count = subviews == IntPtr.Zero ? 0 : (nint)Send(subviews, s_count);
        for (nuint i = 0; i < (nuint)count && i < 6 && into.Count < 24; i++)
        {
            var child = SendIndex(subviews, s_objectAtIndex, i);
            into.Add(new string('>', depth) + " " + Describe(child));
            if (depth < 3) Subtree(child, depth + 1, into);
        }
    }

    public static string? Explain(Exception error)
    {
        if (Handle().Match(error.Message) is not { Success: true } match) return null;
        var handle = (IntPtr)Convert.ToInt64(match.Groups[1].Value, 16);
        var parts = new List<string> { "dead: " + Describe(handle) };
        if (!IsView(handle)) return string.Join("; ", [.. parts, "not a view"]);
        parts.Add($"in a window {Send(handle, s_window) != IntPtr.Zero}");
        var chain = new List<string>();
        for (var up = Send(handle, s_superview); IsView(up) && chain.Count < 30; up = Send(up, s_superview)) chain.Add(Describe(up));
        parts.Add("up: " + (chain.Count == 0 ? "none" : string.Join(" < ", chain)));
        var tree = new List<string>();
        Subtree(handle, 1, tree);
        parts.Add("subtree: " + string.Join(" ", tree));
        return string.Join("; ", parts);
    }
}
#endif
