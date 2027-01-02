using static Microsoft.UI.Reactor.Maui.Factories;

namespace ParityFixture;

/// <summary>The Reactor variants (direct or Controls registry, chosen by the window): the same pages, ids and behaviour
/// as the plain-MAUI variant.</summary>
public sealed class FixtureRoot : Component
{
    public override Element Render()
    {
        var (tab, setTab) = UseState(0);
        var (f, setF) = UseState(false);
        var (entry, setEntry) = UseState("abc");
        var (empty, setEmpty) = UseState("");
        var (on, setOn) = UseState(false);
        var (check, setCheck) = UseState(false);
        var (radioB, setRadioB) = UseState(false);
        var (slider, setSlider) = UseState(0.3);
        var (stepper, setStepper) = UseState(1.0);
        var (depth, setDepth) = UseState(0);
        var (modal, setModal) = UseState(false);
        var (animating, setAnimating) = UseState(false);
        var (stored, setStored) = UseState(FixtureData.Stored());

        void Flip()
        {
            var n = !f;
            setF(n); setOn(n); setCheck(n); setRadioB(n);
            setSlider(FixtureData.Slider(n)); setStepper(FixtureData.Stepper(n)); setEntry(FixtureData.EntryText(n));
        }

        var fields = Page("Fields", ScrollView(VStack(6,
            Label("Fields").Bold().HeadingLevel(FixtureData.Heading(f)).AutomationId("fx_heading"),
            Label("").Height(32).Semantics(description: "theme sentinel").AutomationId("parity_surface"),
            Label("").Height(2).Semantics(description: FixtureData.LaunchDescription()).AutomationId("parity_launch"),
            Label(FixtureData.Status(f)).AutomationId("fx_status"),
            HStack(6,
                Button("Nav", () => setTab(3)).AutomationId("fx_go_nav"),
                Button("Extras", () => setTab(4)).AutomationId("fx_go_extras")),
            Switch(on, setOn).AutomationId("fx_switch"),
            CheckBox(check, setCheck).AutomationId("fx_check"),
            RadioButton("A", !radioB, c => { if (c) setRadioB(false); }, "fx_group").AutomationId("fx_radio_a"),
            RadioButton("B", radioB, c => { if (c) setRadioB(true); }, "fx_group").AutomationId("fx_radio_b"),
            Slider(slider, setSlider).AutomationId("fx_slider"),
            Stepper(stepper, setStepper, 0, 10, 1).AutomationId("fx_stepper"),
            Entry(entry, setEntry, "Type here").Semantics(hint: FixtureData.EntryHint(f)).AutomationId("fx_entry"),
            Entry(empty, setEmpty, FixtureData.EmptyPlaceholder(f)).AutomationId("fx_entry_empty"),
            Button("Action", () => { }).Semantics(description: FixtureData.ButtonDescription(f)).AutomationId("fx_button"),
            Button(FixtureData.TargetText(f), () => { }).IsEnabled(!f).AutomationId("fx_target"),
            Button("Flip", Flip).AutomationId("fx_flip"),
            Button("Next tab", () => setTab(1)).AutomationId("fx_flip_tab"),
            Button("Identity", () => setTab(2)).AutomationId("fx_go_identity")).Padding(12))) with { AutomationId = "fx_page_fields" };

        // The same layout as the XAML variant (a star row), so the list virtualizes and recycles (V-3); item ids are bound
        // keys (spec 909 PI4.1), one per item: fx_item_00, fx_item_01, …
        var list = Page("List", Grid("Auto,*", "*",
            Button("First tab", () => setTab(0)).AutomationId("fx_back_tab").Grid(0, 0),
            CollectionView(FixtureData.Items, i => i.Key, i => Label(i.Title).Padding(12, 10).AutomationId(FixtureData.ItemId(i)))
                .AutomationId("fx_list").Grid(1, 0))) with { AutomationId = "fx_page_list" };

        var identity = Page("Identity", VStack(8,
            Label("Genuine").AutomationId("fx_genuine"),
            Label("fx_genuine"),
            Label("fx_sole")).Padding(12)) with { AutomationId = "fx_page_identity" };

        // V-10's stack: two levels and a modal, like the XAML variant's NavigationPage.
        var navPages = new List<Element?>
        {
            Page("Nav", VStack(8,
                Button("Push", () => setDepth(1)).AutomationId("fx_push"),
                Button("Modal", () => setModal(true)).AutomationId("fx_modal")).Padding(12)) with { AutomationId = "fx_page_nav" },
        };
        if (depth >= 1)
            navPages.Add(Page("Level 1", VStack(8, Button("Deeper", () => setDepth(2)).AutomationId("fx_push2")).Padding(12)) with { AutomationId = "fx_page_nav1" });
        if (depth >= 2)
            navPages.Add(Page("Level 2", VStack(8,
                Label("Deep").AutomationId("fx_nav2_label"),
                Button("Back", () => setDepth(1)).AutomationId("fx_nav_back")).Padding(12)) with { AutomationId = "fx_page_nav2" });
        Element?[] modals = modal
            ? [Page("Modal", VStack(8, Label("A modal page"), Button("Close", () => setModal(false)).AutomationId("fx_modal_close")).Padding(12)) with { AutomationId = "fx_page_modal" }]
            : [];
        var nav = NavigationStack(navPages, popped => setDepth(popped - 1)) with { Title = "Nav", Modals = modals, OnModalDismissed = n => setModal(n > 0) };

        var extras = Page("Extras", VStack(8,
            Button("Animate", () => setAnimating(true)).AutomationId("fx_animate"),
            ActivityIndicator(animating).AutomationId("fx_anim"),
            Button("Store", () => setStored(FixtureData.Store())).AutomationId("fx_store"),
            Label(stored).AutomationId("fx_stored"),
            CollectionView(FixtureData.Slots(reversed: false), s => s, s => Label(s).Padding(12, 10).AutomationId("fx_slot"))
                .Height(320).AutomationId("fx_slots")).Padding(12)) with { AutomationId = "fx_page_extras" };

        return Tabs(tab, setTab, fields, list, identity, nav, extras);
    }
}
