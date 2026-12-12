using System.Collections.ObjectModel;
using Microsoft.UI.Reactor.Maui;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;
#if WINDOWS
using W = Microsoft.UI.Xaml;
using WC = Microsoft.UI.Xaml.Controls;
#endif

namespace Reactor.Maui.DeviceTests;

// Spec 908 revision 8 (the confirmation of revision 7): W70, MAUI's own writes told apart by structure, through a carousel
// handler of the port's shape (a subclass of MAUI's that brackets MAUI's three entry points with nothing able to run in
// between, and neutralizes MAUI's Scrolled answer during Reactor's own projection); W71, hiding the item subtree from UI
// Automation with the renderer's own SubtreeHide (4g-1's WX1 machinery), against containers alone. On demand.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowsCharacterization7Fixtures() =>
    [
        new("Characterize_Win_W70_OwnedWrites", WinOwnedWrites, 360, OnDemand: true),
        new("Characterize_Win_W71_SubtreeIsolation", WinSubtreeIsolation, 240, OnDemand: true),
        new("Characterize_Win_W72_MausScrollToLanding", WinMausScrollToLanding, 240, OnDemand: true),
    ];

#if !WINDOWS
    private static Task WinMausScrollToLanding(FixtureContext c) => WinOnly();
    private static Task WinOwnedWrites(FixtureContext c) => WinOnly();
    private static Task WinSubtreeIsolation(FixtureContext c) => WinOnly();
