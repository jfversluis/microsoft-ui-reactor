using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Testing;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Spec 905 §2.13 (K1, J4): Reactor's layouts are MAUI's stock types on both registries, so every type-based style
/// contract holds. The style matrix (shared with the device fixture <c>Layouts_StyleMatrix</c>) runs headlessly through
/// each registry's real factories against plain stock layouts; a plain subclass is the negative control.
/// </summary>
[Collection(nameof(GlobalLookState))]
public sealed class LayoutStyleMatrixTests : IDisposable
{
    private readonly Application? _previous = Application.Current;
    private readonly Application _app = new();

    public LayoutStyleMatrixTests()
    {
        ThemeSource.ForTests(AppTheme.Light);
        Application.Current = _app;
        StyleShields.CurrentApplication = () => _app;
    }

    public void Dispose()
    {
        Application.Current = _previous;
        StyleShields.CurrentApplication = static () => Application.Current;
        ThemeSource.ForTests(AppTheme.Light);
    }

    private sealed class Headless(Application app) : IStyleMatrixStage
    {
        public Application App => app;
        public Task Show(View root, View loaded) => Task.CompletedTask;
        public Task Settle(int milliseconds) => Task.CompletedTask;
    }

    public static TheoryData<string, bool> KindsOnBothRegistries()
    {
        var data = new TheoryData<string, bool>();
        foreach (var kind in LayoutStyleMatrix.Kinds)
        {
            data.Add(kind, false);
            data.Add(kind, true);
        }
        return data;
    }

    private static Layout ThroughRegistry(string kind, bool direct)
    {
        var host = new TestHost(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry());
        host.Render(LayoutStyleMatrix.Element(kind, forceControls: direct));
        return Assert.IsAssignableFrom<Layout>(host.RootView);
    }

    [Theory]
    [MemberData(nameof(KindsOnBothRegistries))]
    public void EachLayoutElement_MountsTheExactStockType(string kind, bool direct) =>
        Assert.Equal(LayoutStyleMatrix.Stock(kind).GetType(), ThroughRegistry(kind, direct).GetType());

    [Theory]
    [MemberData(nameof(KindsOnBothRegistries))]
    public async Task TheStyleMatrix_ReadsAsAStockLayout_ThroughTheRegistry_AndAPlainSubclassDoesnt(string kind, bool direct)
    {
        var stage = new Headless(_app);
        var stock = await LayoutStyleMatrix.Read(stage, kind, () => LayoutStyleMatrix.Stock(kind));
        Assert.Equal(23, stock.Count);
        Assert.DoesNotContain(stock, r => r.Reading.StartsWith("threw ", StringComparison.Ordinal) && r.Case[0] != 'R');

        var reactor = await LayoutStyleMatrix.Read(stage, kind, () => ThroughRegistry(kind, direct));
        Assert.Empty(LayoutStyleMatrix.Mismatches(stock, reactor));

        // The negative control: the matrix tells a subclass apart, in the same 17 cases as on every device (§2.1.12).
        var subclass = await LayoutStyleMatrix.Read(stage, kind, () => LayoutStyleMatrix.PlainSubclass(kind));
        var differs = LayoutStyleMatrix.Mismatches(stock, subclass).Select(m => m.Split(' ')[0]);
        Assert.Equal(["I1", "I2", "I5", "I6", "I7", "I8", "C1", "C3", "C5", "C6", "R1", "R3", "A1", "N1", "N2", "V1", "B1"], differs);
    }
}
