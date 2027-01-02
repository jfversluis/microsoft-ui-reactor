using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Spec 909 V-15: a direct entry maps its text and placeholder colors again when the app's theme changes, as MAUI's
/// <c>InputView</c> does (so Android re-resolves an unset one from the current theme), and only while a handler is attached.
/// </summary>
[Collection(nameof(GlobalLookState))]
public sealed class DirectEntryThemeTests : IDisposable
{
    private readonly Func<Application?> _previous = DirectEntry.CurrentApplication;
    private readonly Application _app;

    public DirectEntryThemeTests()
    {
        // An Application's constructor makes it Application.Current, which other suites' navigators read (DialogTests'
        // one Application): the suite's current application is put back at once; the entry reads this one through its seam.
        var current = Application.Current;
        _app = new Application();
        Application.Current = current;
        DirectEntry.CurrentApplication = () => _app;
    }

    public void Dispose() => DirectEntry.CurrentApplication = _previous;

    private sealed class RecordingHandler : IViewHandler
    {
        public List<string> Updates { get; } = [];
        public object? PlatformView => null;
        public IView? VirtualView { get; private set; }
        IElement? IElementHandler.VirtualView => VirtualView;
        public IMauiContext? MauiContext => null;
        public bool HasContainer { get; set; }
        public object? ContainerView => null;
        public void SetMauiContext(IMauiContext mauiContext) { }
        public void SetVirtualView(IElement view) => VirtualView = (IView)view;
        public void UpdateValue(string property) => Updates.Add(property);
        public void Invoke(string command, object? args = null) { }
        public void DisconnectHandler() { }
        public Size GetDesiredSize(double widthConstraint, double heightConstraint) => Size.Zero;
        public void PlatformArrange(Rect frame) { }
    }

    private void SwitchTheme() => _app.UserAppTheme = _app.UserAppTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;

    // MAUI's InputView raises TextColor and PlaceholderColor on a theme change; the direct entry maps the same two.
    // Mutant: no subscription (nothing mapped). Positive control: the application raises RequestedThemeChanged here.
    [Fact]
    public void ATheme_Change_MapsTheTextAndPlaceholderColorsAgain_WhileAHandlerIsAttached()
    {
        var raised = 0;
        _app.RequestedThemeChanged += (_, _) => raised++;
        var entry = new DirectEntry();
        var handler = new RecordingHandler();
        entry.Handler = handler;
        handler.SetVirtualView(entry);

        SwitchTheme();
        Assert.Equal(1, raised);
        Assert.Equal([nameof(IPlaceholder.PlaceholderColor), nameof(ITextStyle.TextColor)], handler.Updates);

        // Detached: no mapping (and no reference from the application keeping the entry). Mutant: never unsubscribed.
        handler.Updates.Clear();
        entry.Handler = null;
        SwitchTheme();
        Assert.Equal(2, raised);
        Assert.Empty(handler.Updates);

        // Attached again (twice): it follows again, once per change. Mutant: subscribed without unsubscribing first.
        var again = new RecordingHandler();
        entry.Handler = again;
        entry.Handler = again;
        SwitchTheme();
        Assert.Equal([nameof(IPlaceholder.PlaceholderColor), nameof(ITextStyle.TextColor)], again.Updates);
    }
}
