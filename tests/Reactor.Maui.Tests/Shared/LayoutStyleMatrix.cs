using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiButton = Microsoft.Maui.Controls.Button;

namespace Microsoft.UI.Reactor.Maui.Testing;

/// <summary>
/// Where the style matrix's trees live: headless, nowhere (MAUI's styles resolve through the logical tree alone); on a
/// device, the fixture's page, with a settle after each change.
/// </summary>
public interface IStyleMatrixStage
{
    Application App { get; }

    /// <summary>Shows <paramref name="root"/>; returns once <paramref name="loaded"/> is on screen.</summary>
    Task Show(View root, View loaded);

    Task Settle(int milliseconds);
}

/// <summary>A behavior that counts its attachments per target.</summary>
public sealed class MatrixCountingBehavior : Behavior<VisualElement>
{
    public static readonly ConditionalWeakTable<BindableObject, StrongBox<int>> Attached = new();
    public static int Of(BindableObject target) => Attached.TryGetValue(target, out var box) ? box.Value : 0;
    protected override void OnAttachedTo(VisualElement bindable) { Attached.GetOrCreateValue(bindable).Value++; base.OnAttachedTo(bindable); }
}

public sealed class MatrixSubVerticalStackLayout : VerticalStackLayout { }
public sealed class MatrixSubHorizontalStackLayout : HorizontalStackLayout { }
public sealed class MatrixSubGrid : Grid { }
public sealed class MatrixSubFlexLayout : FlexLayout { }
public sealed class MatrixSubAbsoluteLayout : AbsoluteLayout { }

/// <summary>
/// Spec 905 §2.1.12 (K1): the style matrix, 22 cases of MAUI's type-based style contracts on each of the five layout
/// kinds Reactor creates. Stock MAUI layouts are the oracle; a candidate made through Reactor's registries must read the
/// same in every case, and a plain subclass (the negative control) doesn't. Shared by the headless tests and the device
/// fixture <c>Layouts_StyleMatrix</c>.
/// </summary>
public static class LayoutStyleMatrix
{
    public static readonly string[] Kinds = ["VerticalStackLayout", "HorizontalStackLayout", "Grid", "FlexLayout", "AbsoluteLayout"];

    public static Layout Stock(string kind) => kind switch
    {
        "VerticalStackLayout" => new VerticalStackLayout(),
        "HorizontalStackLayout" => new HorizontalStackLayout(),
        "Grid" => new Grid(),
        "FlexLayout" => new FlexLayout(),
        _ => new AbsoluteLayout(),
    };

    public static Layout PlainSubclass(string kind) => kind switch
    {
        "VerticalStackLayout" => new MatrixSubVerticalStackLayout(),
        "HorizontalStackLayout" => new MatrixSubHorizontalStackLayout(),
        "Grid" => new MatrixSubGrid(),
        "FlexLayout" => new MatrixSubFlexLayout(),
        _ => new MatrixSubAbsoluteLayout(),
    };

    /// <summary>
    /// The kind's element, with no children. On the direct registry a no-op <c>Set</c> makes it need its Controls view
    /// (the only way that registry creates a MAUI layout).
    /// </summary>
    public static ViewElement Element(string kind, bool forceControls)
    {
        ViewElement element = kind switch
        {
            "VerticalStackLayout" => VStack(),
            "HorizontalStackLayout" => HStack(),
            "Grid" => new GridElement([]),
            "FlexLayout" => FlexLayout(),
            _ => AbsoluteLayout(),
        };
        return forceControls ? element.Set<ViewElement, object>(static _ => { }) : element;
    }

    public sealed record Case(string Name, Func<IStyleMatrixStage, string, Func<Layout>, Task<string>> Run);

    /// <summary>Each case's reading for <paramref name="make"/>'s layouts, in case order.</summary>
    public static async Task<List<(string Case, string Reading)>> Read(IStyleMatrixStage stage, string kind, Func<Layout> make, Action<string>? starting = null,
        Func<string, string, string?>? notApplicable = null)
    {
        var readings = new List<(string, string)>();
        var original = stage.App.UserAppTheme;
        try
        {
            stage.App.UserAppTheme = AppTheme.Light;
            foreach (var test in Cases())
            {
                string reading;
                // The case about to run, for a crash that ends the process mid-matrix (spec 908 B300).
                starting?.Invoke(test.Name);
                // A case the stage can't run (the same for every candidate, so parity holds): its reason is the reading.
                if (notApplicable?.Invoke(kind, test.Name) is { } reason) reading = $"n/a: {reason}";
                else try { reading = await test.Run(stage, kind, make); }
                catch (Exception ex) { reading = $"threw {ex.GetType().Name}: {ex.Message}"; }
                readings.Add((test.Name, reading));
                stage.App.UserAppTheme = AppTheme.Light;
            }
        }
        finally
        {
            stage.App.UserAppTheme = original;
        }
        return readings;
    }

