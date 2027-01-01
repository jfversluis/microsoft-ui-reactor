using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using static Microsoft.UI.Reactor.Factories;

namespace Microsoft.UI.Reactor.AppTests.Host.SelfTest.Fixtures;

// Temporary attribution probe (sync 2): how deep a component chain can re-render from its leaf, on the UI thread.
internal sealed class DeepChainProbe(Harness h) : SelfTestFixtureBase(h)
{
    private sealed class Nest : Component<int>
    {
        internal static global::System.Action<int>? SetLeaf;
        public override Element Render()
        {
            if (Props > 0) return Component<Nest, int>(Props - 1);
            var (v, set) = UseState(0);
            SetLeaf = set;
            return TextBlock($"leaf {v}");
        }
    }

    public override async global::System.Threading.Tasks.Task RunAsync()
    {
        foreach (var depth in new[] { 100, 125, 150, 160, 170, 180, 190, 200, 210, 225, 250, 300, 400 })
        {
            var target = new Microsoft.UI.Xaml.Controls.Border();
            H.SetContent(target);
            using (var host = new ReactorHost(H.Window) { ContentTarget = target })
            {
                host.Mount(_ => Component<Nest, int>(depth));
                await host.WaitForIdleAsync();
                global::System.Console.WriteLine($"# probe depth {depth} mounted");
                global::System.Console.Out.Flush();
                Nest.SetLeaf!(1);
                await host.WaitForIdleAsync();
                global::System.Console.WriteLine($"# probe depth {depth} updated");
                global::System.Console.Out.Flush();
                H.Check($"Probe_DeepChain_{depth}", true);
            }
            H.SetContent(null);
        }
    }
}
