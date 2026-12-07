namespace Reactor.Maui.DeviceTests;

/// <summary>An RGBA color read from rendered pixels, each channel 0 to 1.</summary>
public readonly record struct Rgba(double R, double G, double B, double A)
{
    public static Rgba Of(Color color) => new(color.Red, color.Green, color.Blue, color.Alpha);

    /// <summary>The largest per-channel difference.</summary>
    public double Distance(Rgba other) =>
        Math.Max(Math.Max(Math.Abs(R - other.R), Math.Abs(G - other.G)), Math.Max(Math.Abs(B - other.B), Math.Abs(A - other.A)));

    public Rgba Mix(Rgba other, double t) =>
        new(R + (other.R - R) * t, G + (other.G - G) * t, B + (other.B - B) * t, A + (other.A - A) * t);

    public override string ToString() => $"rgba({R:0.000}, {G:0.000}, {B:0.000}, {A:0.000})";
}

/// <summary>
/// A view's rendered pixels (spec 904 §4.10): iOS and Mac Catalyst draw the view hierarchy into an
/// sRGB bitmap; Android draws the view into a bitmap. Samples are taken at normalized coordinates,
/// so the same oracle works at every density.
/// </summary>
public sealed class Snapshot
{
    private readonly byte[] _rgba;

    private Snapshot(byte[] rgba, int width, int height, string source)
    {
        _rgba = rgba;
        Width = width;
        Height = height;
        Source = source;
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>How the pixels were captured (logged with every failure).</summary>
    public string Source { get; }

    /// <summary>The color at (x, y), each in 0 to 1 of the view's width and height.</summary>
    /// <summary>
    /// Saves the pixels as a 32-bit BMP beside the TAP stream (Windows CI uploads that folder), for a reading that needs
    /// looking at; a no-op where no stream file is named.
    /// </summary>
    public void SaveForInspection(string name)
    {
        if (Environment.GetEnvironmentVariable("REACTOR_DEVICE_TEST_TAP_FILE") is not { Length: > 0 } tap
            || Path.GetDirectoryName(tap) is not { Length: > 0 } folder) return;
        var row = Width * 4;
        var bytes = new byte[54 + row * Height];
        void Int(int at, int value) => BitConverter.GetBytes(value).CopyTo(bytes, at);
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        Int(2, bytes.Length);
        Int(10, 54);
        Int(14, 40);
        Int(18, Width);
        Int(22, -Height);
        bytes[26] = 1;
        bytes[28] = 32;
        Int(34, row * Height);
        for (var i = 0; i < Width * Height; i++)
        {
            bytes[54 + i * 4] = _rgba[i * 4 + 2];
            bytes[54 + i * 4 + 1] = _rgba[i * 4 + 1];
            bytes[54 + i * 4 + 2] = _rgba[i * 4];
            bytes[54 + i * 4 + 3] = 255;
        }
        File.WriteAllBytes(Path.Combine(folder, name + ".bmp"), bytes);
    }

    public Rgba At(double x, double y)
    {
        var px = Math.Clamp((int)Math.Round(x * (Width - 1)), 0, Width - 1);
        var py = Math.Clamp((int)Math.Round(y * (Height - 1)), 0, Height - 1);
        var i = (py * Width + px) * 4;
        double a = _rgba[i + 3] / 255.0;
        // Premultiplied: undo it, so a translucent sample compares with its declared color.
        return a == 0
            ? new Rgba(0, 0, 0, 0)
            : new Rgba(_rgba[i] / 255.0 / a, _rgba[i + 1] / 255.0 / a, _rgba[i + 2] / 255.0 / a, a);
    }

    /// <summary>
    /// The average color of the visible pixels (alpha above a tenth), or null when none is: the color of
    /// something drawn thin, such as a spinner's arc.
    /// </summary>
    public Rgba? Average()
    {
        double r = 0, g = 0, b = 0;
        var count = 0;
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var sample = At((double)x / Math.Max(1, Width - 1), (double)y / Math.Max(1, Height - 1));
                if (sample.A < 0.1) continue;
                (r, g, b) = (r + sample.R, g + sample.G, b + sample.B);
                count++;
            }
        return count == 0 ? null : new Rgba(r / count, g / count, b / count, 1);
    }

    public const double Tolerance = 0.06;

    /// <summary>Fails unless the sample at (x, y) is within <see cref="Tolerance"/> of <paramref name="expected"/>.</summary>
    public void Expect(double x, double y, Rgba expected, string what, double tolerance = Tolerance)
    {
        var actual = At(x, y);
        if (actual.Distance(expected) > tolerance)
            throw new CheckFailedException($"{what} at ({x:0.###}, {y:0.###}): expected {expected} ± {tolerance}, got {actual} ({Describe()})");
    }

