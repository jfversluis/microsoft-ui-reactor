#if ANDROID
namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// A direct entry's text reaches its Android <c>EditText</c> only when it differs from what the field holds, as a Controls
/// <c>Entry</c>'s does. MAUI's core entry handler maps the text again whenever the keyboard, the password flag or the
/// read-only flag changes, and its core text mapping sets the text and puts the caret at the end every time (Controls'
/// <c>Entry</c> replaces that mapping with one that writes only a changed text). Writing the same text under a focused
/// field moves the caret and replaces the text the input method is composing: an input method composing the word at the
/// caret then replaced that word with an empty composition, so a keyboard change erased the user's text (the Android
/// emulator, <c>Entry_Selection_Characterization_Focused [direct]</c>: "text ''" in 4 of 6 runs). Only Reactor's direct
/// entries are affected; other entries keep MAUI's mapping.
/// </summary>
internal static class DirectEntryText
{
    private static readonly Lock s_gate = new();
    private static volatile bool s_installed;

    public static void Register()
    {
        if (s_installed) return;
        lock (s_gate)
        {
            if (s_installed) return;
            Microsoft.Maui.Handlers.EntryHandler.Mapper.ModifyMapping<IEntry, Microsoft.Maui.Handlers.IEntryHandler>(nameof(IEntry.Text), static (handler, view, previous) =>
            {
                if (view is Direct.DirectEntry && handler.PlatformView is { } field && (field.Text ?? "") == (view.Text ?? "")) return;
                previous?.Invoke(handler, view);
            });
            s_installed = true;
        }
    }
}
#endif
