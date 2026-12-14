using System.Reflection;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiControls = Microsoft.Maui.Controls;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// PR #39 review L1: every direct view, mounted from an element that declares nothing beyond its factory's required
/// arguments, reads as a fresh MAUI control with the same arguments through every MAUI interface property it implements.
/// MAUI's handlers map those properties to the platform, so a value MAUI's own control never has (the direct entry's
/// placeholder "", an Android hint) is a platform difference. A difference is either fixed or listed in
/// <see cref="Intended"/> with its reason.
/// </summary>
public sealed class DirectDefaultsParityTests
{
    // Properties that aren't a control's value: the handler, the tree, layout results and identity.
    private static readonly HashSet<string> NotValues =
    [
        "Handler", "Parent", "Frame", "DesiredSize", "IsMeasureValid", "IsArrangeValid", "Count", "IsReadOnly@IList", "Item",
        "ClipBounds", "LayoutHandler",
    ];

    /// <summary>Differences kept on purpose: interface.property → why.</summary>
    private static readonly Dictionary<string, string> Intended = new()
    {
        ["ISafeAreaView.IgnoreSafeArea"] = "direct layouts leave safe-area insets to the page, as nested Controls layouts do through the internal ISafeAreaView2",
    };

    public sealed record Case(string Name, Func<Element> Declare, Func<object> Fresh);

    public static TheoryData<string> Cases => new(AllCases.Select(c => c.Name));

    private static readonly Case[] AllCases =
    [
        new("Label", () => Label("t"), () => new MauiControls.Label { Text = "t" }),
        new("Button", () => Button("t"), () => new MauiControls.Button { Text = "t" }),
        new("Entry", () => Entry("t"), () => new MauiControls.Entry { Text = "t" }),
        new("CheckBox", () => CheckBox(true), () => new MauiControls.CheckBox { IsChecked = true }),
        new("Switch", () => Switch(true), () => new MauiControls.Switch { IsToggled = true }),
        new("Slider", () => Slider(0.5), () => new MauiControls.Slider { Value = 0.5 }),
        new("ProgressBar", () => ProgressBar(0.5), () => new MauiControls.ProgressBar { Progress = 0.5 }),
        new("ActivityIndicator", () => ActivityIndicator(), () => new MauiControls.ActivityIndicator { IsRunning = true }),
        new("Image", () => Image((ImageSource?)null), () => new MauiControls.Image()),
        new("VStack", () => VStack(), () => new MauiControls.VerticalStackLayout()),
        new("HStack", () => HStack(), () => new MauiControls.HorizontalStackLayout()),
        new("Grid", () => Grid("", ""), () => new MauiControls.Grid()),
    ];

    /// <summary>The differences of one direct view from its MAUI control, as "Interface.Property: direct X, MAUI Y".</summary>
    internal static List<string> Differences(object direct, object fresh) => Differences(direct, fresh, out _);

    internal static List<string> Differences(object direct, object fresh, out int compared)
    {
        var found = new List<string>();
        compared = 0;
        foreach (var iface in direct.GetType().GetInterfaces().Where(i => i.Namespace == "Microsoft.Maui" && i.IsAssignableFrom(fresh.GetType()))
                     .OrderBy(i => i.Name))
        {
            foreach (var property in iface.GetProperties().Where(p => p.GetMethod is not null && p.GetIndexParameters().Length == 0))
            {
                if (NotValues.Contains(property.Name) || NotValues.Contains($"{property.Name}@{iface.Name}")) continue;
                if (typeof(Delegate).IsAssignableFrom(property.PropertyType)) continue;
                string Read(object o, out object? value)
                {
                    try
                    {
                        value = property.GetValue(o);
                        return Show(value);
                    }
                    catch (TargetInvocationException e)
                    {
                        value = null;
                        return "throws " + e.InnerException?.GetType().Name;
                    }
                }
                compared++;
                var d = Read(direct, out var dv);
                var m = Read(fresh, out var mv);
                if (!Same(dv, mv) || d != m) found.Add($"{iface.Name}.{property.Name}: direct {d}, MAUI {m}");
            }
        }
        return found.Distinct().ToList();
    }

    private static bool Same(object? a, object? b) => a switch
    {
        null => b is null,
        IEnumerable<object> list when b is IEnumerable<object> other => list.Select(Show).SequenceEqual(other.Select(Show)),
        _ => a.Equals(b),
    };

    private static string Show(object? v) => v switch
    {
        null => "null",
        string s => $"\"{s}\"",
        System.Collections.IEnumerable e when v is not string => "[" + string.Join(", ", e.Cast<object?>().Select(Show)) + "]",
        _ => v.ToString() ?? "?",
    };

    // The audit: one direct view type per case. Mutants: the direct entry's original placeholder ("" and `?? ""` at
    // mount) turns the entry case red (IPlaceholder.Placeholder: direct "", MAUI null); DirectView.AutomationId = "" turns
    // all twelve red. The field initializer alone is overwritten at mount (equivalent).
    [Theory]
    [MemberData(nameof(Cases))]
    public void AnUndeclaredDirectView_ReadsAsAFreshMauiControl(string name)
    {
        var @case = AllCases.Single(c => c.Name == name);
        var host = new TestHost(DirectHandlers.CreateRegistry()).Render(@case.Declare());
        var direct = Assert.IsAssignableFrom<DirectView>(host.RootView);
        var differences = Differences(direct, @case.Fresh(), out var compared)
            .Where(d => !Intended.ContainsKey(d[..d.IndexOf(':')]))
            .ToList();
        // Coverage: at least IView's own value properties (about thirty) are compared for every type.
        Assert.True(compared >= 30, $"{direct.GetType().Name}: only {compared} properties compared");
        Assert.True(differences.Count == 0, $"{direct.GetType().Name} differs from MAUI's control ({compared} properties compared):\n" + string.Join("\n", differences));
    }

    // The instrument's positive control: a property set on the MAUI control alone is reported.
    [Fact]
    public void TheComparison_SeesAOnePropertyDifference()
    {
        var host = new TestHost(DirectHandlers.CreateRegistry()).Render(Entry("t"));
        var differences = Differences(host.RootView!, new MauiControls.Entry { Text = "t", Placeholder = "p" });
        Assert.Contains(differences, d => d.StartsWith("IPlaceholder.Placeholder:", StringComparison.Ordinal));
    }
}
