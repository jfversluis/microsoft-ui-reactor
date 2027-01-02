namespace ParityFixture;

/// <summary>The values every variant shows, before and after the Flip button (spec 909 V-2: each field flips).</summary>
public static class FixtureData
{
    public static string Status(bool f) => f ? "Flipped" : "Initial";
    public static double Slider(bool f) => f ? 0.7 : 0.3;
    public static double Stepper(bool f) => f ? 2 : 1;
    public static string EntryText(bool f) => f ? "xyz" : "abc";
    public static string EmptyPlaceholder(bool f) => f ? "Blank" : "Empty";
    public static string EntryHint(bool f) => f ? "Other hint" : "Entry hint";
    public static string ButtonDescription(bool f) => f ? "Secondary action" : "Primary action";
    // A button's own text flips too, so V-2 proves the text cell on the button role (Android's NC-text survived
    // without it: run 49194431096).
    public static string TargetText(bool f) => f ? "Goal" : "Target";
    public static SemanticHeadingLevel Heading(bool f) => f ? SemanticHeadingLevel.None : SemanticHeadingLevel.Level1;

    public sealed record Item(string Key, string Title);

    /// <summary>Rev 3.7: the configuration this process launched with, as the harness's LaunchConfig.Describe writes it.</summary>
    // rev 3.11: NC-launch-config, the launch check's positive control, reports itself unmutated — the harness must fail
    // the side as `launch` before comparing anything
    public static string LaunchDescription() =>
        $"variant={Variant.Current.ToString().ToLowerInvariant()};mutant={(string.IsNullOrWhiteSpace(Mutant.Current) || Mutant.Current == "nc-launch-config" ? "none" : Mutant.Current)}";

    /// <summary>An item's bound-key id (spec 909 PI4.1), as the XAML variant's binding formats it.</summary>
    public static string ItemId(Item i) => "fx_" + i.Key;

    /// <summary>The unkeyed list's rows (viewport slots, PI4.2): every row's id is the literal template id fx_slot.</summary>
    public static IReadOnlyList<string> Slots(bool reversed)
    {
        var rows = Enumerable.Range(1, 6).Select(i => $"Slot {i}").ToList();
        if (reversed) rows.Reverse();
        return rows;
    }

    /// <summary>The keyed list; NC-item-missing (rev 3.5) leaves the first item out — a keyed item's missing id (PI5), the
    /// control every platform must catch (WeatherTwentyOne's own list is empty on Apple: loss:w21-favourites-apple).</summary>
    /// <remarks>Computed on access, not a static initializer: Android's mutant arrives with the launch intent, which may be
    /// read after this class is first touched.</remarks>
    public static IReadOnlyList<Item> Items =>
        Enumerable.Range(0, 40).Where(i => i > 0 || !Mutant.Is("nc-item-missing")).Select(i => new Item($"item_{i:00}", $"Item {i:00}")).ToList();

    // V-11 (PR2's contamination test): a preference and a file written through the app. After PR1's app-scoped reset,
    // the next launch must read "none/nofile"; a reset that misses either shows the stale half.
    static string StoredFile => Path.Combine(FileSystem.AppDataDirectory, AppInfo.PackageName, "stored.txt");

    public static string Stored() => $"{Preferences.Default.Get("parity_stored", "none")}/{(File.Exists(StoredFile) ? "file" : "nofile")}";

    public static string Store()
    {
        Preferences.Default.Set("parity_stored", "written");
        Directory.CreateDirectory(Path.GetDirectoryName(StoredFile)!);
        File.WriteAllText(StoredFile, "written");
        return Stored();
    }
}
