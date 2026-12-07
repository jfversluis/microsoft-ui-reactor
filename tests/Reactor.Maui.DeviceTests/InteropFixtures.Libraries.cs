#if REACTOR_INTEROP
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Maps;
using Microsoft.UI.Reactor.Maui.Handlers;
using Syncfusion.Maui.Toolkit.SegmentedControl;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using Map = Microsoft.Maui.Controls.Maps.Map;

namespace Reactor.Maui.DeviceTests;

// Spec 907 §3.5 (4f-1): the acceptance cases, through XamlHost, in a ReactorInterop=true build.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> InteropLibraryHostFixtures() =>
    [
        new("XamlHost_Libraries_Signature", XlSignature, 120),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"XamlHost_Libraries_Segmented [{v}]", c => XlSegmented(c, v), 90)),
        new("XamlHost_Libraries_Map", XlMap, 90),
    ];

    /// <summary>What the signature page and its Blazor component share (PointOfSale's WeakReferenceMessenger, as a singleton).</summary>
    internal sealed class SignatureService
    {
        public event Action? ClearRequested;
        public event Action? DoneRequested;
        public event Action? DrawRequested;
        public int Strokes { get; set; }
        public byte[]? Bytes { get; set; }
        public void Clear() => ClearRequested?.Invoke();
        public void Done() => DoneRequested?.Invoke();
        public void Draw() => DrawRequested?.Invoke();
    }

    /// <summary>
    /// The signature canvas's stand-in: an HTML canvas whose strokes the service draws, clears and reads back
    /// (Ril.BlazorSignatureCanvas isn't in the offline feed; the hosting, DI and messaging shape is the page's).
    /// </summary>
    internal sealed class SignatureCanvas : ComponentBase, IDisposable
    {
        [Inject] public SignatureService Service { get; set; } = default!;

        protected override void OnInitialized()
        {
            Service.DrawRequested += OnDraw;
            Service.ClearRequested += OnClear;
            Service.DoneRequested += OnDone;
        }

        private void OnDraw() => InvokeAsync(() => { Service.Strokes++; StateHasChanged(); });
        private void OnClear() => InvokeAsync(() => { Service.Strokes = 0; StateHasChanged(); });
        private void OnDone() => InvokeAsync(() => Service.Bytes = System.Text.Encoding.UTF8.GetBytes($"strokes:{Service.Strokes}"));

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "canvas");
            builder.AddAttribute(1, "id", "signature");
            builder.AddAttribute(2, "data-strokes", Service.Strokes);
            builder.CloseElement();
        }

        public void Dispose()
        {
            Service.DrawRequested -= OnDraw;
            Service.ClearRequested -= OnClear;
            Service.DoneRequested -= OnDone;
        }
    }

    /// <summary>
    /// §3.5 (1): PointOfSale's signature page through XamlHost: a BlazorWebView whose root component injects the singleton
    /// the Reactor page reads with UseService; Draw, Clear and Done reach the component and Done's bytes come back.
    /// </summary>
    private static async Task XlSignature(FixtureContext c)
    {
        SignatureService? service = null;
        Element Tree() => RenderEachTime(ctx =>
        {
            service = ctx.UseService<SignatureService>();
            return Grid("*,Auto", "*",
                XamlHost(() =>
                {
                    var blazor = new BlazorWebView { HostPage = "wwwroot/index.html" };
                    blazor.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(SignatureCanvas) });
                    return blazor;
                }).Grid(0, 0),
                Label("signature").AutomationId("xl-sig").Grid(1, 0));
        });
        var page = new ReactorPage(Tree());
        c.Pages.Set(page);
        // On Apple, disconnecting a BlazorWebView mid-navigation crashes the app from WebKit's navigation delegate (§9),
        // which would hide this fixture's failure: print it first.
        try { await XlSignatureBody(c, page, () => service); }
        catch (Exception ex) { Console.WriteLine($"# XamlHost_Libraries_Signature failed: {ex.Message.Replace('\n', '|')}"); throw; }
    }

    private static async Task XlSignatureBody(FixtureContext c, ReactorPage page, Func<SignatureService?> current)
    {
        await Loaded<IView>(c, "xl-sig");
        var service = current();
        Check(service is not null, "the page resolved the shared service");
        var appService = IPlatformApplication.Current!.Services.GetService<SignatureService>();
        Check(ReferenceEquals(service, appService), "the singleton both sides get");
        var blazorView = c.Find<BlazorWebView>();
        // The label row lays out first; the web view's native frame follows in a later layout pass on Apple.
        await c.WaitFor(() => Platform.Size(blazorView) is { Width: > 0, Height: > 0 }, "the web view to fill its row");

        // The component subscribes once it initializes (the web view's own schedule): Draw until it answers.
        await c.WaitFor(() => { service!.Draw(); return service.Strokes > 0; }, "the canvas to draw", 20000);
        service!.Draw();
        await c.WaitFor(() => service.Strokes >= 2, "a second stroke");
        service.Clear();
        await c.WaitFor(() => service.Strokes == 0, "Clear to clear the canvas");
        service.Draw();
        await c.WaitFor(() => service.Strokes == 1, "a stroke after the clear");
        service.Done();
        await c.WaitFor(() => service.Bytes is not null, "Done to return the canvas's bytes");
        Equal("strokes:1", System.Text.Encoding.UTF8.GetString(service.Bytes!), "Done's bytes");
        page.Unmount();
    }

    private sealed record XlSegmentProps(int Index, Action<int> OnChange);

    /// <summary>
    /// §3.5 (2): SfSegmentedControl through the typed XamlHost: the items and a non-zero selection written in one turn at its
    /// first ParentChanged (X2b), and SelectionChanged reaching the live props.
    /// </summary>
    private static async Task XlSegmented(FixtureContext c, string variant)
    {
        var changes = new List<string>();
        SfSegmentedControl? seg = null;
        var writeError = (Exception?)null;
        Element Tree(int index, string tag) => VStack(8, Label("seg").AutomationId("xl-seg-top"),
            XamlHost(new XlSegmentProps(index, i => changes.Add($"{tag}:{i}")), ctx =>
            {
                var s = seg = new SfSegmentedControl { HeightRequest = 44 };
                s.SelectionChanged += (_, e) => { if (e.NewIndex is int i) ctx.Props?.OnChange(i); };
                void First(object? sender, EventArgs e)
                {
                    if (s.Parent is null) return;
                    s.ParentChanged -= First;
                    try
                    {
                        s.ItemsSource = new List<SfSegmentItem> { new() { Text = "Light" }, new() { Text = "Dark" }, new() { Text = "System" } };
                        if (ctx.Capture().TryGetProps(out var props)) s.SelectedIndex = props.Index;
                    }
                    catch (Exception ex) { writeError = ex; }
                }
                s.ParentChanged += First;
                return s;
            }, (s, p) => { if (s.ItemsSource is not null && s.SelectedIndex != p.Index) s.SelectedIndex = p.Index; }));
        c.Show(Tree(2, "first"), variant == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry());
        await Loaded<IView>(c, "xl-seg-top");
        await c.WaitFor(() => seg is { Handler: not null }, "the segmented control to connect");
        await c.Settle(800);
        Check(writeError is null, $"the first-parent write is clean: {writeError}");
        Equal(2, seg!.SelectedIndex, "the initial selection");
        Equal(3, (seg.ItemsSource as System.Collections.IList)?.Count ?? 0, "the segments");
        Check(c.UnhandledErrors.Count == 0, $"no unhandled errors: {string.Join(" | ", c.UnhandledErrors.Select(e => e.Message))}");

        c.Render(Tree(2, "second"));
        changes.Clear();
        seg.SelectedIndex = 1; // a change the control reports
        await c.WaitFor(() => changes.Count > 0, "SelectionChanged to reach the props");
        Check(changes[^1] == "second:1", $"SelectionChanged reached the live props: [{string.Join(", ", changes)}]");
    }

    /// <summary>§3.5 (3): a Map through XamlHost (MapKit on Apple). Android without a Google Maps key: PENDING-MANUAL (X4).</summary>
    private static async Task XlMap(FixtureContext c)
    {
        if (DeviceInfo.Platform == DevicePlatform.Android)
        {
            PendingManual("XamlHost_Libraries_Map on Android (needs a Google Maps API key; without one the app crashes, X4)");
            throw new SkipException("Android's map needs a Google Maps key; PENDING-MANUAL");
        }
        Map? map = null;
        Element Tree(bool show) => VStack(Label("map").AutomationId("xl-map-top"), show ? XamlHost(() =>
        {
            map = new Map { HeightRequest = 240 };
            map.Pins.Add(new Pin { Label = "Amsterdam", Location = new Location(52.37, 4.89) });
            return map;
        }) : null);
        c.Show(Tree(true), MauiHandlers.CreateRegistry());
        await Loaded<IView>(c, "xl-map-top");
        await c.WaitFor(() => map?.Handler?.PlatformView is not null, "the map to connect");
        await c.Settle(800);
        Check(Platform.Size(map!) is { Width: > 0, Height: > 200 }, $"the map is laid out ({Platform.Size(map!)})");
        map!.MoveToRegion(MapSpan.FromCenterAndRadius(new Location(52.37, 4.89), Distance.FromKilometers(2)));
        await c.WaitFor(() => map.VisibleRegion is { } r && Math.Abs(r.Center.Latitude - 52.37) < 0.2, "the map to move to the region");
        c.Render(Tree(false));
        await c.WaitFor(() => map.Handler is null, "the removed map to be disconnected");
    }
}
#endif