    public void Expect(double x, double y, Color expected, string what, double tolerance = Tolerance) =>
        Expect(x, y, Rgba.Of(expected), what, tolerance);

    public string Describe() => $"{Width}x{Height} px, {Source}";

    /// <param name="slot">
    /// Windows: capture the layout slot the parent arranged the view in rather than the native's own box. A WinUI text
    /// block is as wide as its text inside a wider slot, so where the text sits (its side) shows only in the slot.
    /// </param>
    public static Snapshot Capture(IView view, bool slot = false)
    {
        var native = view.Handler?.PlatformView ?? throw new CheckFailedException($"{view.GetType().Name} has no platform view");
#if IOS || MACCATALYST
        var uiView = (UIKit.UIView)native;
        var scale = (double)(uiView.Window?.Screen?.Scale ?? UIKit.UIScreen.MainScreen.Scale);
        var width = Math.Max(1, (int)Math.Round(uiView.Bounds.Width * scale));
        var height = Math.Max(1, (int)Math.Round(uiView.Bounds.Height * scale));
        var bytes = new byte[width * height * 4];
        using var space = CoreGraphics.CGColorSpace.CreateSrgb();
        using (var context = new CoreGraphics.CGBitmapContext(bytes, width, height, 8, width * 4, space, CoreGraphics.CGImageAlphaInfo.PremultipliedLast))
        {
            // UIKit draws top-down: flip, so memory row 0 is the view's top.
            context.TranslateCTM(0, height);
            context.ScaleCTM((nfloat)scale, (nfloat)(-scale));
            UIKit.UIGraphics.PushContext(context);
            var drawn = uiView.DrawViewHierarchy(uiView.Bounds, afterScreenUpdates: true);
            UIKit.UIGraphics.PopContext();
            if (!drawn)
            {
                uiView.Layer.RenderInContext(context);
                return new Snapshot(bytes, width, height, "layer rendered into sRGB (drawViewHierarchy refused)");
            }
        }
        return new Snapshot(bytes, width, height, $"view hierarchy drawn into sRGB at scale {scale}");
#elif ANDROID
        var androidView = (Android.Views.View)native;
        var width = Math.Max(1, androidView.Width);
        var height = Math.Max(1, androidView.Height);
        using var bitmap = Android.Graphics.Bitmap.CreateBitmap(width, height, Android.Graphics.Bitmap.Config.Argb8888!)!;
        using (var canvas = new Android.Graphics.Canvas(bitmap)) androidView.Draw(canvas);
        var pixels = new int[width * height];
        bitmap.GetPixels(pixels, 0, width, 0, 0, width, height);
        var bytes = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i++)
        {
            // GetPixels returns unpremultiplied ARGB; store premultiplied RGBA, as UIKit's capture is.
            var argb = pixels[i];
            var a = (argb >> 24) & 0xFF;
            bytes[i * 4] = (byte)(((argb >> 16) & 0xFF) * a / 255);
            bytes[i * 4 + 1] = (byte)(((argb >> 8) & 0xFF) * a / 255);
            bytes[i * 4 + 2] = (byte)((argb & 0xFF) * a / 255);
            bytes[i * 4 + 3] = (byte)a;
        }
        return new Snapshot(bytes, width, height, "View.Draw into an ARGB_8888 bitmap");
#elif WINDOWS
        // Synchronous readers (the ink side of a text) read the desktop's composed pixels over the element: GDI from the
        // screen, the window in front. The asynchronous captures are CaptureAsync and CaptureScreenAsync.
        if (native is not Microsoft.UI.Xaml.FrameworkElement { XamlRoot: { } root } element) throw new CheckFailedException($"{view.GetType().Name} isn't in a window");
        var hwnd = WinInput.WindowOf(element);
        if (WinNative.GetForegroundWindow() != hwnd) WinNative.SetForegroundWindow(hwnd);
        var scale = root.RasterizationScale;
        var bounds = element.TransformToVisual(null).TransformBounds(new global::Windows.Foundation.Rect(0, 0, element.ActualWidth, element.ActualHeight));
        // The slot of the outermost native MAUI arranges (a wrapper for a background or clip, else the view's own).
        var outer = (view.Handler as IViewHandler)?.ContainerView as Microsoft.UI.Xaml.FrameworkElement ?? element;
        if (slot && Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(outer) is Microsoft.UI.Xaml.UIElement parent)
            bounds = parent.TransformToVisual(null).TransformBounds(Microsoft.UI.Xaml.Controls.Primitives.LayoutInformation.GetLayoutSlot(outer));
        var origin = new WinNative.POINT { X = (int)Math.Round(bounds.X * scale), Y = (int)Math.Round(bounds.Y * scale) };
        WinNative.ClientToScreen(hwnd, ref origin);
        int width = Math.Max(1, (int)Math.Round(bounds.Width * scale)), height = Math.Max(1, (int)Math.Round(bounds.Height * scale));
        var bgra = WinNative.CaptureScreen(origin.X, origin.Y, width, height);
        var bytes = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            bytes[i * 4] = bgra[i * 4 + 2];
            bytes[i * 4 + 1] = bgra[i * 4 + 1];
            bytes[i * 4 + 2] = bgra[i * 4];
            bytes[i * 4 + 3] = 255;
        }
        return new Snapshot(bytes, width, height, $"the screen over the element (GDI, {width}x{height} px)");
