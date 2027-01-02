namespace ParityFixture;

public partial class FieldsPage : ContentPage
{
    bool _flipped;

    public FieldsPage()
    {
        InitializeComponent();
        SemanticProperties.SetDescription(Launch, FixtureData.LaunchDescription());
        ApplyMutant();
    }

    void OnFlip(object? sender, EventArgs e)
    {
        var f = _flipped = !_flipped;
        Status.Text = FixtureData.Status(f);
        Sw.IsToggled = f;
        Ck.IsChecked = f;
        (f ? Rb : Ra).IsChecked = true;
        Sl.Value = FixtureData.Slider(f);
        St.Value = FixtureData.Stepper(f);
        En.Text = FixtureData.EntryText(f);
        Ee.Placeholder = FixtureData.EmptyPlaceholder(f);
        SemanticProperties.SetHint(En, FixtureData.EntryHint(f));
        SemanticProperties.SetDescription(Bt, FixtureData.ButtonDescription(f));
        SemanticProperties.SetHeadingLevel(Heading, FixtureData.Heading(f));
        Tg.IsEnabled = !f;
        Tg.Text = FixtureData.TargetText(f);
    }

    void OnNextTab(object? sender, EventArgs e)
    {
        if (Parent is TabbedPage tabs) tabs.CurrentPage = tabs.Children[1];
    }

    void OnNav(object? sender, EventArgs e)
    {
        if (Parent is TabbedPage tabs) tabs.CurrentPage = tabs.Children[3];
    }

    void OnExtras(object? sender, EventArgs e)
    {
        if (Parent is TabbedPage tabs) tabs.CurrentPage = tabs.Children[4];
    }

    void OnIdentity(object? sender, EventArgs e)
    {
        if (Parent is TabbedPage tabs) tabs.CurrentPage = tabs.Children[2];
    }
}
