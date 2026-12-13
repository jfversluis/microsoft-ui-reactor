using System.Text.RegularExpressions;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>AutomationId rules (spec 909 PI1–PI3).</summary>
public static partial class Ids
{
    /// <summary>PI2's alphabet for ids the patch adds: an app prefix, an underscore, then lower-case words.</summary>
    [GeneratedRegex("^[a-z][a-z0-9]*_[a-z0-9_]+$")]
    public static partial Regex ManifestAlphabet();

    public static bool IsValidAddedId(string id) => ManifestAlphabet().IsMatch(id);

    /// <summary>Android reports an AutomationId as the view's resource id, <c>&lt;package&gt;:id/&lt;id&gt;</c> (D5). Returns the
    /// id for the app's own package, and null for another package's resource id or a resource id without the prefix.</summary>
    public static string? NormalizeAndroid(string? resourceId, string appPackage)
    {
        if (string.IsNullOrEmpty(resourceId)) return null;
        var prefix = appPackage + ":id/";
        return resourceId.StartsWith(prefix, StringComparison.Ordinal) && resourceId.Length > prefix.Length
            ? resourceId[prefix.Length..]
            : null;
    }

    /// <summary>The bound-key rule (PI4.1): a key value sanitized to the id alphabet, identically for both apps.</summary>
    public static string SanitizeKey(string key)
    {
        Span<char> buf = stackalloc char[key.Length];
        int n = 0;
        foreach (var c in key.ToLowerInvariant())
            buf[n++] = c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '_';
        return new string(buf[..n]);
    }
}
