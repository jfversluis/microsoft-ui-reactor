using Microsoft.UI.Xaml;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Reactor.Maui.DeviceTests.WinUI;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : MauiWinUIApplication
{
	/// <summary>
	/// Initializes the singleton application object.  This is the first line of authored code
	/// executed, and as such is the logical equivalent of main() or WinMain().
	/// </summary>
	public App()
	{
		// Spec 908: REACTOR_APP_LOCALE (run.ps1 -AppLocale) launches the app in that language, as run.sh does on iOS
		// and Android: .NET's cultures and the WinUI app's language, before anything reads them.
		if (System.Environment.GetEnvironmentVariable("REACTOR_APP_LOCALE") is { Length: > 0 } locale)
		{
			var culture = new System.Globalization.CultureInfo(locale);
			System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
			System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;
			System.Globalization.CultureInfo.CurrentCulture = culture;
			System.Globalization.CultureInfo.CurrentUICulture = culture;
			try
			{
				Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = locale;
			}
			catch (System.Exception ex)
			{
				System.Console.WriteLine($"# the WinUI language override failed: {ex.GetType().Name}: {ex.Message}");
			}
		}
		this.InitializeComponent();
	}

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

