using Foundation;

namespace ShipApp;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	// The menu-bar check (spec 906 MB3, V4): the commands each BuildMenu left under the root menu, MAUI's and Reactor's.
	public static int BuildMenuCount { get; private set; }

	public static List<UIKit.UICommand> LastCommands { get; } = [];

	public override void BuildMenu(UIKit.IUIMenuBuilder builder)
	{
		base.BuildMenu(builder);
		BuildMenuCount++;
		LastCommands.Clear();
		if (builder.GetMenu("com.apple.menu.root") is { } root) Collect(root);

		static void Collect(UIKit.UIMenuElement element)
		{
			if (element is UIKit.UICommand command) LastCommands.Add(command);
			else if (element is UIKit.UIMenu menu) foreach (var child in menu.Children) Collect(child);
		}
	}
}
