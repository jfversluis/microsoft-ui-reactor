using System.Collections.Concurrent;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>How a font family was found (spec 905 §2.10 rule 3).</summary>
internal enum FontClass
{
    Registered,
    Available,
    Asset,
    SystemAlias,
    SystemFamily,
    Missing,
    SuspectedFallback,
    Unknown,
}

/// <summary>The platform side of font evidence; the device's, or a stub in headless tests.</summary>
internal interface IFontPlatform
{
    /// <summary>"Apple", "Android" or "Other".</summary>
    string Kind { get; }

    /// <summary>Android's API level; 0 elsewhere.</summary>
    int ApiLevel { get; }

    /// <summary>The font manager's identity, so reports are once per family per app and font manager.</summary>
    object Manager { get; }

    /// <summary>Whether the app's <c>IFontRegistrar</c> has a file for <paramref name="family"/> (no native lookup).</summary>
    bool Registered(string family);

    /// <summary>Apple: <c>UIFont.FromName</c> or a non-empty <c>FontNamesForFamilyName</c> (neither logs).</summary>
    bool Available(string family);

    /// <summary>Android: the name, or with MAUI's extensions, in the asset listing read once.</summary>
    bool Asset(string family);

    /// <summary>Android 14+: the platform view's resolved <c>Typeface.SystemFontFamilyName</c>, or null.</summary>
    string? ResolvedSystemFamily(object platformView);

    /// <summary>Apple: whether the platform view's resolved font, of a single-face family, lacks <paramref name="trait"/>.</summary>
    bool LacksTrait(object platformView, FontAttributes trait);
}

/// <summary>
/// Font evidence and diagnostics (spec 905 §2.10): when a family first reaches a handler, Reactor classifies it from
/// evidence that doesn't log, and reports a family that isn't registered or installed — definitely on iOS and Mac
/// Catalyst, as a suspected fallback on Android 14+ — once per normalized family per app and font manager. Sizes and
/// attributes don't repeat it. iOS and Mac Catalyst ignore Bold and Italic on a single-face family: reported once per
/// family and trait.
/// </summary>
internal static class FontEvidence
{
    // Keyed by the font manager and the family as written, compared normalized (MAUI's rule: trimmed, case-insensitive),
    // so a check for a known family allocates nothing: every text view with a family checks at mount.
    private static readonly ConcurrentDictionary<(object Manager, string Family), FontClass> Classified = new(FamilyComparer.Instance);
    // The traits already checked for a family, as flags.
    private static readonly ConcurrentDictionary<(object Manager, string Family), FontAttributes> TraitsChecked = new(FamilyComparer.Instance);
    private static IFontPlatform? s_platform;

    private sealed class FamilyComparer : IEqualityComparer<(object Manager, string Family)>
    {
        public static readonly FamilyComparer Instance = new();

