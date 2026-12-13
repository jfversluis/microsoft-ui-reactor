using Microsoft.Maui.Handlers;

namespace Microsoft.UI.Reactor.Maui.Direct;

/// <summary>
/// MAUI's label handler plus word wrapping. Core's <see cref="ILabel"/> has no line-break mode:
/// Controls maps <c>Label.LineBreakMode</c>, which defaults to word wrap, so without this a direct
/// label would keep the platform default (a single truncated line on iOS and Mac Catalyst).
/// </summary>
public sealed class DirectLabelHandler : LabelHandler
{
    public static readonly IPropertyMapper<ILabel, ILabelHandler> DirectMapper =
        new PropertyMapper<ILabel, ILabelHandler>(Mapper)
        {
            ["ReactorWordWrap"] = MapWordWrap,
        };

    public DirectLabelHandler()
        : base(DirectMapper)
    {
    }

    private static void MapWordWrap(ILabelHandler handler, ILabel label)
    {
#if IOS || MACCATALYST
        handler.PlatformView.Lines = 0;
        handler.PlatformView.LineBreakMode = UIKit.UILineBreakMode.WordWrap;
#elif ANDROID
        handler.PlatformView.SetSingleLine(false);
        handler.PlatformView.SetMaxLines(int.MaxValue);
        handler.PlatformView.Ellipsize = null;
#elif WINDOWS
        handler.PlatformView.TextWrapping = global::Microsoft.UI.Xaml.TextWrapping.WrapWholeWords;
        handler.PlatformView.TextTrimming = global::Microsoft.UI.Xaml.TextTrimming.None;
#endif
    }
}

/// <summary>
/// MAUI's entry handler with, on Android, a text mapping that writes only a text the field doesn't hold, as a Controls
/// <c>Entry</c>'s does. MAUI's core Android mapping sets the text unconditionally, and maps it again whenever the keyboard,
/// the password flag or the read-only flag changes: an unchanged text written under a focused field puts the caret at
/// the end and replaces what the input method is composing (on the Android emulator a keyboard change erased the user's
/// text: ledger, round 2). The same held for the text a user's keystroke brought to <c>MaxLength</c>, which
/// <see cref="DirectEntry"/> maps back for MAUI's truncation. On iOS UIKit keeps the caret for an equal text (the
/// MaxLength fixture is green there without the comparison), and Windows' mapping already compares. A text that did
/// change runs <see cref="EntryHandler.Mapper"/>'s current text mapping, the app's customizations of it included; an
/// unchanged one on Android runs none of it.
/// </summary>
public sealed class DirectEntryHandler : EntryHandler
{
    public static readonly IPropertyMapper<IEntry, IEntryHandler> DirectMapper =
        new PropertyMapper<IEntry, IEntryHandler>(Mapper)
        {
            [nameof(IEntry.Text)] = MapTextIfChanged,
        };

    public DirectEntryHandler()
        : base(DirectMapper)
    {
    }

    private static void MapTextIfChanged(IEntryHandler handler, IEntry entry)
    {
#if ANDROID
        if (handler.PlatformView is { } field && (field.Text ?? "") == (entry.Text ?? "")) return;
#endif
        // EntryHandler.Mapper's text mapping as it is at this call, not MAUI's static MapText: what an app appended to or
        // modified on it (AppendToMapping, ModifyMapping) still reaches a direct entry whose text changed.
        if (EntryHandler.Mapper.GetProperty(nameof(IEntry.Text)) is { } current) current(handler, entry);
        else MapText(handler, entry);
    }
}
