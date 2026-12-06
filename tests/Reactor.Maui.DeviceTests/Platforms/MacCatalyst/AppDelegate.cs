using Foundation;

namespace Reactor.Maui.DeviceTests;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	// Spec 906 I6: what MAUI's BuildMenu put in UIKit's menu builder (MAUI clears its own reference when it returns).
	public override void BuildMenu(UIKit.IUIMenuBuilder builder)
	{
		var clock = System.Diagnostics.Stopwatch.StartNew();
		base.BuildMenu(builder);
		DesktopPlatform.LastBuildMenuMs = clock.Elapsed.TotalMilliseconds;
		DesktopPlatform.AfterBuildMenu(this, builder);
	}

	// Spec 906 I9: the target of the characterization's prototype key commands (the app delegate ends the responder chain).
	// Spec 906 I18: the prototype menu commands' own selector, at the end of the responder chain (a stand-in for a host
	// Reactor would own); the command arrives with its token.
	[Export("reactorProbeMenu:")]
	public void ReactorProbeMenu(UIKit.UICommand command) => DesktopPlatform.ProbeCommandFired?.Invoke("app delegate", command);

	[Export("reactorDeviceTestKey:")]
	public void ReactorDeviceTestKey(UIKit.UIKeyCommand command) => DesktopPlatform.KeyCommandFired?.Invoke(command.Input ?? "");
}
