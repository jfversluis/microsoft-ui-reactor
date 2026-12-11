using System.Collections.ObjectModel;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Wrappers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace ShipApp;

// Spec 907 §5 (4f-3): the wrapper generator as the package ships it. The packed generator (analyzers/dotnet/cs) generates
// these two wrappers in the consumer from the packed authoring attributes (lib/); the trimmed and NativeAOT publishes
// compile them (WG9: no IL warning names Reactor), and Run checks them on both registries.

/// <summary>A consumer's own control: a controlled level, a view slot and an existing collection of marks.</summary>
public class ShipGauge : ContentView
{
    public static readonly BindableProperty LevelProperty = BindableProperty.Create(nameof(Level), typeof(int), typeof(ShipGauge));
    public int Level { get => (int)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }

    public static readonly BindableProperty BadgeProperty = BindableProperty.Create(nameof(Badge), typeof(View), typeof(ShipGauge));
    public View? Badge { get => (View?)GetValue(BadgeProperty); set => SetValue(BadgeProperty, value); }

    public IList<ShipMark> Marks { get; } = new ObservableCollection<ShipMark>();

    public event EventHandler? LevelChosen;

    /// <summary>The user chooses a level.</summary>
    public void Choose(int level)
    {
        Level = level;
        LevelChosen?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>A non-visual item of <see cref="ShipGauge.Marks"/>.</summary>
public class ShipMark : Microsoft.Maui.Controls.Element
{
    public static readonly BindableProperty LabelProperty = BindableProperty.Create(nameof(Label), typeof(string), typeof(ShipMark));
    public string? Label { get => (string?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
}

[GenerateReactorWrapper(typeof(ShipGauge))]
[WrapControlled("Level", ChangedEvent = "LevelChosen")]
[WrapCollection("Marks")]
public partial record ShipGaugeElement;

[GenerateReactorObject(typeof(ShipMark))]
public partial record ShipMarkElement;

public static class ShipWrappers
{
    private sealed class Immediate : IRenderScheduler
    {
        public bool CheckAccess() => true;
        public void Post(Action work) => work();
    }

    public static void Run(string where)
    {
        foreach (var (name, registry) in new[] { ("controls", MauiHandlers.CreateRegistry()), ("direct", DirectHandlers.CreateRegistry()) })
        {
            object? native = null;
            var changes = new List<int>();
            var root = new ReactorRoot(registry, new Immediate(), n => native = n);
            Element Gauge(int level, params string[] marks) => ShipGaugeElement.ShipGauge(level: level, onLevelChanged: changes.Add,
                badge: Label("badge"), marks: [.. marks.Select(m => (Element?)(ShipMarkElement.ShipMark(label: m) with { Key = m }))]);
            root.Render(Gauge(2, "a", "b"));
            var gauge = native as ShipGauge;
            var marks = gauge?.Marks;
            var a = marks?.FirstOrDefault();
            Ship.Check(gauge is { Level: 2, Badge: MauiLabel { Text: "badge" } } && marks is [{ Label: "a" }, { Label: "b" }],
                $"{where} wrappers [{name}]: the generated wrapper mounts its value, its Controls-view slot and its collection's items",
                $"{gauge?.Level}, {gauge?.Badge?.GetType().Name}, [{string.Join(",", marks?.Select(m => m.Label) ?? [])}]");
            root.Render(Gauge(3, "b", "a"));
            Ship.Check(gauge is { Level: 3 } && ReferenceEquals(marks, gauge.Marks) && ReferenceEquals(a, marks![1]) && changes.Count == 0,
                $"{where} wrappers [{name}]: an update writes the value unreported and moves an item within the control's own collection",
                $"{gauge?.Level}, [{string.Join(",", marks?.Select(m => m.Label) ?? [])}], changes {changes.Count}");
            gauge!.Choose(5);
            Ship.Check(changes is [5], $"{where} wrappers [{name}]: the user's change is reported", $"[{string.Join(",", changes)}]");
            root.Unmount();
            Ship.Check(marks!.Count == 0, $"{where} wrappers [{name}]: the unmount takes the items out of the collection", $"{marks.Count}");
        }
    }
}
