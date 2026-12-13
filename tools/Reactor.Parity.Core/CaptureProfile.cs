using System.Security.Cryptography;
using System.Text;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>A capture profile (spec 909 PX7, T9): hard fields change what is drawn, soft fields the tools around it.</summary>
public sealed record CaptureProfile(IReadOnlyDictionary<string, string> Hard, IReadOnlyDictionary<string, string> Soft)
{
    public static readonly IReadOnlyList<string> HardFields =
    [
        "device", "os-runtime", "capture-size", "scale", "theme", "locale", "font-scale", "configuration", "maui-version", "structural-masks",
    ];

    public static readonly IReadOnlyList<string> SoftFields =
    [
        "runner-image", "sdk", "workload-set", "appium", "drivers", "client",
    ];

    public string HardHash => Hashing.OfFields(Hard, HardFields);
}

public enum ProfileChange { Same, Soft, Hard }

public static class Profiles
{
    /// <summary>A missing field counts as a change: a fingerprint must be complete.</summary>
    public static ProfileChange Compare(CaptureProfile calibrated, CaptureProfile run)
    {
        foreach (var f in CaptureProfile.HardFields)
            if (calibrated.Hard.GetValueOrDefault(f) is not { } a || run.Hard.GetValueOrDefault(f) is not { } b || a != b) return ProfileChange.Hard;
        foreach (var f in CaptureProfile.SoftFields)
            if (calibrated.Soft.GetValueOrDefault(f) is not { } a || run.Soft.GetValueOrDefault(f) is not { } b || a != b) return ProfileChange.Soft;
        return ProfileChange.Same;
    }

    /// <summary>§4.6/PX7: a soft change recalibrates; within 2× of the recorded thresholds it proceeds without blocking.</summary>
    public static bool WithinDrift(Thresholds recorded, Thresholds fresh) =>
        Ratio(recorded.MaxPct, fresh.MaxPct) <= 2 && Ratio(recorded.MaxBlob, fresh.MaxBlob) <= 2 && Ratio(recorded.MaxMean, fresh.MaxMean) <= 2
        && Math.Abs(recorded.Tol - fresh.Tol) <= Math.Max(recorded.Tol, fresh.Tol);

    static double Ratio(double a, double b) => a == 0 && b == 0 ? 1 : a == 0 || b == 0 ? double.PositiveInfinity : Math.Max(a, b) / Math.Min(a, b);
}

public static class Hashing
{
    public static string OfFields(IReadOnlyDictionary<string, string> values, IReadOnlyList<string> order)
    {
        var sb = new StringBuilder();
        foreach (var f in order) sb.Append(f).Append('=').Append(values.GetValueOrDefault(f) ?? "<missing>").Append('\n');
        return Hex(sb.ToString());
    }

    /// <summary>Control currency (§6, T10, U1, Y4): a content hash over named inputs, each a path (or label) and its
    /// content's hash, order-independent.</summary>
    public static string OfInputs(IEnumerable<KeyValuePair<string, string>> inputs) =>
        Hex(string.Join('\n', inputs.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "\0" + kv.Value)));

    public static string Hex(string s) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
