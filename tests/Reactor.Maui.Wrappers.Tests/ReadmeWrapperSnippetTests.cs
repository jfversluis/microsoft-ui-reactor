using global::Reactor.Maui.DeviceTests.Wrappers;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using Syncfusion.Maui.Toolkit.Charts;
using Syncfusion.Maui.Toolkit.SegmentedControl;
using Microsoft.UI.Reactor.Maui;

namespace Microsoft.UI.Reactor.Maui.Wrappers.Tests;

/// <summary>
/// The README's generated-wrapper snippet (spec 907 §5), as written there, on the real packages' plain net builds,
/// headless: the declarations are the validation set's (InteropWrappers.cs).
/// </summary>
public class ReadmeWrapperSnippetTests
{
    private sealed class Immediate : IRenderScheduler
    {
        public bool CheckAccess() => true;
        public void Post(Action work) => work();
    }

    public sealed record Slice(string Name, double Value);

    private static (ReactorRoot Root, Func<object?> Native) Mount(Element element, bool direct = false)
    {
        object? native = null;
        var root = new ReactorRoot(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry(), new Immediate(), n => native = n);
        root.Render(element);
        return (root, () => native);
    }

    [Fact]
    public void TheChartSnippet_MountsTheSeries_IntoTheChartsOwnCollection_AndMovesThem()
    {
        var data = new List<Slice> { new("a", 3), new("b", 5) };
        Element Chart(params string[] keys) => CircularChartElement.SfCircularChart(series: [
            .. keys.Select(k => (Element?)(DoughnutSeriesElement.DoughnutSeries(itemsSource: data, xBindingPath: "Name", yBindingPath: "Value") with { Key = k })),
        ]).Height(200);
        var (root, native) = Mount(Chart("sales", "costs"));
        var chart = Assert.IsType<SfCircularChart>(native());
        var collection = chart.Series;
        Assert.Equal(2, collection.Count);
        var (sales, costs) = (collection[0], collection[1]);
        Assert.Same(data, sales.ItemsSource);
        Assert.Equal("Name", sales.XBindingPath);

        root.Render(Chart("costs", "sales"));
        Assert.Same(collection, chart.Series);
        Assert.Same(costs, collection[0]);
        Assert.Same(sales, collection[1]);
        root.Render(Chart("sales"));
        Assert.Same(sales, Assert.Single(collection));
        root.Unmount();
    }

    [Fact]
    public void TheSegmentedSnippet_WritesItemsAndSelection_AtTheFirstParent()
    {
        var segments = new List<SfSegmentItem> { new() { Text = "Light" }, new() { Text = "Dark" }, new() { Text = "System" } };
        var changes = new List<int?>();
        var index = 2;
        Element Tree() => SegmentedElement.SfSegmentedControl(itemsSource: segments, selectedIndex: index, onSelectedIndexChanged: i => { changes.Add(i); index = i ?? 0; });
        var (root, native) = Mount(Tree());
        var seg = Assert.IsType<SfSegmentedControl>(native());
        // WG11: nothing written before the control has a parent.
        Assert.Null(seg.ItemsSource);
        _ = new ContentView { Content = seg };
        Assert.Same(segments, seg.ItemsSource);
        Assert.Equal(2, seg.SelectedIndex);
        Assert.Empty(changes);

        // (Syncfusion raises SelectionChanged only once the control is loaded, so the echo and the user's changes are
        // the device fixture's, Wrappers_Segmented.) An update writes the new declaration at once.
        index = 1;
        root.Render(Tree());
        Assert.Equal(1, seg.SelectedIndex);
        root.Unmount();
    }
}
