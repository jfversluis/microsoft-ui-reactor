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
    public static SemanticHeadingLevel Heading(bool f) => f ? SemanticHeadingLevel.None : SemanticHeadingLevel.Level1;

    public sealed record Item(string Key, string Title);

    /// <summary>An item's bound-key id (spec 909 PI4.1), as the XAML variant's binding formats it.</summary>
    public static string ItemId(Item i) => "fx_" + i.Key;

    public static readonly IReadOnlyList<Item> Items =
        Enumerable.Range(0, 40).Select(i => new Item($"item_{i:00}", $"Item {i:00}")).ToList();
}
