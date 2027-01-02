namespace Reactor.Maui.DeviceTests;

// The test host's marshal handler (MauiProgram), its positive control: a managed exception thrown from a layout
// callback during Core Animation's commit. With the handler, run.sh reports a crash with this exception within seconds.
// Not a discriminating control: with AppKit's trap kept (REACTOR_MARSHALED_EXCEPTION_TRAP=1) the app crashed too on
// macOS 27, locally and on CI, even under a display link (flake ledger, round 3), so a synthetic throw doesn't reach the
// commit observer's trap the CI hangs were in. It shows the handler reports such an exception; the nested-list fixture's
// real cases show it turns a hang into a crash. On demand: it never ends on its own.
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
        // A display link and an animation running, as during a list's animated scroll (the CI hang's fixture): Core
        // Animation's commits then come from AppKit's display-link flush, the observer whose exception handler traps.
        var link = CoreAnimation.CADisplayLink.Create(() => { });
        link.AddToRunLoop(Foundation.NSRunLoop.Main, Foundation.NSRunLoopMode.Common);
        var moving = new UIKit.UIView { Frame = new CoreGraphics.CGRect(0, 0, 20, 20), BackgroundColor = UIKit.UIColor.Red };
        window.AddSubview(moving);
        UIKit.UIView.Animate(10, () => moving.Frame = new CoreGraphics.CGRect(200, 200, 20, 20));
        await Task.Delay(300);
        var thrower = new ThrowingView { Frame = new CoreGraphics.CGRect(0, 0, 10, 10) };
        window.AddSubview(thrower);
        thrower.SetNeedsLayout();
        await Task.Delay(20_000);
        link.Invalidate();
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
