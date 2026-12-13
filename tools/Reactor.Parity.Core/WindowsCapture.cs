using System.Globalization;
using System.Xml.Linq;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>PX1 on Windows: the window screenshot cropped to the client area below the caption region. WinCore reports
/// element rectangles relative to the window, whose screenshot includes the invisible resize frame (8 px at 100 %). The
/// frame inset is read from the caption buttons' right edge, the caption bottom from their bottom edge (N10).</summary>
public static class WindowsCapture
{
    public sealed record Crop(PixelRect Client, int CaptionBottom, int FrameInset);

    public static Crop? ClientCrop(string xml)
    {
        var doc = XDocument.Parse(xml);
        var window = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Window" && e.Attribute("width") is not null);
        if (window is null) return null;
        int W(XElement e, string a) => int.Parse(e.Attribute(a)?.Value ?? "0", CultureInfo.InvariantCulture);
        var buttons = doc.Descendants().Where(e => e.Name.LocalName == "Button" && (string?)e.Attribute("Name") is "Minimize" or "Maximize" or "Close"
            && e.Ancestors().Any(a => (string?)a.Attribute("Name") == "AppWindow Custom Title Bar")).ToList();
        if (buttons.Count == 0) return null;
        int width = W(window, "width"), height = W(window, "height");
        var right = buttons.Max(b => W(b, "x") + W(b, "width"));
        var inset = Math.Max(0, width - right);
        var captionBottom = buttons.Max(b => W(b, "y") + W(b, "height"));
        return new(new PixelRect(inset, captionBottom, width - 2 * inset, height - captionBottom - inset), captionBottom, inset);
    }
}
