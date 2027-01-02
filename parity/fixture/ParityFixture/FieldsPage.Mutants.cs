namespace ParityFixture;

// The fixture's negative controls live in their own file, which patch-check excludes: their replacement views carry
// manifest ids (fx_button, fx_switch) that are mutants' doing, not the fixture's declarations.
public partial class FieldsPage
{
    /// <summary>The fixture's field-level negative controls (spec 909 §5.3), one change each.</summary>
    void ApplyMutant()
    {
        switch (Mutant.Current)
        {
            case "nc-checked-switch": Sw.IsToggled = true; break;
            // V-15's theme mutant (rev 3.5): only in dark, so it is caught only if SetTheme's relaunch kept the launch
            // configuration (variant and mutant) and the app really launched dark
            case "nc-theme-dark" when Application.Current?.RequestedTheme == AppTheme.Dark: Status.TextColor = Colors.Red; break;
            case "nc-checked-checkbox": Ck.IsChecked = true; break;
            case "nc-selected-radio": Rb.IsChecked = true; break;
            case "nc-range-slider": Sl.Value = 0.4; break;
            case "nc-range-stepper-interior": St.Value = 2; break; // interior: visible nowhere (loss:stepper-interior-value)
            case "nc-range-stepper": St.Value = 0; break; // the minimum: no platform shows or exposes a stepper's value, only its disabled "−" (5-1)
            case "nc-a11y-label": SemanticProperties.SetDescription(Bt, "Changed action"); break;
            case "nc-a11y-hint": SemanticProperties.SetHint(En, "Changed hint"); break;
            case "nc-a11y-heading": SemanticProperties.SetHeadingLevel(Heading, SemanticHeadingLevel.None); break;
            case "nc-input-style": En.BackgroundColor = Color.FromRgb(0xDF, 0xFF, 0xFF); break; // a faint tint, under most tolerances per pixel
            case "nc-role": Replace(Bt, new Label { Text = "Action", AutomationId = "fx_button" }); break;
            case "nc-role-alias": Replace(Sw, new CheckBox { IsChecked = false, AutomationId = "fx_switch" }); break;
        }
    }

    /// <summary>H2's control (rev 3.1), NC-noop-action: navigation is unchanged, but the flow's action fails — the push
    /// button is renamed, so <c>WaitFor("fx_push")</c> fails before any capture; the control must stay Inconclusive, never
    /// Caught (a failed action is not a navigation difference).</summary>
    /// <remarks>An id, not a later rename: MAUI lets an AutomationId be set only once (run 53225882982: the rename threw
    /// at launch on Windows, 0xC000027B).</remarks>
    internal static string PushId => Mutant.Is("nc-noop-action") ? "fx_push_renamed" : "fx_push";

    static void Replace(View old, View replacement)
    {
        var layout = (Layout)old.Parent;
        var i = layout.Children.IndexOf(old);
        layout.Children.RemoveAt(i);
        layout.Children.Insert(i, replacement);
    }
}