#else
    // ── W72: where MAUI's own ScrollTo lands (plain MAUI, no Reactor) ────────────

    private static async Task WinMausScrollToLanding(FixtureContext c)
    {
        async Task<string> Land(string what, Action<MauiCarouselView> act, Action<MauiCarouselView>? before = null)
        {
            c.Unmount();
            var view = new MauiCarouselView { ItemsSource = WPages, ItemTemplate = new DataTemplate(() => { var l = new CLabel(); l.SetBinding(CLabel.TextProperty, "."); return l; }) };
            WinShape(view, false, 0, 0);
            before?.Invoke(view);
            c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W72" }, view } });
            await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true } && WinUITree.Walk((W.DependencyObject)view.Handler.PlatformView).OfType<WC.ScrollViewer>().Any(), "the carousel to load", 10000);
            await c.Settle(800);
            var sv = WinUITree.Walk((W.DependencyObject)view.Handler!.PlatformView!).OfType<WC.ScrollViewer>().First();
            var finals = new List<string>();
            EventHandler<WC.ScrollViewerViewChangedEventArgs> changed = (_, e) => { if (!e.IsIntermediate) finals.Add($"{sv.HorizontalOffset:0.#}"); };
            sv.ViewChanged += changed;
            act(view);
            await c.Settle(1800);
            sv.ViewChanged -= changed;
            var result = $"{what}: rests at {sv.HorizontalOffset:0.#} (item {sv.HorizontalOffset / sv.ViewportWidth:0.##}), MAUI Position {view.Position}, final changes [{string.Join(",", finals)}]";
            WNote("W72", result);
            return result;
        }
        for (var i = 1; i <= 3; i++) await Land($"72.1 r{i} ScrollTo(4, animated) at rest on 0", v => v.ScrollTo(4, position: ScrollToPosition.Center, animate: true));
        for (var i = 1; i <= 3; i++) await Land($"72.2 r{i} Position = 4 at rest on 0", v => v.Position = 4);
        for (var i = 1; i <= 3; i++)
        {
            var once = false;
            await Land($"72.3 r{i} Position = 2, its CurrentItemChanged writing CurrentItem = p4 (nested)", v => v.Position = 2, v => v.CurrentItemChanged += (_, _) =>
            {
                if (once || !Equals(v.CurrentItem, "p2")) return;
                once = true;
                v.CurrentItem = "p4";
            });
        }
        for (var i = 1; i <= 3; i++)
        {
            var once = false;
            await Land($"72.4 r{i} Position = 2, its PositionChanged writing Position = 4 (nested)", v => v.Position = 2, v => v.PositionChanged += (_, e) =>
            {
                if (once || e.CurrentPosition != 2) return;
                once = true;
                v.Position = 4;
            });
        }
        c.Unmount();
    }

    // ── W70 ─────────────────────────────────────────────────────────────────────

    /// <summary>Who made a Position or CurrentItem change, by structure only (the prototype of revision 8's WCP2).</summary>
    internal sealed class WinOwners
    {
        public enum Owner { App, Maui, Reactor }

        private sealed class Frame(string prop, object? value, Owner owner)
        {
            public readonly string Prop = prop;
            public readonly object? Value = value;
            public readonly Owner Owner = owner;
            public bool Mapping;
            public bool MadeChange;
        }

        private readonly List<Frame> _ctx = [];
        private readonly HashSet<string> _bracketSeen = [];
        public int Bracket;
        public bool OwnWrite;
        public bool Projecting;
        public int Neutralized;
        public int Skipped;
        public int Passed;
        public readonly List<string> Log = [];

        public void OpenBracket(string what)
        {
            Bracket++;
            _bracketSeen.Clear();
            Log.Add($"[{what}");
        }

        public void CloseBracket(string what)
        {
            if (Bracket > 0) Bracket--;
            Log.Add($"{what}]");
        }

        public void Changed(string prop, object? value)
        {
            Owner owner;
            if (_ctx.Count > 0)
            {
                var top = _ctx[^1];
                // Inside a mapping of MAUI's or Reactor's change, that mapping's own first change (MAUI's UpdatePosition)
                // is theirs; a later one is an app's write queued behind it. Inside a change's events: the app's.
                if (top.Mapping && top.Owner != Owner.App && !top.MadeChange) owner = top.Owner;
                else owner = Owner.App;
                if (top.Mapping) top.MadeChange = true;
            }
            else if (OwnWrite) owner = Owner.Reactor;
            else if (Bracket > 0 && _bracketSeen.Add(prop)) owner = Owner.Maui;
            else owner = Owner.App;
            _ctx.Add(new Frame(prop, value, owner));
            Log.Add($"{prop}={value}:{owner}");
        }

        public bool Begin(string prop, object? current)
        {
            Frame? frame = null;
            for (var i = _ctx.Count - 1; i >= 0; i--)
            {
                if (!_ctx[i].Mapping && _ctx[i].Prop == prop)
                {
                    frame = _ctx[i];
                    _ctx.RemoveRange(i, _ctx.Count - i);
                    break;
                }
            }
            frame ??= new Frame(prop, current, Owner.App);
            frame.Mapping = true;
            _ctx.Add(frame);
            var skip = prop == nameof(MauiCarouselView.CurrentItem) && frame.Owner != Owner.App && Equals(current, frame.Value);
            if (skip) Skipped++;
            else Passed++;
            Log.Add($"map {prop}={current}:{(skip ? "skip" : "pass")}");
            return skip;
        }

        public void End()
        {
            for (var i = _ctx.Count - 1; i >= 0; i--)
                if (_ctx[i].Mapping) { _ctx.RemoveRange(i, _ctx.Count - i); return; }
        }

        public void Reset() => _ctx.Clear();
    }

    internal sealed class WinOwnedCarousel : MauiCarouselView
    {
        public readonly WinOwners Owners = new();

        public WinOwnedCarousel()
        {
            PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == PositionProperty.PropertyName) Owners.Changed(e.PropertyName, Position);
                else if (e.PropertyName == CurrentItemProperty.PropertyName) Owners.Changed(e.PropertyName, CurrentItem);
            };
        }

        /// <summary>Reactor's own write of MAUI's Position (the projection's target), its scroll skipped by ownership.</summary>
        public void OwnPosition(int value)
        {
            Owners.OwnWrite = true;
            try { Position = value; }
            finally { Owners.OwnWrite = false; }
        }
    }

    /// <summary>
    /// MAUI's Windows carousel handler, subclassed: its three entry points (Scrolled, the items source's collection changes,
    /// the native size change that runs its initial setup) are bracketed by subscriptions made in the same statements as
    /// MAUI's own, so nothing else can be subscribed in between; during Reactor's projection MAUI's Scrolled answer is
    /// neutralized at its source (the centre it reads is -1 for its handler only).
    /// </summary>
    internal sealed class WinOwnedCarouselHandler : Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler
    {
        private static readonly PropertyMapper<MauiCarouselView, Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler> s_mapper =
            new(Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler.Mapper)
            {
                [MauiCarouselView.PositionProperty.PropertyName] = (h, v) => Map(h, v, MauiCarouselView.PositionProperty.PropertyName, Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler.MapPosition),
                [MauiCarouselView.CurrentItemProperty.PropertyName] = (h, v) => Map(h, v, MauiCarouselView.CurrentItemProperty.PropertyName, Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler.MapCurrentItem),
            };

        private int _savedCentre;
        private System.Collections.Specialized.INotifyCollectionChanged? _source;

        public WinOwnedCarouselHandler() : base(s_mapper) { }

        private static void Map(Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler h, MauiCarouselView v, string prop,
            Action<Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler, MauiCarouselView> maui)
        {
            if (v is not WinOwnedCarousel o)
            {
                maui(h, v);
                return;
            }
            var skip = o.Owners.Begin(prop, prop == MauiCarouselView.PositionProperty.PropertyName ? o.Position : o.CurrentItem);
            try
            {
                if (!skip) maui(h, v);
            }
            finally
            {
                o.Owners.End();
            }
        }

        private WinOwners? Owners => (VirtualView as WinOwnedCarousel)?.Owners;

        private void ScrolledOpen(object? sender, ItemsViewScrolledEventArgs e)
        {
            if (Owners is not { } owners) return;
            owners.OpenBracket($"Scrolled {e.CenterItemIndex}");
            _savedCentre = e.CenterItemIndex;
            if (owners.Projecting)
            {
                e.CenterItemIndex = -1;
                owners.Neutralized++;
            }
        }

        private void ScrolledClose(object? sender, ItemsViewScrolledEventArgs e)
        {
            e.CenterItemIndex = _savedCentre;
            Owners?.CloseBracket("Scrolled");
        }

        private void SizeOpen(object sender, W.SizeChangedEventArgs e) => Owners?.OpenBracket("SizeChanged");

        private void SizeClose(object sender, W.SizeChangedEventArgs e) => Owners?.CloseBracket("SizeChanged");

        private void ItemsOpen(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Owners?.OpenBracket($"Items {e.Action}");

        private void ItemsClose(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Owners?.CloseBracket("Items");

        protected override void ConnectHandler(WC.ListViewBase platformView)
        {
            // MAUI's ConnectHandler subscribes Scrolled, then the native's SizeChanged, as its first statements.
            VirtualView.Scrolled += ScrolledOpen;
            platformView.SizeChanged += SizeOpen;
            base.ConnectHandler(platformView);
            VirtualView.Scrolled += ScrolledClose;
            platformView.SizeChanged += SizeClose;
        }

        protected override void DisconnectHandler(WC.ListViewBase platformView)
        {
            VirtualView.Scrolled -= ScrolledOpen;
            VirtualView.Scrolled -= ScrolledClose;
            platformView.SizeChanged -= SizeOpen;
            platformView.SizeChanged -= SizeClose;
            if (_source is not null) { _source.CollectionChanged -= ItemsOpen; _source.CollectionChanged -= ItemsClose; }
            base.DisconnectHandler(platformView);
        }

        protected override W.Data.CollectionViewSource CreateCollectionViewSource()
        {
            if (_source is not null) { _source.CollectionChanged -= ItemsOpen; _source.CollectionChanged -= ItemsClose; }
            _source = VirtualView.ItemsSource as System.Collections.Specialized.INotifyCollectionChanged;
            // MAUI's template collection subscribes to the items source inside base: the opener just before, the closer after.
            if (_source is not null) _source.CollectionChanged += ItemsOpen;
            var result = base.CreateCollectionViewSource();
            if (_source is not null) _source.CollectionChanged += ItemsClose;
            return result;
        }
    }

    private static async Task<(WinOwnedCarousel View, WinCarTrace Trace)> WinShowOwned(FixtureContext c, ObservableCollection<string> items, int position, Action<WinOwnedCarousel>? before = null)
    {
        c.Unmount();
        var view = new WinOwnedCarousel { ItemsSource = items };
        WinShape(view, false, 0, 0);
        view.Position = position;
        before?.Invoke(view);
        var trace = new WinCarTrace(view);
        c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W70" }, view } });
        await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true } && WinUITree.Walk((W.DependencyObject)view.Handler.PlatformView).OfType<WC.ScrollViewer>().Any(), "the carousel to load", 10000);
        Check(view.Handler is WinOwnedCarouselHandler, $"the subclass handler is the carousel's ({view.Handler?.GetType().Name}; positive control)");
        trace.Attach();
        await trace.Frames(900, untilRest: true);
        // Reactor's placement, as WCP6 (here a plain jump: the load is W59's).
        view.OwnPosition(position);
        trace.Scroller!.ChangeView(trace.OffsetOf(position), null, null, true);
        await trace.Frames(700, untilRest: true);
        view.Owners.Log.Clear();
        view.Owners.Skipped = view.Owners.Passed = view.Owners.Neutralized = 0;
        trace.Restart();
        return (view, trace);
    }

    /// <summary>Reactor's projection: its own write of MAUI's Position (the target), MAUI's Scrolled neutralized until it rests.</summary>
    private static void WinOwnProjection(WinOwnedCarousel view, WinCarTrace t, int target)
    {
        view.Owners.Projecting = true;
        view.OwnPosition(target);
        t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(target), null, null, false));
    }

    private static async Task WinOwnedWrites(FixtureContext c)
    {
        async Task Report(string row, string what, WinOwnedCarousel view, WinCarTrace t, string expected, int ms = 1800)
        {
            var frames = await t.Frames(ms);
            view.Owners.Projecting = false;
            var end = t.Shown();
            var ok = end is { } e && e.Text == expected && Math.Abs(e.Delta) < 1;
            WNote(row, $"{what}: {(ok ? "right" : "WRONG")} (expected {expected}, rests {end?.Text}@{end?.Delta:0.#}); skipped {view.Owners.Skipped}, passed {view.Owners.Passed}, neutralized {view.Owners.Neutralized}; MAUI Position {view.Position}; log [{string.Join(" ", view.Owners.Log.Take(60))}]; frames [{frames}]; events [{t.Drain()}]; {t.Signals()}; {t.State()}");
        }

        // 70.1 Refused: Reactor's projection 0 → 3; MAUI writes nothing (neutralized), MAUI's Position holds the target.
        {
            var (view, t) = await WinShowOwned(c, new(WPages), 0);
            var positions = new List<int>();
            view.PositionChanged += (_, e) => positions.Add(e.CurrentPosition);
            WinOwnProjection(view, t, 3);
            await Report("W70.1", $"Reactor's projection 0 → 3 (Position changes seen: the own write only?)", view, t, "p3");
            WNote("W70.1", $"PositionChanged values [{string.Join(",", positions)}]");
        }
        // 70.2 W67.2b's case: an app Scrolled handler installed from HandlerChanging writes Position = 1 during the projection to 2.
        {
            var fired = false;
            var (view, t) = await WinShowOwned(c, new(WPages), 0, v =>
            {
                v.HandlerChanging += (_, _) => v.Scrolled += (_, e) =>
                {
                    if (fired || !v.Owners.Projecting || v.Handler is null) return;
                    fired = true;
                    v.Owners.Log.Add($"(app Scrolled, bracket depth {v.Owners.Bracket}, centre it sees {e.CenterItemIndex})");
                    v.Position = 1;
                };
            });
            WinOwnProjection(view, t, 2);
            await Report("W70.2", "an app Scrolled handler from HandlerChanging writes Position = 1 during Reactor's projection to 2 (must land on 1)", view, t, "p1");
        }
        // 70.3 A write from app code at a later turn during the projection: the target (harmless) and the start (a command).
        foreach (var (sub, value, expected) in new[] { ("3a", 3, "p3"), ("3b", 0, "p0") })
        {
            var (view, t) = await WinShowOwned(c, new(WPages), 0);
            WinOwnProjection(view, t, 3);
            await Task.Delay(120);
            view.Owners.Log.Add($"(app writes {value} at {t.Ms}ms, MAUI Position {view.Position})");
            view.Position = value;
            await Report($"W70.{sub}", $"an app writes Position = {value} 120 ms into Reactor's projection to 3", view, t, expected);
        }
        // 70.4 A foreign scroll (not Reactor's: MAUI derives as plain MAUI), its answers skipped; an app's Scrolled handler from
        // HandlerChanging writing the centre MAUI derives (a command: kept).
        foreach (var (sub, appWrites) in new[] { ("4a", false), ("4b", true) })
        {
            var fired = false;
            var (view, t) = await WinShowOwned(c, new(WPages), 0, v =>
            {
                v.HandlerChanging += (_, _) => v.Scrolled += (_, e) =>
                {
                    if (!appWrites || fired || e.CenterItemIndex < 1 || v.Handler is null) return;
                    fired = true;
                    v.Owners.Log.Add($"(app Scrolled writes the centre {e.CenterItemIndex})");
                    v.Position = e.CenterItemIndex;
                };
            });
            t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(3), null, null, false));
            await Report($"W70.{sub}", appWrites ? "a foreign scroll 0 → 3; an app Scrolled handler writes the derived centre (1): MAUI scrolls there (expected p1)" : "a foreign scroll 0 → 3 (MAUI's answers skipped, lands on 3)", view, t, appWrites ? "p1" : "p3");
        }
        // 70.5 Nested: during a foreign scroll, a PositionChanged handler (nested in MAUI's derived write) writes 4; a
        // CurrentItemChanged handler (nested in MAUI's mapping) sets p4.
        foreach (var (sub, which) in new[] { ("5a", "PositionChanged"), ("5b", "CurrentItemChanged") })
        {
            var (view, t) = await WinShowOwned(c, new(WPages), 0);
            var fired = false;
            if (which == "PositionChanged") view.PositionChanged += (_, e) => { if (!fired && e.CurrentPosition != 4) { fired = true; view.Position = 4; } };
            else view.CurrentItemChanged += (_, e) => { if (!fired && !Equals(e.CurrentItem, "p4")) { fired = true; view.CurrentItem = "p4"; } };
            t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(2), null, null, false));
            await Report($"W70.{sub}", $"a {which} handler nested in MAUI's answer writes 4 during a foreign scroll toward 2", view, t, "p4");
        }
        // 70.6 Collection: an app subscriber on the items registered before MAUI's writes CurrentItem p4 (another item) or p3 (the
        // item MAUI's handler then picks) when the current item p2 is removed.
        foreach (var (sub, item) in new[] { ("6a", "p4"), ("6b", "p3"), ("6c", "") })
        {
            var items = new ObservableCollection<string>(WPages);
            WinOwnedCarousel? holder = null;
            var fired = false;
            items.CollectionChanged += (_, _) =>
            {
                if (fired || holder is null || item.Length == 0) return;
                fired = true;
                holder.Owners.Log.Add($"(app CollectionChanged writes CurrentItem {item}, bracket depth {holder.Owners.Bracket})");
                holder.CurrentItem = item;
            };
            var (view, t) = await WinShowOwned(c, items, 2);
            view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
            holder = view;
            t.Write(() => items.RemoveAt(2));
            await Report($"W70.{sub}", item.Length == 0 ? "the current item p2 removed, no app write (MAUI's collection answer skipped; KeepScrollOffset keeps p3)" : $"an app CollectionChanged subscriber before MAUI's writes CurrentItem {item} when p2 is removed", view, t, item.Length == 0 ? "p3" : item);
        }
        // 70.7 The load: MAUI's initial positioning inside the SizeChanged bracket is attributed to MAUI and skipped.
        {
            c.Unmount();
            var view = new WinOwnedCarousel { ItemsSource = new ObservableCollection<string>(WPages) };
            WinShape(view, false, 0, 0);
            view.Position = 3;
            var trace = new WinCarTrace(view);
            c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W70" }, view } });
            await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the carousel to load", 10000);
            await Task.Delay(800);
            trace.Attach();
            WNote("W70.7", $"the load at Position 3: skipped {view.Owners.Skipped}, passed {view.Owners.Passed}; log [{string.Join(" ", view.Owners.Log.Take(40))}]; events [{trace.Drain()}]; {trace.State()}");
        }
        Check(true, "ran");
    }

    // ── W71: the item subtree out of UI Automation ───────────────────────────────

    private sealed class WinXamlTree : ISubtreeHost<W.UIElement>
    {
        private static W.DependencyProperty View => W.Automation.AutomationProperties.AccessibilityViewProperty;

        public IEnumerable<W.UIElement> Children(W.UIElement node)
        {
            var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++)
                if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i) is W.UIElement child) yield return child;
        }

        public W.UIElement? Parent(W.UIElement node) => Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node) as W.UIElement;

        public bool IsHidden(W.UIElement node) => W.Automation.AutomationProperties.GetAccessibilityView(node) == W.Automation.Peers.AccessibilityView.Raw;

        public object Local(W.UIElement node) => node.ReadLocalValue(View) is var v && v == W.DependencyProperty.UnsetValue ? SubtreeHide<W.UIElement>.Unset : v;

        public void Hide(W.UIElement node) => W.Automation.AutomationProperties.SetAccessibilityView(node, W.Automation.Peers.AccessibilityView.Raw);

        public void Restore(W.UIElement node, object prior)
        {
            if (ReferenceEquals(prior, SubtreeHide<W.UIElement>.Unset)) node.ClearValue(View);
            else node.SetValue(View, prior);
        }
    }

    private static async Task WinSubtreeIsolation(FixtureContext c)
    {
        c.Unmount();
        var view = new MauiCarouselView
        {
            ItemsSource = new ObservableCollection<string>(Enumerable.Range(0, 12).Select(i => $"p{i}")),
            ItemTemplate = new DataTemplate(() =>
            {
                var label = new CLabel();
                label.SetBinding(CLabel.TextProperty, ".");
                var button = new Button { Text = "press" };
                var entry = new Entry { Placeholder = "type" };
                return new VerticalStackLayout { Children = { label, button, entry } };
            }),
            Loop = false,
            PeekAreaInsets = new Thickness(40, 0),
            HeightRequest = 200,
            WidthRequest = 300,
            HorizontalOptions = LayoutOptions.Start,
        };
        var trace = new WinCarTrace(view);
        c.ShowNative(new VerticalStackLayout { Children = { new Button { Text = "before" }, view } });
        await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the carousel to load", 10000);
        trace.Attach();
        await trace.Frames(800, untilRest: true);
        var list = trace.List;
        var scroller = trace.Scroller!;

        // Every accessible element under the list's peer, recursively, with its control and content view flags.
        (int Control, int Content, int Total, string Sample) Walk()
        {
            var root = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(list);
            int control = 0, content = 0, total = 0;
            var names = new List<string>();
            var pending = new Stack<Microsoft.UI.Xaml.Automation.Peers.AutomationPeer>();
            if (root is not null) pending.Push(root);
            while (pending.Count > 0 && total < 5000)
            {
                var p = pending.Pop();
                total++;
                var isControl = p.IsControlElement();
                if (isControl) control++;
                if (p.IsContentElement()) content++;
                if (isControl && names.Count < 12) names.Add($"{p.GetAutomationControlType()}:{p.GetName()}");
                foreach (var child in p.GetChildren() ?? []) pending.Push(child);
            }
            return (control, content, total, string.Join(", ", names));
        }

        var before = Walk();
        WNote("W71.0", $"visible: control {before.Control}, content {before.Content}, peers {before.Total}: {before.Sample}");

        // Containers only (revision 7): each realized ListViewItem Raw.
        var containers = WinUITree.Walk(list).OfType<WC.ListViewItem>().ToList();
        var priors = containers.Select(x => x.ReadLocalValue(W.Automation.AutomationProperties.AccessibilityViewProperty)).ToList();
        foreach (var x in containers) W.Automation.AutomationProperties.SetAccessibilityView(x, W.Automation.Peers.AccessibilityView.Raw);
        var listPrior = list.ReadLocalValue(W.Automation.AutomationProperties.AccessibilityViewProperty);
        W.Automation.AutomationProperties.SetAccessibilityView(list, W.Automation.Peers.AccessibilityView.Raw);
        var containersOnly = Walk();
        WNote("W71.1", $"the list and its containers Raw: control {containersOnly.Control}, content {containersOnly.Content}: {containersOnly.Sample}");
        for (var i = 0; i < containers.Count; i++)
        {
            if (priors[i] == W.DependencyProperty.UnsetValue) containers[i].ClearValue(W.Automation.AutomationProperties.AccessibilityViewProperty);
            else containers[i].SetValue(W.Automation.AutomationProperties.AccessibilityViewProperty, priors[i]);
        }

        // The renderer's SubtreeHide on the scroll viewer (every descendant, recorded), the list itself Raw; a far jump while
        // hidden realizes new containers, re-hidden at the list's next layout pass.
        var hide = new SubtreeHide<W.UIElement>(new WinXamlTree());
        hide.Exclude(scroller);
        EventHandler<object> rehide = (_, _) => hide.Rehide(scroller);
        list.LayoutUpdated += rehide;
        var hidden = Walk();
        WNote("W71.2", $"the list Raw and SubtreeHide on the scroll viewer: control {hidden.Control}, content {hidden.Content}: {hidden.Sample}");
        scroller.ChangeView(9 * 220, null, null, true);
        await trace.Frames(500, untilRest: true);
        var realized = Walk();
        WNote("W71.3", $"after a far jump while hidden (new containers realized, re-hidden at layout): control {realized.Control}, content {realized.Content}: {realized.Sample}; shown {trace.Shown()}");
        list.LayoutUpdated -= rehide;
        hide.Lift(scroller);
        if (listPrior == W.DependencyProperty.UnsetValue) list.ClearValue(W.Automation.AutomationProperties.AccessibilityViewProperty);
        else list.SetValue(W.Automation.AutomationProperties.AccessibilityViewProperty, listPrior);
        var lifted = Walk();
        WNote("W71.4", $"lifted: control {lifted.Control}, content {lifted.Content}: {lifted.Sample}; the scroll viewer's view {W.Automation.AutomationProperties.GetAccessibilityView(scroller)} (local {scroller.ReadLocalValue(W.Automation.AutomationProperties.AccessibilityViewProperty)})");
        scroller.ChangeView(0, null, null, true);
        await trace.Frames(500, untilRest: true);
        var back = Walk();
        WNote("W71.5", $"back at the start: control {back.Control}, content {back.Content} (the visible state had {before.Control}/{before.Content}): {back.Sample}");
        Check(before.Control > 0, "the walk sees the items' controls while visible (positive control)");
    }
#endif
}