#else
        throw new SkipException("no pixel capture on this platform");
#endif
    }

    /// <summary>
    /// The view's pixels on every platform: Windows renders the element alone with <c>RenderTargetBitmap</c>, which is
    /// asynchronous (spec 908, the pixel instrument); elsewhere <see cref="Capture"/>.
    /// </summary>
    public static async Task<Snapshot> CaptureAsync(IView view)
    {
#if WINDOWS
        var native = view.Handler?.PlatformView as Microsoft.UI.Xaml.UIElement ?? throw new CheckFailedException($"{view.GetType().Name} has no platform view");
        var bitmap = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
        await bitmap.RenderAsync(native);
        var buffer = await bitmap.GetPixelsAsync();
        var bgra = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(buffer);
        int width = bitmap.PixelWidth, height = bitmap.PixelHeight;
        if (width == 0 || height == 0) throw new CheckFailedException($"RenderTargetBitmap rendered nothing for {view.GetType().Name}");
        var rgba = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            // Premultiplied BGRA8 to premultiplied RGBA, as the other platforms' captures are.
            rgba[i * 4] = bgra[i * 4 + 2];
            rgba[i * 4 + 1] = bgra[i * 4 + 1];
            rgba[i * 4 + 2] = bgra[i * 4];
            rgba[i * 4 + 3] = bgra[i * 4 + 3];
        }
        return new Snapshot(rgba, width, height, $"RenderTargetBitmap of the element ({width}x{height} px)");
#else
        await Task.Yield();
        return Capture(view);
#endif
    }

    /// <summary>
    /// What the screen shows over the view's presented bounds. On Windows, <c>RenderTargetBitmap</c> renders XAML's tree
    /// but not what MAUI sets on the element's composition visual (its clip, its shadow), so a fixture about those reads
    /// the desktop's composed pixels (GDI from the screen, the window in front; spec 908). Elsewhere, <see cref="CaptureAsync"/>.
    /// </summary>
    public static async Task<Snapshot> CaptureScreenAsync(IView view)
    {
#if WINDOWS
        var native = view.Handler?.PlatformView as Microsoft.UI.Xaml.FrameworkElement ?? throw new CheckFailedException($"{view.GetType().Name} has no platform view");
        var hwnd = WinInput.WindowOf(native);
        if (WinNative.GetForegroundWindow() != hwnd) WinNative.SetForegroundWindow(hwnd);
        // Two frames and the compositor's next present, so what MAUI last wrote is on screen.
        for (var frames = 0; frames < 2; frames++)
        {
            var frame = new TaskCompletionSource();
            void OnRendering(object? sender, object e) { Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnRendering; frame.TrySetResult(); }
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += OnRendering;
            await frame.Task;
        }
        await Task.Delay(50);
        var scale = native.XamlRoot!.RasterizationScale;
        var bounds = native.TransformToVisual(null).TransformBounds(new global::Windows.Foundation.Rect(0, 0, native.ActualWidth, native.ActualHeight));
        var origin = new WinNative.POINT { X = (int)Math.Round(bounds.X * scale), Y = (int)Math.Round(bounds.Y * scale) };
        WinNative.ClientToScreen(hwnd, ref origin);
        int width = Math.Max(1, (int)Math.Round(bounds.Width * scale)), height = Math.Max(1, (int)Math.Round(bounds.Height * scale));
        var bgra = WinNative.CaptureScreen(origin.X, origin.Y, width, height);
        var rgba = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            // GDI leaves alpha 0: the screen is opaque.
            rgba[i * 4] = bgra[i * 4 + 2];
            rgba[i * 4 + 1] = bgra[i * 4 + 1];
            rgba[i * 4 + 2] = bgra[i * 4];
            rgba[i * 4 + 3] = 255;
        }
        return new Snapshot(rgba, width, height, $"the screen over the element's presented bounds ({width}x{height} px)");
#else
        return await CaptureAsync(view);
#endif
    }
}
