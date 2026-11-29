using Microsoft.UI.Reactor.Hosting;

namespace ShipApp;

/// <summary>
/// The shipping gate's checks (spec 071 §2.14 premise 10): each prints one marker line that run.sh reads from the
/// app's console, then a final summary line.
/// </summary>
public static class Ship
{
    private static int s_checks, s_failures;

    public static void Check(bool ok, string name, string detail = "")
    {
        s_checks++;
        if (!ok) s_failures++;
        Console.WriteLine($"SHIP-CHECK {(ok ? "ok" : "FAIL")} {name}{(detail.Length > 0 ? " | " + detail : "")}");
    }

    public static void Skip(string name, string reason) => Console.WriteLine($"SHIP-CHECK skip {name} | {reason}");

    public static void Error(Exception error)
    {
        s_failures++;
        Console.WriteLine($"SHIP-ERROR {error.ToString().Replace('\n', ' ')}");
    }

    public static void Done()
    {
#if SHIP_IL_CONTROL
        // The IL-warning detector's positive control (REACTOR_SHIP_IL_CONTROL=1): a reachable, unannotated reflection
        // call the trimmer and NativeAOT warn about (IL2057), so run.sh's count can be seen to be non-zero.
        if (s_checks < 0) Console.WriteLine(Type.GetType(Console.ReadLine()!)?.GetMethods().Length);
#endif
        Console.WriteLine($"SHIP-DONE checks={s_checks} failures={s_failures}");
    }

    /// <summary>Lets posted renders, layout and MAUI's propagation run.</summary>
    public static async Task Settle()
    {
        for (var i = 0; i < 6; i++) await Task.Delay(50);
    }

    /// <summary>Every node the managed visual tree enumerates, with the node that enumerated it.</summary>
    public static List<(IVisualTreeElement Node, IVisualTreeElement? Enumerator)> Walk(IVisualTreeElement root)
    {
        var nodes = new List<(IVisualTreeElement, IVisualTreeElement?)> { (root, null) };
        for (var i = 0; i < nodes.Count; i++)
            foreach (var child in nodes[i].Item1.GetVisualChildren())
                nodes.Add((child, nodes[i].Item1));
        return nodes;
    }

    public static IView? Find(IEnumerable<IVisualTreeElement> nodes, string automationId) =>
        nodes.Select(Microsoft.UI.Reactor.Maui.ReactorVisualTree.Resolve).OfType<IView>().FirstOrDefault(v => v.AutomationId == automationId);

    /// <summary>Renders on the page's dispatcher.</summary>
    public sealed class DispatcherScheduler(IDispatcher dispatcher) : IRenderScheduler
    {
        public bool CheckAccess() => !dispatcher.IsDispatchRequired;
        public void Post(Action work) => dispatcher.Dispatch(work);
    }
}
