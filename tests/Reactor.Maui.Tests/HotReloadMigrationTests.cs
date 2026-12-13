using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Spec 907 §6, headless: a hot-reload pass migrates the state of edited types (spec 049 §6) in every live context of every
/// root, nested roots included, before it renders. Real Edit-and-Continue edits a type in place (the same <see cref="Type"/>),
/// so naming the type as updated is the headless form of an edit (as WinUI's <c>HotReloadStateMigrationTests</c>).
/// RerenderAll reaches every live root in the process, so these run alone.
/// </summary>
[Collection(nameof(NavigationHotReloadTests))]
public sealed class HotReloadMigrationTests
{
    public sealed class Shape
    {
        public int Count;
        public string? Name;
    }

    public sealed class Unrelated
    {
        public int N;
    }

    private sealed class Outer : Component
    {
        public static Shape? Seen;
        public static int Renders;

        public override Element Render()
        {
            Renders++;
            var (shape, _) = UseState(new Shape { Count = 1, Name = "outer" });
            Seen = shape;
            return VStack(
                Label($"outer {shape.Count}"),
                Component<Inner>(),
                XamlHost(0, ctx => new ContentView { Content = ctx.CreateReactorView(Component<Nested>()) }));
        }
    }

    private sealed class Inner : Component
    {
        public static Shape? Seen;

        public override Element Render()
        {
            var (shape, _) = UseState(new Shape { Count = 10, Name = "inner" });
            Seen = shape;
            return Label($"inner {shape.Count} {shape.Name}");
        }
    }

    // In a child root (a XamlHost's nested tree), which migrates in its own root's pass.
    private sealed class Nested : Component
    {
        public static Shape? Seen;

        public override Element Render()
        {
            var shape = UseMemo(() => new Shape { Count = 100, Name = "nested" });
            Seen = shape;
            return Label($"nested {shape.Count}");
        }
    }

    private static TestHost Mount()
    {
        Outer.Seen = Inner.Seen = Nested.Seen = null;
        Outer.Renders = 0;
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Component<Outer>());
        host.Scheduler.Drain();
        Assert.NotNull(Outer.Seen);
        Assert.NotNull(Inner.Seen);
        Assert.NotNull(Nested.Seen);
        return host;
    }

    [Fact]
    public void APassWithAnEditedType_MigratesItsStateInEveryContext_NestedRootsIncluded_KeepingTheFields()
    {
        var host = Mount();
        var (outer, inner, nested) = (Outer.Seen!, Inner.Seen!, Nested.Seen!);
        outer.Count = 5; // state the app changed since the mount survives the migration

        ReactorRoot.RerenderAllMigratingForTests(new HashSet<Type> { typeof(Shape) });
        host.Scheduler.Drain();

        Assert.NotSame(outer, Outer.Seen);
        Assert.NotSame(inner, Inner.Seen);
        Assert.NotSame(nested, Nested.Seen);
        Assert.Equal((5, "outer"), (Outer.Seen!.Count, Outer.Seen.Name));
        Assert.Equal((10, "inner"), (Inner.Seen!.Count, Inner.Seen.Name));
        Assert.Equal((100, "nested"), (Nested.Seen!.Count, Nested.Seen.Name));
        Assert.Equal("outer 5", Assert.IsType<MauiLabel>(((IList<IView>)host.RootView!)[0]).Text);
    }

    [Fact]
    public void APassWithoutTheType_OrWithoutATypeList_KeepsTheState_AndStillRenders()
    {
        var host = Mount();
        var (outer, inner, nested) = (Outer.Seen!, Inner.Seen!, Nested.Seen!);

        ReactorRoot.RerenderAllMigratingForTests(new HashSet<Type> { typeof(Unrelated) });
        host.Scheduler.Drain();
        Assert.Equal(2, Outer.Renders);
        ReactorRoot.RerenderAll(null);
        host.Scheduler.Drain();
        Assert.Equal(3, Outer.Renders);

        Assert.Same(outer, Outer.Seen);
        Assert.Same(inner, Inner.Seen);
        Assert.Same(nested, Nested.Seen);
    }

    [Fact]
    public void WithoutTheRuntimesMetadataUpdates_APassMigratesNothing_AndStillRenders()
    {
        // The gate (WinUI's, PR #31 M4) at the migration's call: a test host has no metadata updates.
        Assert.False(global::System.Reflection.Metadata.MetadataUpdater.IsSupported, "the precondition: a host without metadata updates");
        var host = Mount();
        var (outer, inner) = (Outer.Seen!, Inner.Seen!);

        ReactorRoot.RerenderAll(new HashSet<Type> { typeof(Shape) });
        host.Scheduler.Drain();

        Assert.Equal(2, Outer.Renders);
        Assert.Same(outer, Outer.Seen);
        Assert.Same(inner, Inner.Seen);
    }

    // ── PR #31 M3: a realized cell the parent's flush renders is migrated before it renders ──

    private sealed class Cell : Component<string>
    {
        public static readonly List<Shape> Seen = [];

        public override Element Render()
        {
            var (shape, _) = UseState(new Shape { Count = 7, Name = Props });
            Seen.Add(shape);
            return Label($"{Props} {shape.Count}");
        }
    }

    private sealed class List : Component
    {
        public static int Renders;
        public static string Edit = "";

        // What an edited template does: the cell receives something else, so the list's update renders it.
        public override Element Render()
        {
            Renders++;
            return CollectionView(["a"], s => s, s => Component<Cell, string>(s + Edit));
        }
    }

    [Fact]
    public void ARealizedCellTheParentsFlushRenders_SeesMigratedState_InItsFirstRenderOfThePass()
    {
        Cell.Seen.Clear();
        List.Renders = 0;
        List.Edit = "";
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Component<List>());
        var cell = Cells.Realize(host.View<CollectionView>(), 0);
        host.Scheduler.Drain();
        Assert.NotEmpty(Cell.Seen);
        var original = Cell.Seen[^1];
        var before = Cell.Seen.Count;

        List.Edit = "'";
        ReactorRoot.RerenderAllMigratingForTests(new HashSet<Type> { typeof(Shape) });
        // The list's pass first (its root was created first): its flush renders the realized cell synchronously.
        host.Scheduler.RunOne();
        Assert.Equal(2, List.Renders);
        Assert.True(Cell.Seen.Count > before, "the positive control: the list's pass rendered the realized cell");
        host.Scheduler.Drain();

        Assert.All(Cell.Seen.Skip(before), seen => Assert.NotSame(original, seen));
        Assert.Equal((7, "a"), (Cell.Seen[^1].Count, Cell.Seen[^1].Name));
        GC.KeepAlive(cell);
    }
}
