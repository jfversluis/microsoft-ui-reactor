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
        tabs.Children.Add(NavTab());
        tabs.Children.Add(ExtrasPage());
        return tabs;
    }

    /// <summary>V-10's navigation: a stack with two levels and a modal (spec 909 §5.1). Its mutants: NC-nav-back (level 1
    /// without a back button), NC-nav-pop (level 2's back goes to the root), NC-nav-modal (level 1 pushed modally).</summary>
    static NavigationPage NavTab()
    {
        var root = new ContentPage { Title = "Nav", AutomationId = "fx_page_nav" };
        var nav = new NavigationPage(root) { Title = "Nav" };
        var push = new Button { Text = "Push", AutomationId = "fx_push" };
        var modal = new Button { Text = "Modal", AutomationId = "fx_modal" };
        FieldsPage.InjectActionFailure(push);
        push.Clicked += async (_, _) =>
        {
            if (Mutant.Is("nc-nav-modal")) await root.Navigation.PushModalAsync(Level1(root));
            else await root.Navigation.PushAsync(Level1(root));
        };
        modal.Clicked += async (_, _) => await root.Navigation.PushModalAsync(ModalPage());
        root.Content = new VerticalStackLayout { Padding = 12, Spacing = 8, Children = { push, modal } };
        return nav;
    }

    static ContentPage Level1(ContentPage root)
    {
        var page = new ContentPage { Title = "Level 1", AutomationId = "fx_page_nav1" };
        if (Mutant.Is("nc-nav-back")) NavigationPage.SetHasBackButton(page, false);
        var deeper = new Button { Text = "Deeper", AutomationId = "fx_push2" };
        deeper.Clicked += async (_, _) => await page.Navigation.PushAsync(Level2());
        page.Content = new VerticalStackLayout { Padding = 12, Spacing = 8, Children = { deeper } };
        return page;
    }

    static ContentPage Level2()
    {
        var page = new ContentPage { Title = "Level 2", AutomationId = "fx_page_nav2" };
        var back = new Button { Text = "Back", AutomationId = "fx_nav_back" };
        back.Clicked += async (_, _) =>
        {
            if (Mutant.Is("nc-nav-pop")) await page.Navigation.PopToRootAsync();
            else await page.Navigation.PopAsync();
        };
        page.Content = new VerticalStackLayout { Padding = 12, Spacing = 8, Children = { new Label { Text = "Deep", AutomationId = "fx_nav2_label" }, back } };
        return page;
    }

    static ContentPage ModalPage()
    {
        var page = new ContentPage { Title = "Modal", AutomationId = "fx_page_modal" };
        var close = new Button { Text = "Close", AutomationId = "fx_modal_close" };
        close.Clicked += async (_, _) => await page.Navigation.PopModalAsync();
        page.Content = new VerticalStackLayout { Padding = 12, Spacing = 8, Children = { new Label { Text = "A modal page" }, close } };
        return page;
    }

    /// <summary>PC-st's looping animation (an activity indicator, started by fx_animate so normal checkpoints settle) and an
    /// unkeyed list (viewport slots, PI4.2; NC-item-reorder).</summary>
    static ContentPage ExtrasPage()
    {
        var slots = new CollectionView
        {
            AutomationId = "fx_slots",
            HeightRequest = 320,
            ItemsSource = FixtureData.Slots(reversed: Mutant.Is("nc-item-reorder")),
            ItemTemplate = new DataTemplate(() =>
            {
                var label = new Label { Padding = new Thickness(12, 10), AutomationId = "fx_slot" };
                label.SetBinding(Label.TextProperty, ".");
                return label;
            }),
        };
        var anim = new ActivityIndicator { IsRunning = false, AutomationId = "fx_anim" };
        var animate = new Button { Text = "Animate", AutomationId = "fx_animate" };
        animate.Clicked += (_, _) => anim.IsRunning = true;
        var stored = new Label { Text = FixtureData.Stored(), AutomationId = "fx_stored" };
        var store = new Button { Text = "Store", AutomationId = "fx_store" };
        store.Clicked += (_, _) => stored.Text = FixtureData.Store();
        return new ContentPage
        {
            Title = "Extras",
            AutomationId = "fx_page_extras",
            Content = new VerticalStackLayout { Padding = 12, Spacing = 8, Children = { animate, anim, store, stored, slots } },
        };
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