        public bool Equals((object Manager, string Family) a, (object Manager, string Family) b) =>
            ReferenceEquals(a.Manager, b.Manager) && a.Family.AsSpan().Trim().Equals(b.Family.AsSpan().Trim(), StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((object Manager, string Family) key) =>
            HashCode.Combine(global::System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Manager),
                string.GetHashCode(key.Family.AsSpan().Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The platform port: the device's by default; a stub in tests.</summary>
    internal static IFontPlatform Platform
    {
        get => s_platform ??= CreatePlatform();
        set => s_platform = value;
    }

    /// <summary>How many native lookups classification made; for tests.</summary>
    internal static int NativeLookups;

    internal static void ResetForTests(IFontPlatform? platform)
    {
        Classified.Clear();
        TraitsChecked.Clear();
        s_platform = platform;
        NativeLookups = 0;
    }

    private static readonly string[] SystemAliases = ["sansserif", "sans-serif", "serif", "monospace"];
    private static readonly string[] WeightSuffixes = ["-light", "-medium", "-black", "-thin"];

    /// <summary>MAUI's Android normalization (FontManager.Android.cs): case-insensitive, its system aliases.</summary>
    internal static string Normalize(string family) => family.Trim().ToLowerInvariant();

    internal static bool IsSystemAlias(string normalized) =>
        Array.IndexOf(SystemAliases, normalized) >= 0
        || normalized.StartsWith("sansserif-", StringComparison.Ordinal)
        || normalized.StartsWith("sans-serif-", StringComparison.Ordinal);

    /// <summary>The name, and on Android 9+ the name without a weight suffix.</summary>
    internal static IEnumerable<string> Candidates(string family, IFontPlatform platform)
    {
        yield return family;
        if (platform.Kind != "Android" || platform.ApiLevel < 28) yield break;
        foreach (var suffix in WeightSuffixes)
            if (family.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && family.Length > suffix.Length)
                yield return family[..^suffix.Length];
    }

    /// <summary>
    /// Called when a host's applied element first carries <paramref name="family"/> (both registries). Classifies it
    /// once; a classification that needs the platform view (Android 14+'s resolved family, Apple's traits) waits for
    /// the view's handler.
    /// </summary>
    public static void Check(string? family, FontAttributes attributes, object view)
    {
        if (string.IsNullOrWhiteSpace(family)) return;
        var platform = Platform;
        var key = (platform.Manager, family);
        if (!Classified.TryGetValue(key, out var found))
        {
            found = Classify(family, Normalize(family), platform);
            if (found != FontClass.Unknown) Classified[key] = found;
            if (found == FontClass.Missing) Report(key, family, definite: true);
        }
        var undecided = found == FontClass.Unknown;
        var traits = platform.Kind == "Apple" && attributes != FontAttributes.None && found is FontClass.Registered or FontClass.Available
            && (TraitsChecked.GetValueOrDefault(key) & attributes) != attributes;
        if (!undecided && !traits) return;
        Decide(key, family, attributes, view, platform, undecided, traits);
    }

    // Apart from Check, so its closure is allocated only when there is something to decide.
    private static void Decide((object Manager, string Family) key, string family, FontAttributes attributes, object view, IFontPlatform platform, bool undecided, bool traits)
    {
        WhenConnected(view, platformView =>
        {
            if (undecided && !Classified.ContainsKey(key))
            {
                var normalized = Normalize(family);
                var resolved = platform.ResolvedSystemFamily(platformView);
                DecidedForTests?.Invoke(family, resolved);
                var fallback = resolved is not null && !string.Equals(Normalize(resolved), normalized, StringComparison.Ordinal)
                    && IsSystemAlias(Normalize(resolved));
                Classified[key] = fallback ? FontClass.SuspectedFallback : FontClass.SystemFamily;
                if (fallback) Report(key, family, definite: false);
            }
            if (traits) CheckTraits(key, family, attributes, platformView, platform);
        });
    }

    private static FontClass Classify(string family, string normalized, IFontPlatform platform)
    {
        if (IsSystemAlias(normalized)) return FontClass.SystemAlias;
        foreach (var candidate in Candidates(family, platform))
            if (platform.Registered(candidate)) return FontClass.Registered;
        switch (platform.Kind)
        {
            case "Apple":
                NativeLookups++;
                return platform.Available(family) ? FontClass.Available : FontClass.Missing;
            case "Android":
                foreach (var candidate in Candidates(family, platform))
                {
                    NativeLookups++;
                    if (platform.Asset(candidate)) return FontClass.Asset;
                }
                // Android 14+ resolves through the view's typeface; below, MAUI's own warning remains.
                return platform.ApiLevel >= 34 ? FontClass.Unknown : FontClass.SystemFamily;
            default:
                return FontClass.SystemFamily;
        }
    }

    private static void CheckTraits((object, string) key, string family, FontAttributes attributes, object platformView, IFontPlatform platform)
    {
        foreach (var trait in (ReadOnlySpan<FontAttributes>)[FontAttributes.Bold, FontAttributes.Italic])
        {
            if (!attributes.HasFlag(trait)) continue;
            var checkedBefore = TraitsChecked.GetValueOrDefault(key);
            if ((checkedBefore & trait) != 0) continue;
            TraitsChecked[key] = checkedBefore | trait;
            if (!platform.LacksTrait(platformView, trait)) continue;
            var message = $"The font family '{family}' has no {trait} face, and iOS and Mac Catalyst don't synthesize one: FontAttributes.{trait} has no effect.";
            LookReports.Observer?.Invoke("FontTrait", message);
            Core.Diagnostics.DiagnosticLog.Warning(Core.Diagnostics.LogCategory.Reactor, "FontTrait", message);
        }
    }

    private static void Report((object Manager, string Family) key, string family, bool definite)
    {
        var message = definite
            ? $"The font family '{family}' isn't registered (MauiAppBuilder.ConfigureFonts) or installed; the system font is used instead."
            : $"The font family '{family}' isn't registered or an asset, and the view renders the system font: it probably fell back.";
        LookReports.Once($"Font:{(global::System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Manager))}:{Normalize(family)}", "FontFamily", message);
    }

    /// <summary>
    /// Runs a decision after the handler that just connected has set up the view: MAUI assigns a handler before it creates
    /// the platform view and maps the properties (a direct view raises its change there), so the decision is posted to
    /// the UI thread's dispatcher; at once where there is none (headless). A seam for tests.
    /// </summary>
    internal static Action<Action>? AfterMappings { get; set; }

    /// <summary>Called with a family and the platform view's resolved family when a decision reads it; for device diagnostics.</summary>
    internal static Action<string, string?>? DecidedForTests { get; set; }

    internal static int DeferredForTests;

    private static void Deferred(Action work)
    {
        if (AfterMappings is { } defer) defer(work);
        else if (Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread() is { } dispatcher) { DeferredForTests++; dispatcher.Dispatch(work); }
        else work();
    }

    // Runs once the view has a platform view: now (it's mapped), or after its next handler connection's mappings.
    private static void WhenConnected(object view, Action<object> action)
    {
        if (view is IView { Handler.PlatformView: { } platformView })
        {
            action(platformView);
            return;
        }
        switch (view)
        {
            case VisualElement controls:
                void OnControls(object? sender, EventArgs e)
                {
                    if (controls.Handler is null) return;
                    controls.HandlerChanged -= OnControls;
                    Deferred(() => { if (controls.Handler?.PlatformView is { } connected) action(connected); });
                }
                controls.HandlerChanged += OnControls;
                break;
            case DirectView direct:
                void OnDirect()
                {
                    // Assigned mid-setup: the platform view and the mappings come after, so both are read once it ends.
                    if (direct.Handler is null) return;
                    direct.HandlerChanged -= OnDirect;
                    Deferred(() => { if (direct.Handler?.PlatformView is { } connected) action(connected); });
                }
                direct.HandlerChanged += OnDirect;
                break;
        }
    }

    private static IFontPlatform CreatePlatform() => new DeviceFontPlatform();

    /// <summary>The device's evidence.</summary>
    private sealed class DeviceFontPlatform : IFontPlatform
    {
#if ANDROID
        private HashSet<string>? _assets;
#endif

        public string Kind =>
#if IOS || MACCATALYST
            "Apple";
#elif ANDROID
            "Android";
#else
            "Other";
#endif

        public int ApiLevel =>
#if ANDROID
            (int)global::Android.OS.Build.VERSION.SdkInt;
#else
            0;
#endif

        private static IFontRegistrar? Registrar =>
            IPlatformApplication.Current?.Services.GetService(typeof(IFontRegistrar)) as IFontRegistrar;

        public object Manager => Registrar ?? (object)this;

        public bool Registered(string family) => Registrar?.GetFont(family) is not null;

        public bool Available(string family)
        {
#if IOS || MACCATALYST
            // FontNamesForFamilyName returns null, not an empty array, for an unknown family.
            return UIKit.UIFont.FromName(family, 12) is not null || UIKit.UIFont.FontNamesForFamilyName(family) is { Length: > 0 };
#else
            return false;
#endif
        }

        public bool Asset(string family)
        {
#if ANDROID
            _assets ??= [.. (global::Android.App.Application.Context.Assets?.List("") ?? []).Select(static a => a.ToLowerInvariant())];
            var name = family.ToLowerInvariant();
            return _assets.Contains(name) || _assets.Contains(name + ".ttf") || _assets.Contains(name + ".otf");
#else
            return false;
#endif
        }

        public string? ResolvedSystemFamily(object platformView)
        {
#if ANDROID
            if (!OperatingSystem.IsAndroidVersionAtLeast(34) || platformView is not global::Android.Widget.TextView text) return null;
            return text.Typeface?.SystemFontFamilyName;
#else
            return null;
#endif
        }

        public bool LacksTrait(object platformView, FontAttributes trait)
        {
#if IOS || MACCATALYST
            var font = platformView switch
            {
                UIKit.UILabel label => label.Font,
                UIKit.UIButton button => button.TitleLabel?.Font,
                UIKit.UITextField field => field.Font,
                UIKit.UITextView view => view.Font,
                _ => null,
            };
            if (font is null || UIKit.UIFont.FontNamesForFamilyName(font.FamilyName) is not { Length: 1 }) return false;
            var traits = font.FontDescriptor.SymbolicTraits;
            return trait == FontAttributes.Bold
                ? !traits.HasFlag(UIKit.UIFontDescriptorSymbolicTraits.Bold)
                : !traits.HasFlag(UIKit.UIFontDescriptorSymbolicTraits.Italic);
#else
            return false;
#endif
        }
    }
}
