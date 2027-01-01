namespace ParityFixture;

/// <summary>Which of the fixture's three implementations runs (spec 909 §5.1): plain MAUI Controls (the "XAML"
/// variant, the original's side), Reactor on the direct registry, or Reactor on the Controls registry. Chosen at launch,
/// so one installed app serves all three: the PARITY_VARIANT environment variable (iOS, Mac Catalyst), a
/// `--variant &lt;name&gt;` argument (Windows) or a `variant` intent extra (Android, set in MainActivity).</summary>
public enum FixtureVariant { Xaml, Direct, Controls, D8 }

public static class Variant
{
    static FixtureVariant? _override;

    public static void Set(string? name) { if (Parse(name) is { } v) _override = v; }

    public static FixtureVariant Current
    {
        get
        {
            if (_override is { } o) return o;
            if (Parse(Environment.GetEnvironmentVariable("PARITY_VARIANT")) is { } e) return e;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "--variant" && Parse(args[i + 1]) is { } a) return a;
            return FixtureVariant.Xaml;
        }
    }

    static FixtureVariant? Parse(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "xaml" => FixtureVariant.Xaml,
        "direct" => FixtureVariant.Direct,
        "controls" => FixtureVariant.Controls,
        "d8" => FixtureVariant.D8,
        _ => null,
    };
}

/// <summary>The fixture's negative controls (spec 909 §5.3, rev 2.7): a mutant is selected at launch, like the variant, and
/// applied to the XAML variant only, so the one installed app serves every mutant without a build per mutant. The
/// PARITY_MUTANT environment variable (iOS, Mac Catalyst), `--mutant &lt;name&gt;` (Windows) or a `mutant` intent extra
/// (Android). Unset, nothing changes.</summary>
public static class Mutant
{
    static string? _override;

    public static void Set(string? name) { if (!string.IsNullOrWhiteSpace(name)) _override = name.Trim().ToLowerInvariant(); }

    public static string? Current
    {
        get
        {
            if (_override is { } o) return o;
            if (Environment.GetEnvironmentVariable("PARITY_MUTANT") is { Length: > 0 } e) return e.Trim().ToLowerInvariant();
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "--mutant") return args[i + 1].Trim().ToLowerInvariant();
            return null;
        }
    }

    public static bool Is(string name) => Current == name;
}

