using Microsoft.UI.Reactor.Parity;
using static Microsoft.UI.Reactor.Parity.Expectations;

// rev 3.7, 3.8: the theme sentinel — parity_surface, an ink-free label spanning the fields page, whose region is the page surface
[assembly: ThemeSentinels("parity_surface")]
[assembly: ParityFixtureFlows] // rev 3.9: its launch configuration is verified whatever the bundle

namespace ParityFixture.Flows;

public static class FixtureFlows
{
    [Flow("fields")]
    public static void Fields(FlowBuilder f) => f
        .Launch()
        .WaitFor("fx_flip")
        .Checkpoint("initial")
        .Tap("fx_flip")
        .Expect("fx_status", Text("Flipped"))
        .Checkpoint("flipped")
        .Tap("fx_flip")
        .Expect("fx_status", Text("Initial"))
        .Checkpoint("flipped-back");

    [Flow("identity")]
    public static void Identity(FlowBuilder f) => f
        .Launch()
        .WaitFor("fx_go_identity")
        .Tap("fx_go_identity")
        .WaitFor("fx_genuine")
        .Checkpoint("identity");

    // V-10: a pushed stack, a two-level back (the page's own button, then the platform's back) and a modal.
    [Flow("nav")]
    public static void Nav(FlowBuilder f) => f
        .Launch()
        .WaitFor("fx_go_nav")
        .Tap("fx_go_nav")
        .WaitFor("fx_push")
        .Checkpoint("root")
        .Tap("fx_push")
        .WaitFor("fx_push2")
        .Checkpoint("level1")
        .Tap("fx_push2")
        .WaitFor("fx_nav_back")
        .Expect("fx_nav2_label", Text("Deep"))
        .Checkpoint("level2")
        .Tap("fx_nav_back")
        .Checkpoint("back-to-level1") // no WaitFor: NC-nav-pop lands elsewhere, and the navigation oracle must say so
        .Back()
        .Checkpoint("back-to-root")
        .Tap("fx_modal")
        .WaitFor("fx_modal_close")
        .Checkpoint("modal")
        .Tap("fx_modal_close")
        .WaitFor("fx_push")
        .Checkpoint("modal-closed");

    // Viewport slots (PI4.2): the unkeyed list's rows by position (NC-item-reorder).
    [Flow("extras")]
    public static void Extras(FlowBuilder f) => f
        .Launch()
        .WaitFor("fx_go_extras")
        .Tap("fx_go_extras")
        .WaitFor("fx_slots")
        .Checkpoint("slots");

    // V-15 (rev 3.5): light → dark → light, each switch a relaunch in that theme (launch-in-theme parity); on Windows and
    // Mac Catalyst only on a CI runner, where the harness may set the user's appearance.
    [Flow("theme")]
    public static void Theme(FlowBuilder f) => f
        .Launch()
        .WaitFor("fx_flip")
        .SetTheme(Microsoft.UI.Reactor.Parity.Theme.Dark)
        .WaitFor("fx_flip")
        .Checkpoint("dark")
        .SetTheme(Microsoft.UI.Reactor.Parity.Theme.Light)
        .WaitFor("fx_flip")
        .Checkpoint("light-again");

    // PI5 (rev 3.5): the keyed list's viewport — NC-item-missing's checkpoint on every platform.
    [Flow("list")]
    public static void List(FlowBuilder f) => f
        .Launch()
        .WaitFor("fx_flip_tab")
        .Tap("fx_flip_tab")
        .WaitFor("fx_list")
        .Checkpoint("list"); // no WaitFor(fx_item_00): NC-item-missing leaves it out, and the text oracle must say so

    // V-11 (PR2's contamination test, in every session): the app's preference and file must read clean at launch —
    // PR1's reset ran before it — then the flow writes both; the next session (or the port's) starts clean again or
    // its first Expect fails as a flow defect.
    [Flow("reset")]
    public static void Reset(FlowBuilder f) => f
        .Launch()
        .WaitFor("fx_go_extras")
        .Tap("fx_go_extras")
        .WaitFor("fx_stored")
        .Expect("fx_stored", Text("none/nofile"))
        .Tap("fx_store")
        .Checkpoint("stored")
        .Expect("fx_stored", Text("written/file"));

    // PC-st: the looping animation must read unsettled (diagnostic: never calibrated, run only by name).
    [Flow("settle-control", Diagnostic = true)]
    public static void SettleControl(FlowBuilder f) => f
        .Launch()
        .WaitFor("fx_go_extras")
        .Tap("fx_go_extras")
        .WaitFor("fx_animate")
        .Tap("fx_animate")
        .Checkpoint("animating");
}
