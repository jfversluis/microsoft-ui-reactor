using static Reactor.Maui.DeviceTests.FixtureContext;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Diagnostics (round 4, item 0; on demand): what a full collection's pause in this app is made of. Each row times a
/// forced gen1 and gen2 (blocking, not compacting; median of three) with one more kind of object alive: plain managed
/// objects, strong GC handles, dependent handles (a ConditionalWeakTable's entries), WinRT objects behind CsWinRT
/// references, and XAML elements (out of the tree, then in it).
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> GcAnatomyFixtures() =>
    [
        new("Diag_Gen2PauseAnatomy_Windows", DiagGen2Anatomy, 300, OnDemand: true),
    ];

    private static async Task DiagGen2Anatomy(FixtureContext c)
    {
#if WINDOWS
        static double Time(int gen)
        {
            var before = GC.GetTotalPauseDuration();
            GC.Collect(gen, GCCollectionMode.Forced, blocking: true, compacting: false);
            return (GC.GetTotalPauseDuration() - before).TotalMilliseconds;
        }
        static double Median(int gen)
        {
            var t = new[] { Time(gen), Time(gen), Time(gen) };
            Array.Sort(t);
            return t[1];
        }
        string Row(string what)
        {
            Time(2);
            var g1 = Median(1);
            var g2 = Median(2);
            var line = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{what}: gen1 {g1:0.0} ms, gen2 {g2:0.0} ms; GC handles {GcEvents.HeapStats.Handles}, heap {GC.GetTotalMemory(false) / 1048576.0:0.0} MB");
            Console.WriteLine("REACTOR-GC-ANATOMY " + line);
            Note(line);
            return line;
        }
        c.Show(Microsoft.UI.Reactor.Maui.Factories.Label("anatomy"));
        await c.Settle(500);
        Row("baseline");
        var n = int.TryParse(Environment.GetEnvironmentVariable("REACTOR_DIAG_ANATOMY_N"), out var parsed) ? parsed : 20_000;
        {
            var objects = Enumerable.Range(0, n * 10).Select(_ => new object[4]).ToList();
            Row($"+{n * 10} managed objects");
            GC.KeepAlive(objects);
        }
        Row("released");
        {
            var handles = Enumerable.Range(0, n).Select(_ => System.Runtime.InteropServices.GCHandle.Alloc(new object())).ToList();
            Row($"+{n} strong GC handles");
            foreach (var h in handles) h.Free();
        }
        {
            var keys = Enumerable.Range(0, n).Select(_ => new object()).ToList();
            var table = new System.Runtime.CompilerServices.ConditionalWeakTable<object, object>();
            foreach (var k in keys) table.Add(k, new object());
            Row($"+{n} dependent handles (a ConditionalWeakTable)");
            GC.KeepAlive(keys);
            GC.KeepAlive(table);
        }
        Row("released");
        {
            var uris = Enumerable.Range(0, n).Select(_ => new global::Windows.Globalization.Calendar()).ToList();
            Row($"+{n} WinRT objects (Windows.Globalization.Calendar, CsWinRT references)");
            GC.KeepAlive(uris);
        }
        Row("released");
        var x = n / 4;
        {
            var borders = Enumerable.Range(0, x).Select(_ => new Microsoft.UI.Xaml.Controls.Border()).ToList();
            Row($"+{x} XAML elements out of the tree (Border)");
            var panel = new Microsoft.UI.Xaml.Controls.StackPanel();
            var host = (Microsoft.UI.Xaml.Controls.Panel?)FindPanel(((Microsoft.UI.Xaml.Window)c.Window.Handler!.PlatformView!).Content);
            foreach (var b in borders) panel.Children.Add(b);
            host?.Children.Add(panel);
            await c.Settle(500);
            Row($"+{x} XAML elements in the tree (host {(host is null ? "none" : host.GetType().Name)})");
            host?.Children.Remove(panel);
            panel.Children.Clear();
            GC.KeepAlive(borders);
        }
        await c.Settle(500);
        Row("released");
#else
        await Task.CompletedTask;
        throw new SkipException("Windows only");
#endif
    }

#if WINDOWS
    private static Microsoft.UI.Xaml.Controls.Panel? FindPanel(Microsoft.UI.Xaml.DependencyObject? root)
    {
        if (root is null) return null;
        if (root is Microsoft.UI.Xaml.Controls.Panel p) return p;
        for (var i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindPanel(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i)) is { } found) return found;
        return null;
    }
#endif
}

/// <summary>DIAG (round 4): the plain Shells the characterizations made, weakly: how many are still alive.</summary>
internal static class DiagShells
{
    private static readonly List<WeakReference> s_shells = [];

    public static void Track(object shell)
    {
        lock (s_shells) s_shells.Add(new WeakReference(shell));
    }

    public static string Alive()
    {
        lock (s_shells) return $"shells alive {s_shells.Count(w => w.IsAlive)} of {s_shells.Count}";
    }
}