    /// <summary>The cases whose reading differs between <paramref name="oracle"/> and <paramref name="candidate"/>.</summary>
    public static List<string> Mismatches(List<(string Case, string Reading)> oracle, List<(string Case, string Reading)> candidate) =>
        [.. oracle.Zip(candidate).Where(p => p.First.Reading != p.Second.Reading)
            .Select(p => $"{p.First.Case.Split(' ')[0]} (stock {p.First.Reading}; candidate {p.Second.Reading})")];

    private static string Pad(Layout l) => $"{l.Padding.Left}";
    private static string PadBg(Layout l) => $"{l.Padding.Left}/{(l.BackgroundColor is { } bg ? bg.ToArgbHex() : "-")}";

    private static void SetClasses(Layout layout, params string[] classes) => layout.StyleClass = classes;

    private static Style S(Type target, bool derived = false, string? cls = null, params (BindableProperty Property, object Value)[] setters)
    {
        var style = new Style(target) { ApplyToDerivedTypes = derived };
        foreach (var (property, value) in setters) style.Setters.Add(new Setter { Property = property, Value = value });
        if (cls is not null) style.Class = cls;
        return style;
    }

    private static Layout WithChild(Layout layout, string text = "child")
    {
        layout.Add(new MauiButton { Text = text });
        return layout;
    }

    /// <summary>One candidate alone in a ContentView holding <paramref name="styles"/>, with a Controls button child.</summary>
    private static async Task<(ContentView Host, Layout Layout)> Mount(IStyleMatrixStage stage, Func<Layout> make, params Style[] styles)
    {
        var host = new ContentView();
        foreach (var style in styles)
        {
            if (style.Class is { Length: > 0 } cls) host.Resources[$"Microsoft.Maui.Controls.StyleClass.{cls}"] = new List<Style> { style };
            else host.Resources[style.TargetType.FullName!] = style;
        }
        var layout = WithChild(make());
        host.Content = layout;
        await stage.Show(host, (View)layout[0]);
        return (host, layout);
    }

    private static readonly Color LightRed = Color.FromRgb(0xE0, 0x20, 0x20);
    private static readonly Color DarkBlue = Color.FromRgb(0x20, 0x40, 0xE0);

