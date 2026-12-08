using System.Runtime.CompilerServices;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Spec 908 WE2: MAUI coerces an entry's text to its <c>MaxLength</c> when the platform reports the text back
/// (<c>ITextInputExtensions.UpdateText</c>). Apple and Android report inside Reactor's write, so the coercion is an echo
/// there; Windows reports a turn later (W13, B3), outside the write scope, where the coerced text looked like input:
/// reported to the app and restored, so the entry showed the declared text MAUI's own entry truncates. The write records
/// the text it declared when MAUI will truncate it; the one text change that carries exactly that truncation is the
/// echo. Reactor doesn't truncate itself (Q-1): it shows what MAUI's handler shows.
/// </summary>
internal static class CoercedEcho
{
    private static readonly ConditionalWeakTable<object, string> s_written = new();

    /// <summary>Records <paramref name="text"/> written to <paramref name="view"/> if MAUI will coerce it.</summary>
    public static void Wrote(object view, string text, int maxLength)
    {
        if (maxLength >= 0 && text.Length > maxLength) s_written.AddOrUpdate(view, text);
        else s_written.Remove(view);
    }

    /// <summary>Whether a text change is MAUI's coercion of the recorded write; any change consumes the record.</summary>
    public static bool IsEcho(object view, string newText, int maxLength)
    {
        if (!s_written.TryGetValue(view, out var written)) return false;
        s_written.Remove(view);
        return maxLength >= 0 && written.Length > maxLength && newText == written[..maxLength];
    }
}
