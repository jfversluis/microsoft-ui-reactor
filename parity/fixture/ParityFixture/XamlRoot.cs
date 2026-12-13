namespace ParityFixture;

/// <summary>The plain-MAUI variant (the original's side for observability, spec 909 Y2).</summary>
public static class XamlRoot
{
    public static Page Create()
    {
        var tabs = new TabbedPage { AutomationId = "fx_tabs" };
        tabs.Children.Add(new FieldsPage());
        tabs.Children.Add(ListPage(tabs));
        tabs.Children.Add(IdentityPage());
        return tabs;
    }

    static ContentPage ListPage(TabbedPage tabs)
    {
        var list = new CollectionView
        {
            AutomationId = "fx_list",
            ItemsSource = FixtureData.Items,
            ItemTemplate = new DataTemplate(() =>
            {
                var label = new Label { Padding = new Thickness(12, 10) };
                label.SetBinding(Label.TextProperty, nameof(FixtureData.Item.Title));
                // A bound key (spec 909 PI4.1), the patch shape the originals get. The binding writes the bindable property
                // directly, not through AutomationId's set-once CLR setter, so a recycled cell is rebound; V-3 checks that
                // the platform's id follows it.
                label.SetBinding(Microsoft.Maui.Controls.Element.AutomationIdProperty, new Binding(nameof(FixtureData.Item.Key), stringFormat: "fx_{0}"));
                return label;
            }),
        };
        var back = new Button { AutomationId = "fx_back_tab", Text = "First tab" };
        back.Clicked += (_, _) => tabs.CurrentPage = tabs.Children[0];
        var grid = new Grid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };
        grid.Add(back, 0, 0);
        grid.Add(list, 0, 1);
        return new ContentPage { Title = "List", AutomationId = "fx_page_list", Content = grid };
    }

    static ContentPage IdentityPage() => new()
    {
        Title = "Identity",
        AutomationId = "fx_page_identity",
        Content = new VerticalStackLayout
        {
            Padding = 12,
            Spacing = 8,
            Children =
            {
                new Label { Text = "Genuine", AutomationId = "fx_genuine" },
                // V-4: a label whose text equals the genuine element's id (a collision), and one whose text is an id
                // nothing declares (the sole fallback). Neither has an AutomationId.
                new Label { Text = "fx_genuine" },
                new Label { Text = "fx_sole" },
            },
        },
    };
}