    public static IEnumerable<Case> Cases()
    {
        var pad = Layout.PaddingProperty;
        var bg = VisualElement.BackgroundColorProperty;
        // I: implicit styles.
        yield return new("I1 the kind's style", async (s, k, make) => PadBg((await Mount(s, make, S(Stock(k).GetType(), false, null, (pad, new Thickness(7)), (bg, Colors.Teal)))).Layout));
        yield return new("I2 the kind's style, IsEnabled false", async (s, k, make) => { var (_, l) = await Mount(s, make, S(Stock(k).GetType(), false, null, (VisualElement.IsEnabledProperty, false))); return $"{l.IsEnabled}/{((VisualElement)l[0]).IsEnabled}"; });
        yield return new("I3 Layout style", async (s, k, make) => Pad((await Mount(s, make, S(typeof(Layout), false, null, (pad, new Thickness(9))))).Layout));
        yield return new("I4 Layout style, derived", async (s, k, make) => PadBg((await Mount(s, make, S(typeof(Layout), true, null, (pad, new Thickness(11)), (bg, Colors.Orange)))).Layout));
        yield return new("I5 the kind's style beside a derived Layout style", async (s, k, make) => Pad((await Mount(s, make, S(Stock(k).GetType(), false, null, (pad, new Thickness(7))), S(typeof(Layout), true, null, (pad, new Thickness(11))))).Layout));
        yield return new("I6 themed setter: Light, Dark, Light", async (s, k, make) =>
        {
            var (_, l) = await Mount(s, make, S(Stock(k).GetType(), false, null, (bg, new AppThemeBinding { Light = LightRed, Dark = DarkBlue })));
            var light = PadBg(l);
            s.App.UserAppTheme = AppTheme.Dark; await s.Settle(200);
            var dark = PadBg(l);
            s.App.UserAppTheme = AppTheme.Light; await s.Settle(200);
            return $"{light} {dark} {PadBg(l)}";
        });
        yield return new("I7 declared 3, cleared", async (s, k, make) =>
        {
            var (_, l) = await Mount(s, make, S(Stock(k).GetType(), false, null, (pad, new Thickness(7))));
            var before = Pad(l);
            l.Padding = new Thickness(3); var local = Pad(l);
            l.ClearValue(pad);
            return $"{before} {local} {Pad(l)}";
        });
        yield return new("I8 replaced, restored, removed", async (s, k, make) =>
        {
            var type = Stock(k).GetType();
            var (host, l) = await Mount(s, make, S(type, false, null, (pad, new Thickness(7))));
            var original = host.Resources[type.FullName!];
            var first = Pad(l);
            host.Resources[type.FullName!] = S(type, false, null, (pad, new Thickness(13))); await s.Settle(50);
            var replaced = Pad(l);
            host.Resources[type.FullName!] = original; await s.Settle(50);
            var restored = Pad(l);
            host.Resources.Remove(type.FullName!); await s.Settle(50);
            return $"{first} {replaced} {restored} {Pad(l)}";
        });
        // C: style classes.
        yield return new("C1 class, not derived", async (s, k, make) => { var (_, l) = await Mount(s, make, S(Stock(k).GetType(), false, "k", (pad, new Thickness(15)))); SetClasses(l, "k"); await s.Settle(80); return Pad(l); });
        yield return new("C2 class, derived", async (s, k, make) => { var (_, l) = await Mount(s, make, S(Stock(k).GetType(), true, "k", (pad, new Thickness(15)))); SetClasses(l, "k"); await s.Settle(80); return Pad(l); });
        yield return new("C3 implicit 7 and class 15", async (s, k, make) => { var t = Stock(k).GetType(); var (_, l) = await Mount(s, make, S(t, false, null, (pad, new Thickness(7))), S(t, false, "k", (pad, new Thickness(15)))); SetClasses(l, "k"); await s.Settle(80); return Pad(l); });
        yield return new("C4 class 15, declared 3", async (s, k, make) => { var (_, l) = await Mount(s, make, S(Stock(k).GetType(), false, "k", (pad, new Thickness(15)))); SetClasses(l, "k"); await s.Settle(80); l.Padding = new Thickness(3); return Pad(l); });
        yield return new("C5 class on a stock descendant of the same kind", async (s, k, make) =>
        {
            var (_, l) = await Mount(s, make, S(Stock(k).GetType(), false, "k", (pad, new Thickness(15))));
            SetClasses(l, "k");
            var inner = Stock(k);
            inner.StyleClass = ["k"];
            l.Add(inner);
            await s.Settle(150);
            return $"{Pad(l)} inner {Pad(inner)}";
        });
        yield return new("C6 class list replaced", async (s, k, make) =>
        {
            var t = Stock(k).GetType();
            var (h, l) = await Mount(s, make, S(t, false, "k", (pad, new Thickness(15))));
            SetClasses(l, "k"); await s.Settle(80);
            var first = Pad(l);
            h.Resources["Microsoft.Maui.Controls.StyleClass.k"] = new List<Style> { S(t, false, "k", (pad, new Thickness(16))) };
            await s.Settle(80);
            return $"{first} {Pad(l)}";
        });
        // E: an explicit style.
        yield return new("E1 explicit stock-type style", async (s, k, make) => { var (_, l) = await Mount(s, make); l.Style = S(Stock(k).GetType(), false, null, (pad, new Thickness(27))); await s.Settle(50); return Pad(l); });
        // R: runtime styles from GetType().
        yield return new("R1 a style from GetType() beside the kind's style; a stock sibling", async (s, k, make) =>
        {
            var t = Stock(k).GetType();
            var host = new ContentView();
            host.Resources[t.FullName!] = S(t, false, null, (pad, new Thickness(7)));
            var l = WithChild(make());
            var sibling = WithChild(Stock(k), "sibling");
            host.Content = new StackLayout { Children = { l, sibling } };
            await s.Show(host, (View)sibling[0]);
            string outcome;
            try { host.Resources[l.GetType().FullName!] = S(l.GetType(), false, null, (pad, new Thickness(17))); outcome = "ok"; }
            catch (Exception ex) { outcome = $"threw {ex.GetType().Name}"; }
            await s.Settle(80);
            return $"{outcome}: candidate {Pad(l)}, stock sibling {Pad(sibling)}";
        });
        yield return new("R2 BasedOn: a GetType() style based on the stock style", async (s, k, make) =>
        {
            var t = Stock(k).GetType();
            var (h, l) = await Mount(s, make, S(t, false, null, (pad, new Thickness(7))));
            try
            {
                var derived = S(l.GetType(), false, null, (bg, Colors.Teal));
                derived.BasedOn = (Style)h.Resources[t.FullName!];
                h.Resources[l.GetType().FullName!] = derived;
                await s.Settle(80);
                return PadBg(l);
            }
            catch (Exception ex) { return $"threw {ex.GetType().Name}"; }
        });
        yield return new("R3 reverse BasedOn: a stock-type style based on a GetType() style", (s, k, make) =>
        {
            var l = make();
            try { _ = new Style(Stock(k).GetType()) { BasedOn = new Style(l.GetType()) }; return Task.FromResult("ok"); }
            catch (Exception ex) { return Task.FromResult($"threw {ex.GetType().Name}"); }
        });
        // A: Application.Resources present at construction.
        yield return new("A1 Application.Resources style present at construction, with a behavior", async (s, k, make) =>
        {
            var key = Stock(k).GetType().FullName!;
            var style = S(Stock(k).GetType(), false, null, (pad, new Thickness(19)));
            style.Behaviors.Add(new MatrixCountingBehavior());
            s.App.Resources[key] = style;
            try
            {
                var (_, l) = await Mount(s, make);
                await s.Settle(50);
                return $"{Pad(l)} behavior attached {MatrixCountingBehavior.Of(l)}";
            }
            finally { s.App.Resources.Remove(key); }
        });
        // N: nested and moved scopes.
        yield return new("N1 nested: inner 9 over outer 7; inner → 11; outer → 13", async (s, k, make) =>
        {
            var t = Stock(k).GetType();
            var outer = new ContentView();
            outer.Resources[t.FullName!] = S(t, false, null, (pad, new Thickness(7)));
            var inner = new ContentView();
            inner.Resources[t.FullName!] = S(t, false, null, (pad, new Thickness(9)));
            var l = WithChild(make());
            inner.Content = l;
            outer.Content = inner;
            await s.Show(outer, (View)l[0]);
            var first = Pad(l);
            inner.Resources[t.FullName!] = S(t, false, null, (pad, new Thickness(11))); await s.Settle(50);
            var innerReplaced = Pad(l);
            outer.Resources[t.FullName!] = S(t, false, null, (pad, new Thickness(13))); await s.Settle(50);
            return $"{first} {innerReplaced} {Pad(l)}";
        });
        yield return new("N2 moved to a scope without the style and back", async (s, k, make) =>
        {
            var t = Stock(k).GetType();
            var styled = new ContentView();
            styled.Resources[t.FullName!] = S(t, false, null, (pad, new Thickness(7)));
            var bare = new ContentView();
            var l = WithChild(make());
            styled.Content = l;
            await s.Show(new StackLayout { Children = { styled, bare } }, (View)l[0]);
            var first = Pad(l);
            styled.Content = null; bare.Content = l; await s.Settle(100);
            var moved = Pad(l);
            bare.Content = null; styled.Content = l; await s.Settle(100);
            return $"{first} {moved} {Pad(l)}";
        });
        // V: a visual state from the style; B: a behavior.
        yield return new("V1 the style's Disabled state: enabled, disabled, enabled", async (s, k, make) =>
        {
            var t = Stock(k).GetType();
            var style = S(t, false, null, (pad, new Thickness(7)));
            var groups = new VisualStateGroupList();
            var common = new VisualStateGroup { Name = "CommonStates" };
            common.States.Add(new VisualState { Name = "Normal" });
            var disabled = new VisualState { Name = "Disabled" };
            disabled.Setters.Add(new Setter { Property = bg, Value = Colors.Gray });
            common.States.Add(disabled);
            groups.Add(common);
            style.Setters.Add(new Setter { Property = VisualStateManager.VisualStateGroupsProperty, Value = groups });
            var (_, l) = await Mount(s, make, style);
            var a = PadBg(l);
            l.IsEnabled = false; await s.Settle(50);
            var b = PadBg(l);
            l.IsEnabled = true; await s.Settle(50);
            return $"{a} {b} {PadBg(l)}";
        });
        yield return new("B1 the style's behavior: attached, then the style replaced", async (s, k, make) =>
        {
            var t = Stock(k).GetType();
            var style = S(t, false, null, (pad, new Thickness(7)));
            style.Behaviors.Add(new MatrixCountingBehavior());
            var (h, l) = await Mount(s, make, style);
            var first = MatrixCountingBehavior.Of(l);
            h.Resources[t.FullName!] = S(t, false, null, (pad, new Thickness(8))); await s.Settle(50);
            return $"attached {first}, after replacement {MatrixCountingBehavior.Of(l)} (padding {Pad(l)})";
        });
    }
}
