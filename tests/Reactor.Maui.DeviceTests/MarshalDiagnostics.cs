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

    [GeneratedRegex(@"Objective-C object (0x[0-9a-fA-F]+)")]
    private static partial Regex Handle();

    private static string Describe(IntPtr handle)
    {
        var cls = Marshal.PtrToStringAnsi(class_getName(object_getClass(handle))) ?? "?";
        var peer = ObjCRuntime.Runtime.TryGetNSObject(handle) is { } managed ? managed.GetType().Name : "no peer";
        return $"{cls} 0x{handle:x} [{peer}, retain {(nint)Send(handle, s_retainCount)}]";
    }

    public static string? Explain(Exception error)
    {
        if (Handle().Match(error.Message) is not { Success: true } match) return null;
        var handle = (IntPtr)Convert.ToInt64(match.Groups[1].Value, 16);
        var parts = new List<string> { "dead: " + Describe(handle), $"in a window {Send(handle, s_window) != IntPtr.Zero}" };
        var chain = new List<string>();
        for (var up = Send(handle, s_superview); up != IntPtr.Zero && chain.Count < 30; up = Send(up, s_superview)) chain.Add(Describe(up));
        parts.Add("up: " + (chain.Count == 0 ? "none" : string.Join(" < ", chain)));
        var subviews = Send(handle, s_subviews);
        var count = subviews == IntPtr.Zero ? 0 : (nint)Send(subviews, s_count);
        var children = new List<string>();
        for (nuint i = 0; i < (nuint)count && i < 8; i++) children.Add(Describe(SendIndex(subviews, s_objectAtIndex, i)));
        parts.Add($"subviews {count}: " + string.Join(", ", children));
        return string.Join("; ", parts);
    }
}
#endif
