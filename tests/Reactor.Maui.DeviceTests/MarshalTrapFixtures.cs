namespace Reactor.Maui.DeviceTests;

// The test host's marshal handler (MauiProgram), its positive control: a managed exception thrown from a layout
// callback during Core Animation's commit. With the handler, run.sh reports a crash with this exception within seconds;
// with AppKit's trap kept (REACTOR_MARSHALED_EXCEPTION_TRAP=1), the app spins and run.sh reports a hang. On demand: it
// never ends on its own.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> MarshalTrapFixtures() =>
    [
        new("Characterize_MarshaledException_InCommit", ThrowInCommit, 30, OnDemand: true),
    ];

    private static async Task ThrowInCommit(FixtureContext c)
    {
#if MACCATALYST
        var window = (UIKit.UIWindow)c.Window.Handler!.PlatformView!;
        var thrower = new ThrowingView { Frame = new CoreGraphics.CGRect(0, 0, 10, 10) };
        window.AddSubview(thrower);
        thrower.SetNeedsLayout();
        await Task.Delay(20_000);
        throw new CheckFailedException("the commit's layout pass never ran the throwing view");
#else
        await Task.CompletedTask;
        throw new SkipException("AppKit's commit-observer trap is Mac Catalyst's");
#endif
    }

#if MACCATALYST
    private sealed class ThrowingView : UIKit.UIView
    {
        public override void LayoutSubviews()
        {
            base.LayoutSubviews();
            throw new InvalidOperationException("thrown on purpose from LayoutSubviews during a commit (the marshal handler's positive control)");
        }
    }
#endif
}
