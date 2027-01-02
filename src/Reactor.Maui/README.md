# Microsoft.UI.Reactor.Maui

Reactor for .NET MAUI: declarative, component-based UI written in C#, with React-style hooks
and keyed reconciliation, rendered to native views on Android, iOS, Mac Catalyst and Windows.

> **Status: preview.** The API can still change. Design notes, decisions and what has been verified
> on which platform: [spec 900](https://github.com/microsoft/microsoft-ui-reactor/blob/main/docs/specs/900-maui-renderer.md).

## Get started

Add the package to a .NET MAUI app (`dotnet new maui`):

```bash
dotnet add package Microsoft.UI.Reactor.Maui --prerelease
```

Write a component. `Render()` returns a description of the UI; Reactor creates and updates the
real controls to match it.

```csharp
using static Microsoft.UI.Reactor.Maui.Factories;

public sealed class Counter : Component
{
    public override Element Render()
    {
        var (count, setCount) = UseState(0);
        return VStack(12,
            Label($"Clicked {count} times").FontSize(18),
            Button("Click me", () => setCount(count + 1)))
            .Padding(24);
    }
}
```

Show it in a window:

```csharp
// MauiProgram.cs
builder
    .UseMauiApp<App>()
    .UseReactorDirectViews();

// App.xaml.cs
using static Microsoft.UI.Reactor.Maui.Factories;

public partial class App : Application
{
    public App() => InitializeComponent();

    protected override Window CreateWindow(IActivationState? activationState) =>
        new ReactorWindow(Component<Counter>(), activationState, DirectHandlers.CreateRegistry());
}
```

The package adds global usings for `Microsoft.UI.Reactor.Core`, `Microsoft.UI.Reactor.Maui`,
`Microsoft.UI.Reactor.Maui.Hosting`, `Microsoft.UI.Reactor.Maui.Direct` and `Microsoft.UI.Reactor.Input`
(element refs), plus `Element` and
`NavigationMode` aliases, because MAUI's own `Microsoft.Maui.Controls.Element` and
`Microsoft.Maui.ApplicationModel.NavigationMode` would otherwise make the bare names ambiguous. It also
aliases `PenLineCap`, `PenLineJoin` and `FillRule` for shapes: they live in
`Microsoft.Maui.Controls.Shapes`, and importing that namespace would bring in its `Path` and `Rectangle`
too. The factories are a `using static` you add per file, since names such as `Grid` and
`Label` would otherwise shadow MAUI's types everywhere. For animations it aliases `Curve`, `Transition`, `Edge`,
`AnimateProperty` and `AnimationScope` rather than importing `Microsoft.UI.Reactor.Animation`: that namespace's
`Easing` would clash with MAUI's `Microsoft.Maui.Easing`, which `Curve.Ease(ms, Easing.CubicOut)` takes. Set
`<ReactorImplicitUsings>false</ReactorImplicitUsings>` in the project to opt out of the global usings;
then add the namespaces you use per file, and the aliases as file-level ones, for example
`using PenLineJoin = Microsoft.Maui.Controls.Shapes.PenLineJoin;`.

## Two renderers

Both renderers take the same components. They differ only in the registry you pass:

| Registry | What it creates | Use it when |
|---|---|---|
| `DirectHandlers.CreateRegistry()` (needs `UseReactorDirectViews()`, which includes `UseReactor()`) | Labels, buttons, entries, check boxes, switches, sliders, progress, images and the stack and grid layouts as lightweight views that MAUI's platform handlers render directly, skipping the Controls layer (no bindable properties, bindings or logical tree). Everything else is a regular MAUI control. | You want the fastest rendering. Mounting and full updates are 27–58% faster, with 59–87% fewer allocations (spec 900 §4.1). |
| `MauiHandlers.CreateRegistry()`, or no registry (needs `UseReactor()`, or `UseReactorDirectViews()`) | Regular MAUI controls for everything. | You rely on implicit styles, `VisualStateManager`, effects or behaviors for every view. |

Both registries need `UseReactor()` on the `MauiAppBuilder` for the menu bar and the keyboard order (it registers
Reactor's menu items and its pages' host) and, on Windows, for carousels (it registers the carousel's Windows handler;
without it a carousel's position is written at mount only, and an error says so at the first one);
`UseReactorDirectViews()` calls it, so an app that uses the direct registry already has it.

To render an element with your own handler, or replace a built-in one, register it on the
registry you pass. The last registration for a type wins, so yours overrides the built-in one:

```csharp
var registry = MauiHandlers.CreateRegistry()
    .Register(new BadgeHandler())              // IElementHandler<BadgeElement, BadgeView>
    .RegisterForDerivedTypes(new ChipHandler()); // every record derived from ChipBase
```

The simplest way to write a handler for your own element is a `ControlDescriptor`. It writes the
element's values, applies the shared modifiers (margin, size, gestures, semantics…) and handles
controlled values, so the view always shows what the element declares:

```csharp
using Microsoft.UI.Reactor.Maui.Handlers;

public sealed record RatingElement(int Value, Action<int>? OnChanged = null) : ViewElement;

var rating = ControlDescriptor.Create<RatingElement, Stepper>()
    .Initial(static _ => 5.0, static (v, max) => v.Maximum = max)
    .Controlled(
        static e => (double)e.Value,                       // what the element declares
        static (v, value) => v.Value = value,              // show a value
        static (v, report) => v.ValueChanged += (_, e) => report(e.NewValue),
        static e => e.OnChanged is { } changed ? value => changed((int)value) : null,
        static v => v.Value);                              // what the view shows now

var registry = MauiHandlers.CreateRegistry().Register(rating);
```

`RegisterForDerivedTypes` covers a family of element records with a non-generic base, such as the
closed types of a generic `Chip<T> : ChipBase`. A registration for exactly one type wins over it.
Unlike WinUI's process-wide `ControlRegistry`, where the first registration wins, a MAUI registry
belongs to the roots you pass it to. Beneath every registry is one process-wide layer,
`ElementHandlerRegistry.RegisterShared` (and `RegisterSharedForDerivedTypes`), which generated wrappers register
themselves in: a registry's own registration for a type wins over it.

The direct renderer switches an element to its Controls version when it uses a setting that only
Controls supports (`.Style()`, `.StyleClass()`, gestures, shadows, clipping, `MaxLines`…), so you
never lose a feature by choosing it. Implicit styles in `App.xaml` (`Styles.xaml` in the template)
apply to Controls views only (Reactor reports it once per type when a direct view meets one). Style
direct views with modifiers or `ElementStyles` (see [Look](#look-theme-values-styles-and-fonts)).

## Elements

Create elements with the factories in `Factories` (`using static Microsoft.UI.Reactor.Maui.Factories;`)
and refine them with modifiers. Elements are immutable records, so `with` works too.

| Group | Factories |
|---|---|
| Text and media | `Label`, `Image`, `BoxView`, `GraphicsView`, `WebView`, `HtmlView`, `ActivityIndicator`, `ProgressBar` |
| Shapes and brushes | `Rectangle`, `Ellipse`, `RoundRectangle`, `Line`, `Polygon`, `Polyline`, `Path2D`; `LinearGradientBrush`, `RadialGradientBrush` |
| Input | `Button`, `ImageButton`, `Entry`, `Editor`, `SearchBar`, `CheckBox`, `Switch`, `Slider`, `Stepper`, `Picker`, `DatePicker`, `TimePicker`, `RadioButton` |
| Formatted text | `Label(Run(…), Hyperlink(…))` |
| Layout | `VStack`, `HStack`, `Grid`, `FlexLayout`, `AbsoluteLayout`, `ScrollView`, `Border`, `ContentView`, `RefreshView`, `SwipeView` |
| Lists | `CollectionView`, `CarouselView` (virtualized; each item is its own tree), `IndicatorView` |
| Pages and navigation | `Page`, `NavigationHost`, `NavigationStack`, `Tabs`, `Flyout`, `Shell` (`TabBar`, `FlyoutItem`, `ShellTab`, `ShellContent`, `ShellMenuItem`) |
| Composition | `Component<T>()`, `Component<T, TProps>(props)`, `Group`, `Empty`, `Memo`, `ErrorBoundary`, `Context.Provide`, `WithStyles` |

Common modifiers: `.Margin()`, `.Padding()`, `.Width()`, `.Height()`, `.Size()`,
`.HorizontalOptions()`, `.VerticalOptions()`, `.Center()`, `.BackgroundColor()`, `.Opacity()`,
`.IsVisible()`, `.IsEnabled()`, `.FontSize()`, `.Bold()`, `.TextColor()`, `.Grid(row, column)`,
`.OnTap()`, `.OnPointerPressed()`, `.OnPan()`, `.OnDragStart()`, `.OnDrop()`, `.AutomationId()`, `.Semantics()`, `.WithKey()`.

```csharp
Grid("auto,*", "*,auto",
    Label("Name").Bold(),
    Entry(name, setName, placeholder: "Your name").Grid(1, 0),
    Button("Save", Save).Grid(1, 1))
```

## State, effects and other hooks

Hooks are called in `Render()`, unconditionally and in the same order every render.

| Hook | Purpose |
|---|---|
| `UseState(initial)` | A value and its setter. Setting an equal value does nothing. |
| `UseReducer(initial)` | A value and an `update(old => new)` function, for updates that depend on the previous value. |
| `UseEffect(effect, deps…)` | Runs after the UI is updated, again when a dependency changes; return a cleanup from the `Func<Action>` overload. |
| `UseMemo`, `UseCallback`, `UseRef` | Cache a computed value, keep a callback identity stable, keep a mutable box across renders. |
| `UseContext(context)` | Read a value provided higher up with `context.Provide(value, child)`. |
| `UseResource(load, deps…)` | Load data asynchronously; returns loading, value or error, and cancels stale loads. |
| `UseNavigation(initial)`, `UseNavigationLifecycle(…)` | Typed navigation, as on WinUI (below). |
| `UseRouteStack(root)` | A plain list of routes in state, for the lower-level `NavigationStack` (below). |
| `UseAppTheme()`, `UseWindowSize()` | The app theme and the window size, re-rendering when they change. In a component class call them on `this`. |
| `UseDialogs()` | Alerts, action sheets and prompts for the component's window (below). |
| `UseSystemBackButton(onBack)` | Handle Android's back key (below). |
| `UseWindowLifecycle(…)` | The window's `Activated`, `Deactivated`, `Stopped`, `Resumed` and `Destroying` (below). |
| `UseElementRef<T>()`, `UseElementFocus()` | A ref to the view an element renders, for focusing, scrolling and other calls from code; a ref plus a `RequestFocus` that waits until the view can take focus (below). |

State setters can be called from any thread; the update is applied on the UI thread, and several
updates in a row render once.

**Inputs are controlled.** An `Entry`, `Slider`, `Switch` and the like always show the value you
pass. Their callback reports what the user did; you decide whether it becomes the new value. If you
don't accept it, the control returns to your value:

```csharp
Entry(code, value => setCode(value.ToUpperInvariant()), placeholder: "Code")
```

**Keys keep identity.** Give list items a stable `.WithKey(id)`. Then a reorder moves the existing
controls, and each item's component state (text typed into its own entry, for example) moves with it.
Once any sibling has a key, an unkeyed one is matched by its position: if it can move, key it too, or
it remounts and loses its state.

## Refs: calling the view from code

`UseElementRef<T>()` returns a ref, the same one every render. Attach it with `.Ref(...)`, then call
the MAUI view through `Current` in an event handler or an effect (the names are WinUI Reactor's):

```csharp
sealed class Search : Component
{
    public override Element Render()
    {
        var (query, setQuery) = UseState("");
        var input = UseElementRef<Entry>();
        var results = UseElementRef<ScrollView>();
        var first = UseElementRef<IView>();

        return VStack(8,
            Entry(query, setQuery, placeholder: "Search").Ref(input),
            HStack(8,
                Button("Clear", () => { setQuery(""); input.Current?.Focus(); }),
                Button("Top", async () =>
                {
                    if (results.Current is { } scroll) await scroll.ScrollToAsync(first, ScrollToPosition.Start, animated: true);
                })),
            ScrollView(VStack(Label("Results").Ref(first), Label($"Matches for '{query}'"))).Ref(results).Height(240));
    }
}
```

- **Lifetime.** `Current` is set when the element mounts, before its effects run, and is `null` once
  it unmounts (children unmount first, so it is already `null` in a parent's cleanup). A ref names one
  element: attached to several, the last one mounted wins. A list cell's tree, and its refs, go away
  when the list clears the cell's item.
- **The type.** `ElementRef<Entry>` is always a Controls `Entry`: with the direct renderer, an element
  whose ref asks for a type its direct view isn't renders as a Controls view. `ElementRef<IView>` (or
  `IEntry`) keeps the direct view, which can still be focused. A ref of the wrong type for its element
  is an error that names both types. A component can't take `.Ref` itself; pass the ref as a prop to
  the view it means. To make a ref outside a render (a test, a field), use `TypedElementRef.Create<T>()`.
- **A ref holds its view.** One kept outside its tree keeps the view alive until the tree unmounts.
  A page MAUI pops or replaces unmounts on its own; call `ReactorPage.Unmount()` only for a page you discard
  without MAUI disconnecting it (one never shown, or one with `HandlerDisconnectPolicy.Manual`).
- **The UI thread.** Read `Current` and call the view on the UI thread.
- **Focus when a view appears.** Android can't focus a view in the first effect of a newly shown
  tree. `UseElementFocus()` returns a ref and a `RequestFocus` that focuses as soon as the view is on
  screen (a Controls view's `Loaded`; for a direct view, its platform view joining a window), from any
  thread. A newer request replaces a pending one, and a request is dropped when the ref stops naming
  the view it waits for:

  ```csharp
  var (field, requestFocus) = UseElementFocus();
  UseEffect(requestFocus, Array.Empty<object>());
  return Entry(name, setName).Ref(field);
  ```
- **Hot reload** keeps a ref while the component's hooks keep their shape; an edit that changes the
  ref's type starts the component's hooks over.
- **Scrolling to an element.** `scroll.ScrollToAsync(ref, position, animated)` works for any view the
  ref names, inside Controls or direct layouts (MAUI's own `ScrollToAsync(Element, …)` is right only
  when every layout between the target and the scroll view is a Controls layout). It returns `true`
  once the scroll finished at the target, and `false` when nothing was requested (the ref is empty, a
  view between the target and the scroll view isn't laid out yet, or the orientation is `Neither`) or
  the scroll wasn't confirmed there (a later request superseded it, the scroll view went away, or the
  scroll ended elsewhere); `false` doesn't mean it didn't move. Call it after layout, from an event or
  a view's `Loaded`. MAUI's own overloads can leave a superseded `await` pending; this one always
  completes, on any `ScrollView`, including one Reactor didn't create, and returns `false` if MAUI's
  dispatch throws or the scroll view's handler is replaced. If the platform never reports the end of
  the scroll (a touch can stop an animation), the task completes once a bound above the platform's
  longest scroll animation has passed (1.5 s on iOS and Mac Catalyst; 1 s times the animator duration
  scale, plus 1 s, on Android): `true` if the scroll view is at the target then, else `false`. The `ScrollView` element renders a `ScrollView` subclass, so an implicit style for it
  needs `ApplyToDerivedTypes`, as for `CollectionView`.

### Web views

`OnNavigating` is asked for each top-level navigation; set `Cancel` to refuse it, before the callback
returns (the platform waits for the answer). iOS, Mac Catalyst, and Android for a link or a declared
`Url`, ask before loading; Android asks `Html`, `Reload`, `GoBack` and `GoForward` only once loading
has started. It isn't exactly once (Android can ask twice), so answer the same way for the same URL.
Subresources and frames aren't asked, so it is a navigation policy, not a security boundary. A
throwing callback refuses the navigation and reaches the error boundaries.

`OnNavigated` reports each completion with its `Result` (`Success`, `Cancel`, `Failure`, `Timeout`),
after the platform callback, so `CanGoBack` is current. A refused navigation never completes with
`Success`: one refused before loading (iOS, Mac Catalyst, an Android link or declared `Url`) reports
no completion and the page stays; one Android refuses late (`Html`, `Reload`, `GoBack`, `GoForward`)
completes with `Cancel`, and what stays on screen is the platform's.

`Url` is the page you request, not the page shown: Reactor loads it when it changes. Keep the
current page in separate state; rendering `OnNavigated`'s URL back into `Url` loads it again.

```csharp
static bool IsDocs(string url) =>
    Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
    && string.Equals(uri.IdnHost, "learn.microsoft.com", StringComparison.OrdinalIgnoreCase);

var (requested, setRequested) = UseState("https://learn.microsoft.com/dotnet/maui");
var (current, setCurrent) = UseState<string?>(null);   // what the view shows; never fed back into Url
var web = UseElementRef<WebView>();
return VStack(
    Button("Back", () => web.Current?.GoBack()),
    (WebView(requested) with
    {
        OnNavigating = e => e.Cancel = !IsDocs(e.Url),
        OnNavigated = e => { if (e.Result == WebNavigationResult.Success) setCurrent(e.Url); },
    }).Ref(web).Height(400));
```

### HybridWebView

`HybridWebView(hybridRoot, defaultFile, onRawMessageReceived)` is MAUI's `HybridWebView` (spec 907 §4.2): web content from the
app package's `hybridRoot` folder (a `MauiAsset`, `wwwroot` by default), starting at `defaultFile`. `onRawMessageReceived`
receives the page's `window.HybridWebView.SendRawMessage(...)` messages after the platform's callback, and only for the
item that owns the view when it runs: a message raised before a recycled cell shows another item reaches neither item.
MAUI loads the root once, so changing `hybridRoot` or `defaultFile` mounts a new view. Call the view
(`SendRawMessage`, `EvaluateJavaScriptAsync`, `InvokeJavaScriptAsync`) through a ref, and set a JavaScript-callable
target once in `.OnMount(v => ((HybridWebView)v).SetInvokeJavaScriptTarget(…))`:

```csharp
var web = UseElementRef<HybridWebView>();
return VStack(
    Button("Ping", () => web.Current?.SendRawMessage("ping")),
    HybridWebView("wwwroot", onRawMessageReceived: message => setLast(message))
        .Ref(web)
        .Height(400));
```

A message sent to a view Reactor removed is dropped without an error, and the ref is released. Removed and shown again,
the page loads from scratch; to keep one page (and its script state) across removals, host your own instance with
`XamlHost(webView)`, which Reactor never disconnects. Like a `WebView`, it has no intrinsic height: size it or give it a
filling slot.

Treat raw messages as untrusted input (the page can send anything), keep the object you give
`SetInvokeJavaScriptTarget` narrow (the page can call every public method on it), and don't load untrusted content into
the hybrid root's origin. In a list with `ReuseItemTrees`, a recycled cell keeps the page and its script state: a
message raised after the cell shows another item comes from the same page, so tag messages with the item they are
about (or key the element by item, which mounts a page per item). On Android the platform raises the message off the UI
thread, so the owner Reactor checks is the one current when the report is posted.

### The caret and selection

`Entry`'s `CursorPosition` and `SelectionLength` move the caret and the selection when their values
change, as WinUI's `SelectionStart` does; the user moves them freely afterwards and nothing is undone.
`OnSelectionChanged(selectedText, cursor, length)` reports the platform's selection once per change,
after the platform callback; a selection you declared isn't reported, a caret a text change (or a
keyboard, password or `MaxLength` change) moved is.

## Navigation

Typed navigation works as on WinUI: `UseNavigation` returns a handle that keeps the history, and
`NavigationHost` shows it as a navigation stack, mapping each route to its page:

```csharp
using Microsoft.UI.Reactor.Navigation;

public abstract record Route
{
    public sealed record Home : Route;
    public sealed record Detail(int Id) : Route;
}

public sealed class App : Component
{
    public override Element Render()
    {
        var nav = UseNavigation<Route>(new Route.Home());
        return NavigationHost(nav, route => route switch
        {
            Route.Detail d => Page($"Item {d.Id}", Label($"Item {d.Id}")),
            _ => Page("Home", Button("Open", () => nav.Navigate(new Route.Detail(1)))),
        });
    }
}
```

`Navigate`, `GoBack`, `Replace`, `Reset`, `PopTo` and `SetState` push and pop pages. A page reads
the handle with `UseNavigation<Route>()`, and `UseNavigationLifecycle(onNavigatingFrom: c => c.Cancel())`
can refuse to be left: the back button, the swipe and the Android back key all go through the
handle, so a refused back keeps the page. A third argument configures the stack, for example its
title as a tab, its modals, or `Animated = false` for every change;
`Navigate(route, new NavigateOptions { Animated = false })` skips the animation of that one push.
This is the recommended navigation API, and the one shared with WinUI.

`UseRouteStack` is the lower level: the navigation stack is a plain list in state. Render it with
`NavigationStack`, and pass `stack.PopTo` so that the back button and back gesture update your
state:

```csharp
public sealed class App : Component
{
    public override Element Render()
    {
        var stack = UseRouteStack("home");
        return NavigationStack(
            stack.Items.Select(route => route == "home"
                ? Page("Home", Button("Details", () => stack.Push("details"))).WithKey(route)
                : Page("Details", Label("Details")).WithKey(route)),
            stack.PopTo);
    }
}
```

Pushing and popping animate as usual. If a pop callback doesn't accept a back navigation, the page
is pushed back. Modals are a second list on the same element:
`NavigationStack(…) with { Modals = […], OnModalDismissed = … }`. `Tabs(selectedIndex, onSelected, pages…)`
and `Flyout(flyout, detail, isPresented, onIsPresentedChanged)` follow the same controlled pattern.

### Flyouts and split mode

On tablets and desktops a flyout can be *split*: shown beside the detail all the time.

```csharp
public sealed class MailApp : Component
{
    public override Element Render()
    {
        var (open, setOpen) = UseState(false);
        return Flyout(
            Page("Folders", VStack(Button("Inbox", () => setOpen(false)))),
            NavigationStack([Page("Inbox", Label("No new mail"))]),
            open, setOpen) with { LayoutBehavior = FlyoutLayoutBehavior.Split };
    }
}
```

While the flyout is split, `IsPresented` is the platform's: Reactor doesn't write it (MAUI refuses
`false` by throwing, and a refused write leaves the property stuck for the page's life), and
`onIsPresentedChanged` doesn't report what MAUI sets itself. When a render or the device leaves split
mode, the declared value applies again. With MAUI 11, an iPad or a Mac splits a flyout whose
behavior is `Split` or `SplitOnPortrait`, in any orientation, and never the others (MAUI reads a
portrait orientation there); an Android tablet splits per orientation; a phone never does. Code
outside Reactor that sets `IsPresented = false` on the page while it is split (through
`Window.Page`, say) still makes MAUI throw.

Whether a flyout is split isn't exposed, deliberately: base split-dependent UI on the device instead
(`DeviceInfo.Idiom`, or the window's size from `UseWindowSize`), and keep the menu reachable either
way.

### Toolbar items

```csharp
Page("Inbox", Label("No new mail")) with
{
    ToolbarItems =
    [
        new ToolbarAction("Compose", compose),
        new ToolbarAction("Settings", openSettings) { Order = ToolbarItemOrder.Secondary },
    ],
}
```

Items appear in their declared order: primary ones in the navigation bar, secondary ones in its
overflow menu. A render that only changes the callbacks keeps the platform's items (each runs the
current callback); a changed text, icon, order or priority rebuilds them. An item a rebuild retired
invokes nothing, even if the platform or your code still holds it.

### Progress bars

`ProgressBar(progress)` renders MAUI's `ProgressBar` (implicit styles apply as usual). On Android,
MAUI 11 leaves a cleared `ProgressColor` drawn
(it sets a tint and clears a filter); Reactor completes the clear on its own progress bars, so they
return to the theme's color. A MAUI `ProgressBar` you create yourself keeps MAUI's behavior.

### Shell

`Shell` builds MAUI's Shell from elements. The app holds the selected tab as state, and each tab with
a `NavigationHost` keeps its own stack in its handle:

```csharp
public abstract record HomeRoute
{
    public sealed record List : HomeRoute;
    public sealed record Detail(int Id) : HomeRoute;
}

public sealed class App : Component
{
    public override Element Render()
    {
        var (tab, setTab) = UseState("home");
        var homeNav = UseNavigation<HomeRoute>(new HomeRoute.List());
        return Shell(tab, setTab,
            TabBar(
                ShellTab("home", "Home", NavigationHost(homeNav, route => route switch
                {
                    HomeRoute.Detail d => Page($"Item {d.Id}", Label($"Item {d.Id}")),
                    _ => Page("Home", Button("Open", () => homeNav.Navigate(new HomeRoute.Detail(1)))),
                })),
                ShellTab("settings", "Settings", Page("Settings", Label("Settings")))))
            .FlyoutBehavior(FlyoutBehavior.Disabled);
    }
}
```

- **Items.** `TabBar(tabs…)`, `FlyoutItem(title, tabs…)` (with `.Icon(…)`) and
  `ShellMenuItem(text, onClick)`. A `ShellTab(key, title, content, icon)` holds a page or a
  `NavigationHost`; `ShellTab(key, title, ShellContent(key, title, page, icon)…)` has top tabs, each
  holding a page. Icons are optional, and a null tab or top tab is skipped, so one can be
  conditional (`isAdmin ? ShellTab(…) : null`). Tab and top-tab keys name the selection and are
  unique across the Shell (a duplicate throws).
- **Selection.** `Shell(selected, onSelectedChanged, …)` shows the tab or top tab whose key is
  `selected`. A user's switch is reported to `onSelectedChanged` once Shell shows it; if the app doesn't
  take it, the declared tab is shown again. A key that matches nothing shows the first tab and reports
  it once.
- **Stacks.** A `NavigationHost` in a tab renders the tab's own stack (the root is the tab's page).
  The back button, the iOS swipe and the Android back key run the guards before any page moves, so
  a refused back moves nothing; an app navigation made during the user's back waits until it
  finishes, and so does a page change while one of the tab's modals is shown. A tab keeps its stack
  while another is shown. The host's third argument sets its modals and `Animated` here; the tab's
  title and icon come from `ShellTab`, the bar colors from the Shell (an `AutomationId` there is ignored too: set it on
  the `Shell`; each is logged once). A route page can't have a modal
  `PresentationMode`: show it through the host's `Modals`.
- **Routes with results.** A deep link is the selected tab plus the routes for that tab's handle
  (`SetState`); Reactor never navigates Shell by URI. For a back with a result (`..?refresh=true`),
  put the result in app state or a context the destination reads, then `GoBack()`: the destination
  stays mounted. (A result in the destination's route, through `PopTo` and `Replace`, remounts it.)
- **Shell properties.** `.FlyoutBehavior(…)`, `.FlyoutIsPresented(isPresented, onChanged)`,
  `.FlyoutHeader(…)`, `.FlyoutFooter(…)`, `.FlyoutContent(…)` (elements, updated in place) and the
  appearance colors (`with { TabBarBackgroundColor = … }`).
- **The flyout's presentation follows the behavior.** `FlyoutIsPresented` is yours only while the
  Shell's effective behavior is `Flyout`. MAUI takes the nearest behavior set on the current page,
  its content, its section or its item, then the root's (`.FlyoutBehavior(…)`), then the item's
  default (a `FlyoutItem` has a flyout, a `TabBar` has none). Under `Locked` the pane is shown and under `Disabled` it is hidden, on
  iOS, Mac Catalyst and Android alike: MAUI forces the presentation again at every page change, so
  Reactor writes nothing then and reports nothing. Changing the behavior or the selection never
  reports MAUI's resulting open or close as the user's; once the flyout is a flyout again, your
  declaration is applied. (MAUI itself differs per platform here: iOS and Mac Catalyst show a locked
  pane whatever the property says, Android follows the property, and Android's drawer opens only if
  it was created before; Reactor evens these out.)
- **Page properties in a Shell.** `.NavBarIsVisible(…)`, `.TabBarIsVisible(…)`, `.TitleView(element)`,
  and `with { SearchHandler = …, PresentationMode = …, BackButtonBehavior = new ShellBackButton(…) }`.
- **A page's or view's `AutomationId`** (`with { AutomationId = … }` on a page or a page-like root, `Tabs`, `NavigationStack`, `Flyout` or `Shell`,
  `.AutomationId(…)` on a view; as in plain MAUI, a `Shell`'s id reaches no native view on Windows and Android) is set once, when it mounts: MAUI doesn't allow changing it. A later change is ignored and
  logged once per page or view as a Reactor warning; to use a new id, give it a new key so it mounts
  again.
- With `using static Microsoft.UI.Reactor.Maui.Factories;`, `Shell` names the factory; write
  `Microsoft.Maui.Controls.Shell` for MAUI's type.

## Dialogs

`UseDialogs()` returns MAUI's page dialogs for the component's window. The object is stable, so a
handler can await it:

```csharp
public sealed class DeleteButton : Component<Action>
{
    public override Element Render()
    {
        var dialogs = UseDialogs();
        return Button("Delete", async () =>
        {
            if (await dialogs.Alert("Delete?", "This can't be undone.", "Delete", "Cancel")) Props();
        });
    }
}
```

`Alert(title, message, close)` has one button; `ActionSheet(title, cancel, destruction, buttons…)`
returns the button chosen; `Prompt(title, message, …)` returns the text, or `null` when cancelled.
The same dialogs are elements, for a dialog that follows state, as WinUI's `ContentDialog` does:

```csharp
public sealed class Rename : Component<Action<string>>
{
    public override Element Render()
    {
        var (renaming, setRenaming) = UseState(false);
        return VStack(
            Button("Rename", () => setRenaming(true)),
            Prompt("Rename", "New name") with
            {
                IsOpen = renaming,
                InitialValue = "Untitled",
                OnClosed = name =>
                {
                    setRenaming(false);
                    if (name is not null) Props(name);
                },
            });
    }
}
```

A window shows one dialog at a time, in the order they were requested, on its top modal or else its
page; the next waits until the previous one has left the screen, and while a navigation runs. The
awaited dialogs never throw, so an `async` handler like the one above is safe: a dialog the user
can't answer (its window was destroyed, or it couldn't be shown) completes with the cancel answer,
`false` or `null`. One that couldn't be shown is also logged and reported to the component's
`ErrorBoundary`, if it has one. An element's answer reaches `OnClosed` once, and only if the element
is still open: closing, re-opening or unmounting it first drops that answer (a dialog already on
screen stays until the user answers it; MAUI can't close one from code). The answer goes to the
`OnClosed` of the render whose title and buttons the user saw, so a dialog showing "Delete A?" never
runs a later render's callback for B.

## The back key

`UseSystemBackButton(onBack)` handles Android's back key and the back button in a Windows window's title bar: return
`true` when you handled it.

```csharp
public sealed class Editor : Component<Action>
{
    public override Element Render()
    {
        var (dirty, setDirty) = UseState(true);
        var dialogs = UseDialogs();
        UseSystemBackButton(() =>
        {
            if (!dirty) return false;
            _ = Discard();
            return true;
        });
        return Page("Editor", Entry("draft", _ => setDirty(true)));

        async Task Discard()
        {
            if (await dialogs.Alert("Discard changes?", null, "Discard", "Keep")) Props();
        }
    }
}
```

Only the page on screen is asked (not the pages below it, nor other tabs), along with components
above every page: the deepest first. When no handler takes the back, it goes on to the
`NavigationHost` or Shell (a guarded back), then to Android. `UseSystemBackButton(nav)` is WinUI's
shape: the key goes back in `nav` whenever `nav.CanGoBack`, even if a guard refuses. On Windows the
handlers are asked when the title bar's back button is clicked, once per click; when none handles it,
the stack goes back. MAUI shows that button only where a stack can go back, so a root page or a
modal has none and there is no back to ask for there (spec 908). iOS has no back key, and its back button and swipe go through the
stack's guards. While a handler is registered, Android doesn't show its "back to home" preview
animation at the root, because Reactor takes the key first; without one, a `Page` or `Tabs` root
keeps it.

## Window lifecycle

`UseWindowLifecycle(onActivated, onDeactivated, onStopped, onResumed, onDestroying)` subscribes to
MAUI's window events while the component is mounted, for example to save work:

```csharp
public sealed class Autosave : Component<Action>
{
    public override Element Render()
    {
        var save = Props;
        UseWindowLifecycle(onStopped: save, onDestroying: save);
        return Label("Editing");
    }
}
```

A `ReactorWindow` calls `onDestroying` before it unmounts its tree. An error thrown there skips the
error boundaries (the tree is about to go): it reaches the window's `UnhandledException` once the
tree has been unmounted.

`PageElement.ModalPresentationStyle` sets how iOS presents a page shown as a modal. Import the enum
with an alias; importing the whole `iOSSpecific` namespace brings its own `Page`, `Entry` and others,
which clash with MAUI's:

```csharp
using UIModalPresentationStyle = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UIModalPresentationStyle;

NavigationStack([Page("Notes", list)]) with
{
    Modals = editing ? [Page("Edit", editor) with { ModalPresentationStyle = UIModalPresentationStyle.PageSheet }] : [],
}
```

It isn't applied on Mac Catalyst, where MAUI can't dismiss a sheet; modals stay full screen there.

## Window properties, more windows and the title bar

WinUI's shapes (spec 908 §5):

```csharp
// The app's first window, from CreateWindow, then its properties:
var window = new ReactorWindow(Component<App>(), activationState);
window.Update(new WindowSpec { Title = "Notes", Width = 900, Height = 640, MinWidth = 480, MinHeight = 360 });

// Another window, with its own tree (and, optionally, its own registry):
var inspector = ReactorApp.OpenWindow(
    new WindowSpec { Title = "Inspector", Width = 420, Height = 600, StartPosition = WindowStartPosition.Manual, ManualPosition = (40, 40) },
    () => new Inspector());
inspector.Close();

// A title bar, anywhere in a window's tree:
VStack(
    TitleBar("Notes").Subtitle(file.Name).Icon("app.png")
        .Content(SearchBar(query, setQuery))
        .RightHeader(Button("Share", share)),
    editor);
```

- **`WindowSpec`**: `Title`, `Width` and `Height` (the window's outer size), `MinWidth`, `MinHeight`, `MaxWidth`,
  `MaxHeight`, `StartPosition` and `ManualPosition`, all in device-independent units, on Windows above 100% scaling
  too. As WinUI's, `ManualPosition` is set exactly when `StartPosition` is `Manual`, so one spelling works on both
  renderers (`Default` and `Manual` are the positions MAUI's window can honour). `null` means not declared: MAUI's
  default comes back (a removed minimum frees the window). `Update` writes only what changed, lowered minimums and
  raised maximums before the size and tightened ones after it, so a bound never clamps the new size. `UseWindowSize`
  reports the user's resize (a size; a move isn't reported), and neither a resize nor a move is undone. Verified on
  Windows. Mac Catalyst's MAUI window takes the size, minimum and maximum, not the position, but Reactor's device suites
  don't verify it there yet; iOS and Android ignore them.
- **More windows**: `ReactorApp.OpenWindow(spec, () => component)` or `(spec, ctx => element)` opens a window with its
  own tree, `ReactorApp.Windows` lists the open ones, `Close()` unmounts its tree (every effect cleaned up once) and
  `Activate()` brings it to the front. A window renders with the registry it is given (`OpenWindow(spec, root,
  DirectHandlers.CreateRegistry())` for the direct renderer), or Controls' without one; it never takes another window's.
  Verified on Windows. Mac Catalyst and an iPad with multiple windows (the app's `Info.plist` must declare
  `UIApplicationSupportsMultipleScenes`) take MAUI's path, not yet verified by Reactor's device suites; elsewhere
  `OpenWindow` throws `PlatformNotSupportedException`.
- **`TitleBar(...)`** renders nothing in place: its bar becomes its window's `Window.TitleBar`, which MAUI shows on
  Windows, and follows its page to another window. `Content`, `LeftHeader` and `RightHeader` are Reactor subtrees, and
  their buttons stay clickable in the caption. One per window: a second waits, with one diagnostic, and shows when the
  first goes. Removing it clears the window's slot (only if it still holds it) and takes out the caption's clickable
  regions Reactor's bar caused, leaving every other region; MAUI's install drops regions set before it, and they aren't
  brought back. WinUI's back button, pane toggle, height option, drag-region refresh and theme aren't on it: MAUI's
  `TitleBar` has none of them. Nor are WinUI's `NoIcon()`, the window icon a bar without `.Icon(...)` inherits, or an
  element's `IsDragRegion`. `.Icon(string)` reads its string as `Image(string)` does (an `http`/`https` URI or a file),
  and `.Icon(null)` shows none.

## Hosting

- `ReactorWindow(root, activationState, registry)`: the whole window is Reactor. The root can render a page
  (`NavigationStack`, `Tabs`, `Flyout`, `Page`) or a plain view. With `CreateWindow`'s activation state the tree
  mounts at once with MAUI's window scope; without it, when MAUI connects the window.
- `ReactorPage(root, registry, services)`: a `ContentPage` with Reactor content, for an existing app. It
  works as a Shell route through `ReactorPage.Template(() => Component<Settings>())`, or pushed onto a
  XAML navigation stack. It mounts once it has services (its window's, unless you pass them), unmounts when MAUI
  disconnects it (a pop, a replaced window page; never when it's only covered) and remounts fresh if it comes back.
  Set `HandlerDisconnectPolicy.Manual` on a page that must keep its tree across a pop.
- `ReactorView`: Reactor inside a XAML page or layout, a `ContentView` with the same lifecycle. From XAML, set
  `ComponentType` and `Props`; it activates at its first handler connection, and the component gets `Props` before
  its first render. `Props` is bindable; `ComponentType` is a plain property (as on WinUI), so a component named only in
  XAML keeps its constructor in a trimmed or NativeAOT app.

```xml
<reactor:ReactorView ComponentType="{x:Type local:Counter}" Props="{Binding CounterProps}" />
```

All three raise `UnhandledException` for errors that no `ErrorBoundary` caught. By then the tree has been
unmounted.

### Services

`UseService<T>()` resolves a service once per component from the window's services (MAUI's window scope), and
`UseOptionalService<T>()` returns `default` when it isn't registered. Hosts provide a `ServiceScope`
(`ReactorServices.Scope`); a tree with none throws, naming the fixes, rather than falling back to the app's root
provider. `ReactorServices.Default` is an explicit process-wide fallback (tests, a one-window app).

```csharp
public sealed class Orders : Component
{
    public override Element Render()
    {
        var store = UseService<OrderStore>();
        return CollectionView(store.Orders, o => o.Id, o => Label(o.Title));
    }
}
```

### MAUI views inside a tree

`XamlHost` hosts any MAUI view, on both registries (WinUI's name and shape). The factory runs once per mount; the
updater after creation and on every render, as on WinUI. The typed form's update runs only when its props change.

```csharp
XamlHost(() => new GraphicsView { Drawable = chart }, v => ((GraphicsView)v).Invalidate()).Height(200)

// Typed props, and the current owner's props in a native event:
public sealed record QuantityProps(double Value, Action<double> OnChange);

XamlHost(new QuantityProps(quantity, setQuantity),
    ctx => { var s = new Stepper(); s.ValueChanged += (_, e) => ctx.Props?.OnChange(e.NewValue); return s; },
    (s, p) => s.Value = p.Value)
```

Reactor owns a factory's view and disconnects it at unmount. `XamlHost(view)` hosts the app's own instance, and
`.Retain()` makes a factory's view the app's: Reactor then detaches it but never releases it, and MAUI's
disconnect walks skip it while Reactor hosts it. Give a view without an intrinsic size (a web view, a canvas) a
size or a filling slot, and put third-party content under an `ErrorBoundary`. For work that runs after a native
event (an `await`, a timer), take `ctx.Capture()` in the handler and call `TryGetProps` when it runs: it is false
once a recycled cell shows another item, so the old item's event reaches neither item.

`.OnMount(view => …)` runs once per native view, after the modifiers, and `.OnUnmount(view => …)` once when the view
leaves Reactor. Like `.Set`, they make an element a Controls view on the direct registry.

### Behaviors

`.Behavior(create, update, key)` attaches a MAUI behavior (the toolkit's or your own) to a view, and
`Page(...).Behavior(...)` to a page (spec 907 §4.1). Don't add behaviors in `.Set`, which runs after every render and
would add one each time.

```csharp
Image("icon.png")
    .Behavior(() => new IconTintColorBehavior(), b => b.TintColor = tint)

Entry(text, setText)
    .Behavior(() => new TextValidationBehavior { RegexPattern = "^#(?:[0-9a-fA-F]{3}){1,2}$", InvalidStyle = invalid },
        key: "hex")
```

- `create` runs once per native view; `update` runs after it (before the behavior is attached) and on every render,
  so it can read anything (as `XamlHost`'s updater). A behavior is never recreated by a render.
- Without a `key`, a behavior's identity is its type and its place among the element's unkeyed behaviors of that type.
  Inserting a second one of a type before an existing one shifts the places: the existing instance (with whatever it
  set up when it was created) now serves the inserted declaration, and the original declaration gets a new instance.
  Key behaviors whose position can change.
- When the view leaves Reactor, each of its Reactor behaviors is removed from `Behaviors` (its `OnDetachingFrom` runs)
  after `.OnUnmount` and before the view is released. MAUI alone never detaches a plain `Behavior`; a `PlatformBehavior`
  also detaches at `Unloaded`. Behaviors you add yourself (in `.OnMount`, or a control's own) are never touched.
- A behavior added by a later render attaches at once, a `PlatformBehavior` with its platform view.
- In a list with `ReuseItemTrees`, a cell's view keeps its behaviors across items and `update` runs with each item's
  values. On Android a `PlatformBehavior` still detaches and attaches again as the list recycles the view (MAUI's
  `Loaded`/`Unloaded`).
- `.Behavior` makes the element a Controls view on the direct registry.
- **A property both Reactor and a behavior write is a collision.** Reactor writes a declared property as a local value,
  so a behavior that changes the view's `Style` (`TextValidationBehavior`'s `InvalidStyle`) can't override it: its
  style shows only for properties you leave undeclared (declare `TextColor` and the invalid style's color never
  shows). A behavior that writes a local value itself keeps it until the declaration next changes. Leave such
  properties undeclared, or show the state from Reactor (read `IsValid` in `update`).
- Page behaviors: `EventToCommandBehavior` on a page (`Appearing`, `NavigatedTo`) maps to Reactor's page lifecycle
  (`OnAppearing`, `UseNavigationLifecycle`); on views it works as is. The toolkit's `StatusBarBehavior` (iOS and Android
  only) doesn't restore the status bar when removed, and shows nothing on Android 15+'s edge-to-edge.

### Toast and Snackbar

CommunityToolkit.Maui's `Toast` and `Snackbar` need no Reactor API: call `Toast.Make(…).Show()` or
`Snackbar.Make(…).Show()` from an event handler or an effect. Anchor a Snackbar to a Reactor view through a ref:

```csharp
var anchor = UseElementRef<IView>();
return VStack(
    Label("Saved").Ref(anchor),
    Button("Undo", () => Snackbar.Make("Deleted", undo, "Undo", TimeSpan.FromSeconds(5), anchor: anchor.Current).Show()));
```

A Snackbar outlives its anchor: if the anchor unmounts while it shows, it stays (no longer beside it on iOS and Mac
Catalyst) until its duration ends or you call `Dismiss()`, so dismiss it when its anchor goes.

On Windows the toolkit's Toast and Snackbar are Windows App SDK app notifications and opt-in:
`UseMauiCommunityToolkit(o => o.SetShouldEnableSnackbarOnWindows(true))`, plus the toolkit's `Package.appxmanifest`
setup for a packaged app; without the opt-in `Make` and `Show` throw. In an unpackaged app (Reactor's Windows test app)
`Show` still throws inside the toolkit (an `ArgumentNullException` from its notification listing), whether or not the app
registers for app notifications (measured); a packaged app is unmeasured (spec 907 §4.7).

### BlazorWebView

A `BlazorWebView` goes through `XamlHost`; there's no element for it. The app is a Razor SDK project (as MAUI's Blazor
template is: BlazorWebView's build needs the static web assets SDK) with `builder.Services.AddMauiBlazorWebView()`, and
its `HostPage` lives under `wwwroot`.

```csharp
XamlHost(() => new BlazorWebView
{
    HostPage = "wwwroot/index.html",
    RootComponents = { new RootComponent { Selector = "#app", ComponentType = typeof(Main) } },
}).Grid(1, 0)
```

- The components get their scoped services from the web view's own scope (not the window's), and singletons from the
  app's container. Share state with the Reactor side through a singleton both resolve (`UseService<T>()` and `[Inject]`).
- `RootComponent.Parameters` are read when the web view starts: changing them later has no effect until it starts again.
- Reactor disconnects the hosted view at unmount, which disposes the components; shown again, they start over. To keep a
  component's state across removals, host your own instance with `XamlHost(blazorWebView)`.

### Third-party controls: generated wrappers

For a control you use often (Syncfusion's, the toolkit's, SkiaSharp's, Maps), generate a first-class element instead of
hosting it with `XamlHost`. The package ships the wrapper generator (spec 907 §5): declare a partial record with the
control's type, and the build adds its properties, `On{Event}` callbacks, a factory named after the control, and a
handler that registers itself on both registries the first time the element type is used.

```csharp
using Microsoft.Maui.Devices.Sensors;
using Microsoft.UI.Reactor.Wrappers;
using Syncfusion.Maui.Toolkit.Charts;
using ChartType = Syncfusion.Maui.Toolkit.Charts.SfCircularChart;
using MapControl = Microsoft.Maui.Controls.Maps.Map;
using PinType = Microsoft.Maui.Controls.Maps.Pin;
using SegmentedType = Syncfusion.Maui.Toolkit.SegmentedControl.SfSegmentedControl;

[GenerateReactorWrapper(typeof(SegmentedType))]
[WrapControlled(nameof(SegmentedType.SelectedIndex), ChangedEvent = nameof(SegmentedType.SelectionChanged), Arg = "NewIndex")]
[WrapAfterParent(nameof(SegmentedType.ItemsSource))]
[WrapAfterParent(nameof(SegmentedType.SelectedIndex), After = nameof(SegmentedType.ItemsSource))]
public partial record SegmentedElement;

[GenerateReactorWrapper(typeof(ChartType))]
[WrapCollection(nameof(ChartType.Series))]
public partial record CircularChartElement;

[GenerateReactorObject(typeof(DoughnutSeries))]
public partial record DoughnutSeriesElement;

// MAUI's Map clears a moved pin's Parent on ObservableCollection.Move: reorder its pins by RemoveAt + Insert.
[GenerateReactorWrapper(typeof(MapControl))]
[WrapCollection(nameof(MapControl.Pins), Move = false)]
public partial record MapViewElement;

[GenerateReactorObject(typeof(PinType))]
public partial record PinElement;

// In a component:
SegmentedElement.SfSegmentedControl(itemsSource: segments, selectedIndex: index, onSelectedIndexChanged: i => setIndex(i ?? 0))

CircularChartElement.SfCircularChart(series: [
    DoughnutSeriesElement.DoughnutSeries(itemsSource: data, xBindingPath: "Name", yBindingPath: "Value") with { Key = "sales" },
]).Height(200)

MapViewElement.Map(pins: [
    PinElement.Pin(label: "Amsterdam", location: new Location(52.37, 4.89)).Ref(amsterdam) with { Key = "ams" },
]).Height(240)
```

- **What is surfaced.** Every bindable property declared below MAUI's `View`, `Layout`, `ContentView` and `TemplatedView`
  (the shared modifiers cover MAUI's own), the vendor base's included; `InheritanceCutoff = typeof(SfView)` stops at a
  vendor base. A property that is `null` in the element leaves the control's default. CLR-only properties are surfaced
  only with `[WrapOneWay("P")]` (written when it changes) or `[WrapInitial("P")]` (written at mount); `Include`,
  `Exclude` and `AutoDiscover` work as on WinUI. `EventHandler` and `EventHandler<T>` events become `On{Event}` callbacks
  (`[WrapEvent("E", Arg = "P")]` passes one of the arguments' properties instead). Handlers live as long as the
  control, so events raised through a `WeakEventManager` (the toolkit's `Expander.ExpandedChanged`) keep arriving.
- **Slots, by declared type.** A `View`-typed property (`SfTextInputLayout.Content`, `SfShimmer.CustomView`) takes one
  element, mounted as Controls views all the way down (controls walk such a view's children as Views), so an `Entry`
  there is the `Entry` itself on the direct registry too (the layout follows its text). An `IView`-typed one (the
  toolkit's `Expander.Header`) takes whatever the child renders; a direct view goes in through a Controls host view, as
  in Reactor's own Controls-only containers. A slot you leave empty keeps the control's own content.
- **Collections.** `[WrapCollection("Series")]` makes an existing collection of the control (a chart's `Series`, a map's
  `Pins`) a list of child elements. The collection is never replaced: a render inserts, removes and moves items in it
  (keyed children by key, the rest by position), and only the items Reactor put there: items the control or the app
  added stay where they are. `Move = false` reorders by `RemoveAt` and `Insert` instead of `ObservableCollection.Move`,
  for a collection whose owner mishandles a move (MAUI's `Map.Pins` loses a moved pin's `Parent`). When the control is
  removed, its items leave the collection once MAUI has disconnected it. Its items are usually non-visual:
  `[GenerateReactorObject(typeof(T))]` wraps a `BindableObject` that isn't a view (a series, a pin) as an
  `ObjectElement`, which can only be a child of such a collection; `.Ref(pinRef)` gives you the object, as a view's ref
  does.
- **Controlled values.** Third-party controls don't follow WinUI's `{P}`/`{P}Changed` naming, so a value the user changes
  is annotated: `[WrapControlled("SelectedIndex", ChangedEvent = "SelectionChanged", Arg = "NewIndex")]`. Reactor's own
  writes are never reported, whether the control raises the event inside the write (Android) or after it (iOS); the
  user's changes are, each time (choosing a value Reactor wrote before included), even when several of Reactor's writes
  are still waiting for their late events, and on a control that never raises the event for a write at all. A `null`
  value leaves the selection to the control.
- **Writes that need a parent.** `[WrapAfterParent("ItemsSource")]` holds a member's first write until the control has a
  parent (Syncfusion's segmented control throws on Android otherwise), and `After` orders the deferred writes.
- **Templates** (`DataTemplate` members) are left out unless `[WrapTemplate("ItemTemplate")]` asks for them; the element
  then takes a render function of the item. Each templated view is a child tree of the element: contexts and services
  above it apply, an exception reaches the error boundary above it, and the trees unmount with it; a view the control
  binds to another item renders it on the same tree. Pass a cached (static) function: a new one replaces the template,
  ending the old template's trees.
  **Limit (iOS and Mac Catalyst):** a `[WrapTemplate]` on a control derived from MAUI's `ItemsView` (a `CollectionView`
  or `CarouselView` subclass) isn't covered by Reactor's mitigation of MAUI's `TemplatedCell2` defect, neither while
  mounted (the list's realized cells aren't held) nor at teardown (the content isn't taken out of its cells first), so
  such a list can meet the defect: an exception in the layout of a released cell, which hangs a Mac Catalyst app. No
  validated wrapper does this. Wrapper content inside Reactor's own lists (`CollectionView`, `CarouselView`) is covered:
  the list's cell is the boundary.
- An attribute on the record names things in the record's scope, where the factory is named after the control and each
  surfaced property is a member: in `nameof(...)`, name the control through an alias (`using SegmentedType = …;`) or a
  fully qualified name, and pick an alias no surfaced property shares (`Map` has a `MapType` property, hence
  `MapControl`).
- The generated code uses no reflection, so wrappers work in trimmed and NativeAOT apps. A view without an intrinsic
  size (`SKCanvasView`, `Map`) needs a size, as with `XamlHost`.
- **Maps.** On Android a `Map` needs a Google Maps API key: without one the app crashes in the Maps SDK, so the generated
  `Map` wrapper is unverified there (PENDING-MANUAL). On Windows, removing a pin from a map that is shown crashes the app
  (a .NET MAUI defect): Reactor removes a removed map's pins only after MAUI disconnected it, but a render that removes
  pins from a shown map meets the crash there.
- No per-member fluent modifiers are generated for MAUI targets (WinUI's `{Element}Extensions`): set members through
  the factory or `with`; the shared modifiers (`.Height`, `.Margin`, …) apply.
- Diagnostics: REACTORGEN001 (not a supported target), REACTORGEN030 (info: a source-declared property that binds two-way
  by default and has no `[WrapControlled]`), REACTORGEN031 (an `After` naming a member that isn't deferred),
  REACTORGEN032 (an annotation or argument with no effect, such as a WinUI-only one on a MAUI control), REACTORGEN033
  (error: an annotation naming a property, event or argument that doesn't exist or can't be surfaced so; the message
  names the part), REACTORGEN034 (a MAUI-only annotation on a WinUI control).

## Lists

```csharp
CollectionView(contacts, c => c.Id.ToString(), c =>
    HStack(12, Label(c.Name).Bold(), Label(c.Role)))
    with
{
    SelectionMode = SelectionMode.Single,
    SelectedKey = selectedId,
    OnSelectionChanged = keys => setSelectedId(keys.FirstOrDefault()),
    RemainingItemsThreshold = 5,
    OnRemainingItemsThresholdReached = LoadMore,
}
```

Each item renders its own component tree; the list only creates trees for the items on screen.
Items are matched by key across updates, and selection is controlled: a tap is reported, and the
list shows what the app declares (a refused tap is undone). Multiple selection compares the keys
as a set. On iOS and Mac Catalyst, Reactor also checks the native selection after MAUI's deferred
batch updates and repairs it, without reporting anything.

**Cells on iOS and Mac Catalyst.** MAUI's list cells can't be re-created from their native object
once their managed object is collected. So a list keeps every cell the platform created for it,
with its item's tree, until the list unmounts, including cells the platform discarded while
scrolling or after a layout change. That count grows with relayout churn (flips, rotations,
resizes), not with the number of items. At the unmount the list takes each cell's content out of its
cell. A plain MAUI `CollectionView` whose template hosts a Reactor view isn't covered by this until
MAUI's cells get a handle constructor (pending upstream).

**Drawing the selection.** Give the template the item's `ItemState` to draw a selected item
yourself, instead of MAUI's `Selected` visual state. `IsSelected` is the declared selection
(`None` selects nothing, `Single` compares `SelectedKey`, `Multiple` looks in `SelectedKeys`), so a
refused tap never renders selected, and a recycled cell renders its new item's state. This overload
turns off the platform's own highlight (`ShowsSelectionHighlight = false`):

```csharp
CollectionView(products, p => p.Id, (p, state) =>
    Border(Label(p.Name).Padding(12))
        .Stroke(state.IsSelected ? Colors.White : Colors.Gray, state.IsSelected ? 2 : 1)
        .CornerRadius(8))
    with
{
    Arrangement = ItemsArrangement.VerticalGrid,
    Span = 2,
    ItemSpacing = 12,
    SelectionMode = SelectionMode.Single,
    SelectedKey = selected,
    OnSelectionChanged = keys => setSelected(keys.FirstOrDefault()),
    Header = Label("Menu").FontSize(24),
    EmptyView = Label("Nothing on the menu today"),
}
```

**Groups.** The grouped overload takes the groups, their keys and items, and optional header and
footer templates. Item keys are unique across the whole list. An item that moves to another group
is removed from one and inserted in the other; its component state survives only if MAUI rebinds
the same cell to it directly.

```csharp
CollectionView(teams, t => t.Name, t => t.Members, m => m.Id,
    m => Label(m.Name),
    groupHeader: t => Label(t.Name).Bold(),
    groupFooter: t => Label($"{t.Members.Count} members"))
```

**Errors in templates.** The item, group header and group footer templates run when the platform
shows a cell. An exception they throw goes to the `ErrorBoundary` above the list, like an exception
in the cell's own components, rather than into the platform.

**Scrolling from code.** Through a ref, MAUI's `ScrollTo(index, …)` works as is. To scroll to an
item by key, in any group, use `ScrollToKey` (MAUI's `ScrollTo(item, …)` can't take your item,
because the list holds its own boxes): `list.Current?.ScrollToKey(specialId)`.

## Carousels

```csharp
var (page, setPage) = UseState(0);
return VStack(8,
    CarouselView(photos, p => p.Id, (p, state) =>
        Label(p.Title).FontSize(state.IsCurrent ? 24 : 18), page, setPage)
        with { PeekAreaInsets = new Thickness(40, 0), ItemSpacing = 8 },
    IndicatorView(photos.Count, page, setPage));
```

The position is controlled, and the platform's resting item is the truth. Nothing is written or
reported while the user moves the carousel, whatever renders meanwhile. Once it rests on another
item, that index is reported, once; refuse it and the carousel scrolls back. A declared change
scrolls there once the carousel rests (animated unless `IsScrollAnimated = false`). An items or layout
change (`Loop`, `PeekAreaInsets`, `ItemSpacing`) also waits for rest, then jumps to the declared item
behind MAUI's own update, so re-declare the index the app wants to show. `ItemState.IsCurrent` is
the declared position, so the current item renders the app's choice, not the finger's.

Swipes, `ScrollTo` through a ref, and accessibility scrolls are all reported the same way. One
limitation: in the moment between an items change and MAUI finishing it, a jump without motion
(a screen reader's scroll-to-visible) can't be told from MAUI's own correction, and is overwritten.
A drag or a ref's `ScrollTo` in that moment is reported. Don't read the position back from MAUI's
`Position` property: MAUI doesn't keep it current (Android's `ScrollTo(item)` doesn't update it);
the callback reports the item that shows.

`IndicatorView(count, position, onPositionChanged)` is a controlled value of its own: link it to a
carousel through app state, as above. Its position is clamped to the count. `IndicatorTemplate`
isn't supported; to draw custom indicators, render a row of elements from the count and position.

Also worth knowing:

- **`Loop` defaults to `false`**, unlike MAUI's `CarouselView` (where it's `true`).
- **Horizontal only**: vertical carousels aren't supported.
- **A ref's `ScrollTo` on iOS and Mac Catalyst** does nothing when the carousel has an `ItemSpacing`
  and no `PeekAreaInsets` (MAUI's own behavior). Declare the position instead: Reactor scrolls the
  carousel itself.
- **VoiceOver's page swipe** (three fingers) doesn't move MAUI's carousel on iOS; moving to a
  neighbor that peeks does, and is reported like a swipe.
- **Windows** renders the carousel with Reactor's own Windows handler, which the guarantees above rest on. `UseReactor()`
  (or `UseReactorDirectViews()`) registers it; without it, Reactor gives the carousel that handler as its parent's handler
  is created. Should that ever not happen (a handler already given to the carousel by other code), the position is
  written at mount only and an error naming `UseReactor()` goes to the trace listeners (the debugger's output). Call
  `UseReactor()` anyway: the menu bar and the keyboard order need it. On Windows:
  - A mouse wheel notch moves less than half a page, and the carousel aligns back to its item, as plain MAUI's wheel
    doesn't page either. Several notches at once past half a page move to the next item, reported like a swipe.
  - The item is the carousel's width minus both peeks **and the spacing** (MAUI's Windows layout includes the spacing in
    the page), where iOS and Android give it the width minus both peeks.
  - Changing `Loop` or `ItemSpacing`, or `PeekAreaInsets` on a looping carousel, remounts the carousel (MAUI's Windows
    carousel applies them only when it creates its list, and only then centres a looping list): the new one is hidden
    for a few frames, then shows the declared item; nothing is reported. A remount is a new carousel: the item
    components' state is reset, focus inside the carousel is lost, a gesture in progress ends, and one-off changes the
    app made to the old MAUI view through its ref, and event handlers attached to it outside the declaration, aren't on
    the new one (the declaration, `.Set(...)` included, is applied to the new view as at any mount). A
    layout that changes the spacing at each size breakpoint remounts at each. A peek change on a carousel that doesn't
    loop rebuilds MAUI's list, and a carousel taken out of the visual tree and back (a page left and returned to) can
    load at its first item: either way it is hidden for a few frames while it is placed on the declared item again
    (nothing is reported), and a ref command made meanwhile runs once it is shown.
  - A ref's `ScrollTo(index)` on a looping carousel is served by Reactor and keeps the list in the middle of its loop
    range.
  - A key, the mouse wheel or a touch during a ref's `ScrollTo` (or a `Position` or `CurrentItem` the app set) ends it
    where the user takes it. A UI Automation scroll (a screen reader's or a test tool's scroll pattern) in the same
    direction during it doesn't: no event tells it from the app's own scroll, so the carousel continues to the app's
    item.

## Swipe actions

```csharp
var swipe = UseElementRef<SwipeView>();
(SwipeView(Label(task.Title).Padding(12)) with
{
    LeftItems = [new SwipeItemData("Done", complete) { Content = Label("✓").Padding(16) }],
    LeftItemsMode = SwipeMode.Execute,
    RightItems = [new SwipeItemData("Delete", delete) { BackgroundColor = Colors.Red }],
    Threshold = 80,
    OnSwipeEnded = (direction, isOpen) => setOpen(isOpen),
}).Ref(swipe)
```

Items go on four sides (`LeftItems`, `RightItems`, `TopItems`, `BottomItems`), each with its mode:
`Reveal` leaves the items open, `Execute` runs the first one once the swipe passes `Threshold`. An
item with `Content` shows that element, and its `Text` becomes its accessible name. A side is rebuilt
only when its count, mode, or an item's kind or text changes, or a text item's color or icon (a
content item shows its content, so those don't count), and a re-render doesn't close an open swipe:
content re-renders in place. An item the platform still holds after a rebuild invokes nothing. Open and close it through
a ref with MAUI's own methods: `swipe.Current?.Open(OpenSwipeItem.RightItems)`,
`swipe.Current?.Close()`. They do nothing before the view is shown.

## Radio buttons

```csharp
VStack(8,
    (RadioButton(ThemeCard("Light", theme == "light"), theme == "light",
        on => { if (on) setTheme("light"); }, groupName: "theme") with { IsIndicatorVisible = false })
        .Semantics(description: "Light theme"),
    (RadioButton(ThemeCard("Dark", theme == "dark"), theme == "dark",
        on => { if (on) setTheme("dark"); }, groupName: "theme") with { IsIndicatorVisible = false })
        .Semantics(description: "Dark theme"))
```

A radio button takes a text or any element as its content (`ContentElement`). With an element it
shows MAUI's indicator next to the content, or, with `IsIndicatorVisible = false`, only the content:
render the checked look from your state, instead of a `ControlTemplate` with a `Checked` visual
state. Give it an accessible name with `.Semantics(description: …)` (or the text overload's text);
without one, a warning is logged once.

Reactor groups radio buttons itself, on both renderers: buttons with the same `GroupName` on one
page, or unnamed buttons in the same layout. A tap checks the button, unchecks its peers on the
platform, and then reports each change (the peers' unchecks first), so a callback already sees the
group settled. A check made from inside such a callback (through a ref) runs on the next turn, after
the first one. Don't write a button's `IsChecked` through a ref from its own callback: MAUI delays
that write, and on Android a text radio button then flips back and forth forever; change your state
instead. Two buttons declared checked in one group are both shown checked, and a warning is
logged. MAUI's `RadioButtonGroup` attached properties (`GroupName`, `SelectedValue`) are not
supported: setting them through `.Set(...)` rewrites the native group names, and peers then uncheck
without a report. Use the `GroupName` argument.

## Pickers and formatted text

`Picker(projects, p => p.Name, index, setIndex, title: "Project")` shows a text per item; the
selection is the index.

A label of formatted runs uses WinUI's `Run` and `Hyperlink` with the label's modifiers:

```csharp
Label(
    Run("Total ").TextColor(Colors.Gray),
    Run($"{total:C}").FontSize(28).Bold(),
    Hyperlink(" details", () => setShowDetails(true)))
```

A hyperlink is underlined unless it declares `TextDecorations`. Runs are updated in place while their
number stays the same. On the direct renderer, a label with runs renders as a Controls label.

## Shapes, brushes and images

Shapes use WinUI's names (`Rectangle`, `Ellipse`, `Line`, `Path2D`, so it doesn't collide with
`System.IO.Path`) and MAUI's for the rest (`RoundRectangle`, `Polygon`, `Polyline`). They fill and
stroke with brushes; a `Color` works wherever a brush does, and `null` removes the fill or stroke:

```csharp
// A settings radio indicator: two circles.
Grid("auto", "auto",
    Ellipse().Stroke(Colors.DarkGray, 0.5).Fill(Colors.White).Size(16, 16).Center(),
    selected ? Ellipse().Stroke(Colors.SteelBlue).Fill(Colors.SteelBlue).Size(8, 8).Center() : null)

Polyline([.. values.Select((v, i) => new Point(i * 8, 40 - v * 40))])
    .Stroke(LinearGradientBrush(new(0, 0), new(1, 0), Colors.SkyBlue, Colors.Navy), 2)
    .StrokeLineJoin(PenLineJoin.Round)

Path2D("M 0,10 L 10,0 L 20,10 L 10,20 Z").Fill(Colors.Orange).Aspect(Stretch.Uniform).Size(24, 24)
```

- `Line`, `Polyline`, `Polygon` and `Path2D` take their size from their points when the layout gives
  none; `Rectangle`, `RoundRectangle` and `Ellipse` draw into the size they're given. `Aspect` stretches
  the geometry into the box.
- Point and dash arrays are copied when the element is made, so changing the array later changes
  nothing; a new array with the same values writes nothing.
- `Path2D(markup)` converts the markup only when it changes. Markup MAUI rejects falls back to the
  path's `Data` (or draws nothing) and logs a warning. `Data` and `RenderTransform` are MAUI objects
  compared by reference: create them once (`UseMemo`).
- A path whose `RenderTransform` goes away, however it's cleared (the element, a style or class style,
  a parent's resources, a ref), is redrawn untransformed. The path is MAUI's own `Path`, so implicit
  styles apply as usual.

Gradients are brushes for `.Background(…)`, a border's `.Stroke(…)` and a shape's fill and stroke.
A stroke given a brush keeps the current thickness unless you pass one; a border's stroke given a color
is 1 unit thick unless you pass one.
Points and the radius are relative to the element's bounds (0 to 1):

```csharp
ContentView(Label("Today")).Padding(16)
    .Background(LinearGradientBrush(new(0, 0), new(0, 1), (Colors.SkyBlue, 0), (Colors.Navy, 1)))

Border(content).Stroke(RadialGradientBrush(new(0.5, 0.5), 0.5, Colors.White, Colors.Gold), 2)
```

**Brushes and image sources are values.** Solid and gradient brushes are compared by value (exactly),
so a brush built in `Render` is written once, not on every render. Font, file and URI image sources are
compared by value too, so an icon built in `Render` isn't reloaded. Once rendered, don't mutate a brush
or an image source: Reactor may keep the equal one it already shows, and a mutated one can hide your
next change. To change one, render a new one.

A stream has no value to compare, so give stream images a key: a `StreamImage` with the same key is the
same image, and its `open` isn't called again.

```csharp
Image(StreamImage($"avatar:{user.Id}", () => store.OpenAvatar(user.Id)))
```

An `ImageSource.FromStream(…)` without a key is compared by reference: create it once (`UseMemo`).

`ContentView(child)` is a plain container with optional padding. Shapes, `ContentView` and a view with a
brush background render as Controls views on the direct renderer.

## Look: theme values, styles and fonts

**Theme values.** `AppThemeValue.Of(light, dark)` gives a property one value per theme. Pass it to
`.TextColor`, `.BackgroundColor`, `.Background`, `.Fill` or `.Stroke`, or to `.Themed(LookProperties.…, value)`
for any other look property (or `.Themed(LookProperties.…, light, dark)`). When the app's theme changes, Reactor
writes the new values in the same frame as MAUI's own `AppThemeBinding`s, without re-rendering your components:

```csharp
static readonly AppThemeValue<Color> Ink = AppThemeValue.Of(Colors.Black, Colors.White);

Label("Hello").TextColor(Ink)
Border(content).Themed(LookProperties.View.Opacity, AppThemeValue.Of(1.0, 0.8))
Label("Title").Themed(LookProperties.Text.FontSize, 14, 16)
```

A literal always wins: `.TextColor(Colors.Red)` on the same element hides the binding, whichever came first.

**Styles.** `ElementStyles` holds one style per exact element type, written as an element of that type whose set
look properties are the style's, with an optional `Disabled` variant that applies while the view is disabled
(its own `IsEnabled` or an ancestor's, MAUI's included). Only look properties are read from a style: its text,
values, callbacks and children are ignored. `WithStyles(styles, child)` scopes it; an inner scope overrides an
outer one type by type. What the element declares wins over the style, except while the view is disabled: then
the `Disabled` variant wins over the declaration too, as a XAML `Disabled` visual state does in MAUI.

```csharp
static readonly ElementStyles Styles = ElementStyles.Empty
    .Add(Label("").FontSize(15).TextColor(Ink))
    .Add(Button("").BackgroundColor(Colors.SteelBlue), disabled: Button("").BackgroundColor(Colors.Gray));

WithStyles(Styles, VStack(Label("Settings"), Button("Save", save).IsEnabled(canSave)))
```

Styles compare by value (their types and style elements), so styles built inside `Render` restyle nothing when
they come out equal; building and comparing them still costs an allocation and a record comparison per entry on
every render, so keep styles that don't change in a `static readonly` field, as above.

Styles work on both renderers, direct views included. On the direct renderer, whether a view is direct is
decided from every state it can reach (both themes, normal and disabled): a look property that needs a Controls
view (a brush `Background`, a `Shadow` or `Clip`, or a label's `LineBreakMode`, `MaxLines`, `TextTransform` or
`TextType`) in any of them makes it a Controls view, so a theme switch or disabling never changes its kind. A later change to the element or the styles that does is a new view, as if declared anew.
`IsEnabled` in a `Disabled` variant is ignored and reported. A layout's spacing distinguishes an explicit 0
(declared) from unset (a style or MAUI's default fills it).

**Enabling.** On both renderers a view is disabled when it or any ancestor is: the direct renderer now
inherits `IsEnabled` and input transparency from its parents, Controls or direct, as MAUI does.

**Fonts.** Register fonts with `ConfigureFonts` and use the alias (or the file name) as the `FontFamily`.
A family that resolves to nothing is reported once instead of silently falling back: definitely on iOS and Mac
Catalyst, as "suspected" on Android 14 and later (from the view's resolved typeface), and not at all below
Android 14. A bold or italic trait a single-face family can't show is reported on iOS and Mac Catalyst only
(Android synthesizes it).

**Android's default colors.** Android computes some defaults (a label's text color, a button's text color and
tint) from the theme when a view is created and doesn't update them when the theme changes. After a theme
change, Reactor re-resolves those for views nothing else colors. The window's background behaves the same way:
after a night-mode switch without a relaunch, it keeps the launch theme's color. So the pages Reactor creates
(page elements, `ReactorWindow`'s and `ReactorPage`) take the new theme's window color while nothing sets their
background and nothing between them and the window has one, and until such a switch they have no background of
their own, as plain MAUI's. Your own window, page or navigation backgrounds are never painted over; a Reactor
page opts out with any background, `Colors.Transparent` included. Reactor views in a page Reactor didn't create
(a `ReactorView` in your own page) sit on that page's background: give it a theme-aware one (`AppThemeBinding`)
so they stay readable after a switch. Call `UseReactor()` (or `UseReactorDirectViews()`) in `MauiProgram` so
Reactor sees each activity's window from its creation. Turn all of this off, pages included, with
`ReactorTheme.ResolveAndroidDefaults = false` before the first Reactor root mounts.

**Direct views in Controls layouts, and tools.** The Controls layouts Reactor creates are stock MAUI types,
so your XAML implicit and class styles reach them as in plain MAUI. When a direct view sits in a Controls
layout, Reactor gives it a logical-only bridge that carries MAUI's inheritance (binding context, resources,
theme, enabling, input transparency) to it and its Controls children. Managed visual-tree tools
(`IVisualTreeElement` walkers, Hot Reload's tree, `VisualTreeElementExtensions`) see the bridge where the view
is; `ReactorVisualTree.Resolve(node)` maps a bridge back to its view and `ReactorVisualTree.IsBridge(node)`
tells them apart. This includes a direct root hosted in a Controls page, which tools used to see directly.
Native automation (Appium, UI Automation, XCUITest) is unaffected.

**Reserved resource keys.** Reactor keeps an empty style in `Application.Resources` under
`Microsoft.UI.Reactor.Maui.Direct.ReactorBridge` and `Microsoft.UI.Reactor.Maui.Handlers.DirectViewHost`, so app
styles never reach its internal nodes. Don't use those keys: an entry there is replaced and reported.

**Reported MAUI divergences.** Reactor's themed views follow the last theme MAUI announced. When MAUI
disagrees with itself, Reactor reports it once: a `UserAppTheme` set while a theme change is being delivered
(MAUI suppresses it, so `RequestedTheme` and the announcement differ; set it from a posted callback instead),
or a window whose platform appearance differs from the announced theme (as on iOS when returning to
`Unspecified` after the system theme changed while the app forced one).

## Animations

**Implicit animations.** `.Animate(curve)` animates later changes of a view's opacity, translation, scale and
rotation. The first render writes the values at once; each later change animates from what the view shows, so a
change in the middle of an animation turns smoothly toward the new value. Clearing a value is immediate, and
`.Animate(curve, AnimateProperty.Opacity)` limits it to the channels you name (`Offset` is translation):

```csharp
Label("Saved").Opacity(saved ? 1 : 0).Animate(Curve.Ease(250, Easing.CubicOut))
Border(panel).Translation(open ? 0 : 320, 0).Animate(Curve.Ease(800, Easing.CubicOut), AnimateProperty.Offset)
Label("▲").Rotation(angle).Animate(Curve.Spring(dampingRatio: 0.5f, period: 0.3f))
```

`Curve.Ease(ms, Easing.CubicOut)` takes MAUI's `Easing` (the one your MAUI usings import). `Curve.Linear(ms)` works
too, and so does `Curve.Ease(ms)` without an easing, which is linear. Reactor's own Bézier presets need their full
name in a MAUI file, `Curve.Ease(300, Microsoft.UI.Reactor.Animation.Easing.Decelerate)`, since `Easing` there is
MAUI's. `Curve.Spring` is a damped spring that ends exactly at the target; its tail is capped at 3 s. A zero duration
writes the value at once; durations are capped at 10 s. A curve that can't run (a non-finite or negative duration or
spring) writes the value at once and is reported once.

**Enter and exit.** `.Transition(transition, curve)` plays the enter side when the view mounts, and the exit side
when it is removed from a layout with a list of children (`VStack`, `HStack`, `Grid`, `FlexLayout`,
`AbsoluteLayout`). `Transition.Fade`, `Transition.Slide(Edge.Bottom)` (40 units) and
`Transition.Scale(0.85f)` combine with `+`; `Transition.Enter(…)`, `Transition.Exit(…)` and `enter | exit` pick
sides. While a view exits it keeps its place, takes no input, loses focus, is hidden from assistive technology and
isn't re-rendered; its component's cleanup runs once the exit has finished, as on WinUI. A view removed from a
single-child host (`Border`, `ScrollView`, a page) leaves at once.

```csharp
VStack(items.Select(item => Label(item.Title).WithKey(item.Id)
    .Transition(Transition.Fade + Transition.Slide(Edge.Left), Curve.Ease(300))))
```

A list cell rebound to another item plays no enters or exits and stops its running animations, then shows the new
item's values.

**Scoped animations.** `AnimationScope.WithAnimation(curve, () => …)` animates every channel change the state
changes inside it cause, with the scope's curve (it wins over `.Animate`; `null` keeps each view's own).
`await AnimationScope.WithAnimationAsync(curve, () => …)` completes when those animations have finished, on every
Reactor root they touched. It never faults. A theme change never takes a scope's curve. An enter on a view that
isn't on screen yet (its page not attached) is waited for only until its curve's watchdog deadline (its length plus
the larger of its length and 500 ms); it still plays when the view appears.

```csharp
await AnimationScope.WithAnimationAsync(Curve.Ease(200), () => setOpacity(0));
setStep(next);
```

The action runs synchronously: a change after an `await` inside it isn't in the scope.

**With MAUI's own animations.** Reactor drives its animations with MAUI's animation manager, under the handle names
of `FadeToAsync`, `TranslateToAsync`, `ScaleToAsync` and `RotateToAsync`, so calls through a ref keep working: an
app animation started on a channel takes it over from Reactor. On a view Reactor animates (one with `.Animate`, a
`.Transition`, or a running Reactor animation), a declared change of that channel stops the app's animation and shows
the declared value; on any other view a declared change is written as before and leaves the app's animation running,
so `setOpacity(0); await view.FadeToAsync(1, 500);` fades even though the render comes after the call. On direct views the animation changes only what's drawn: no layout pass.

**Reduced motion.** With the platform's animations off (iOS Reduce Motion, Android's animator duration scale at 0,
Windows' animation effects), changes land at once and exits finish at once, as MAUI's own animations do. On Windows MAUI
reads the setting when the app starts; a change while it runs isn't seen (spec 908 W36).

**Not supported yet:** staggered and keyframe animations, interaction states, scroll-linked and layout animations,
connected animations, animating colors, sizes or margins, anchors and `CenterPoint`, `RotationX`/`RotationY` and
`ScaleX`/`ScaleY`, page transitions, and keeping an animation's velocity when a change retargets it (it restarts from the
shown value) (spec 905 §3.11).

## Right to left and accessibility

**Flow direction.** `.FlowDirection(FlowDirection.RightToLeft)` lays a view and its subtree out right to left: stacks,
grids, flex and absolute layouts mirror, and text aligns to the right. It works on views, on a page and on a Shell,
whose tab bar, navigation bar and flyout mirror too. `FlowDirection.MatchParent` clears it, and the view inherits
again. An app running in an Arabic or Hebrew locale is laid out right to left with nothing declared, except on Windows,
where MAUI doesn't mirror an app's content for its language (declare the direction there; spec 908 W46).

```csharp
Page("Settings", content).FlowDirection(rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight)
VStack(Label(caption), Entry(name, setName)).FlowDirection(FlowDirection.RightToLeft)
```

Use `.FlowDirection(…)`, not `.Set(v => v.FlowDirection = …)`: the latter sets MAUI's property alone, and on iOS and Mac
Catalyst Reactor's repairs (a return to inherit, list cells, Controls views inside direct layouts) run only for a
direction declared with the modifier.

- **iOS and Mac Catalyst need the language declared.** iOS lays an app out right to left only for a language its bundle
  declares. MAUI's templates declare none, so add your right-to-left languages to `Platforms/iOS/Info.plist` (and Mac
  Catalyst's):

  ```xml
  <key>CFBundleLocalizations</key>
  <array>
      <string>en</string>
      <string>ar</string>
      <string>he</string>
  </array>
  ```

- **Geometry stays physical**, as in MAUI: under right to left, `.Translation(30, 0)` still moves right, rotation still
  turns clockwise, a clip and a shadow offset keep their sides, a swipe to the right still reports `Right`, and so do
  animated translations and `Transition.Slide(Edge.Left)`. WinUI Reactor's transforms are flow-relative instead (a
  positive translation moves toward the trailing side), so code that mirrors by hand on one renderer won't on the other.
  When something should follow the reading direction (which edge a panel slides in from), use the direction the view is
  actually laid out in, which an RTL locale or a parent can set: a Controls view's `EffectiveFlowDirection`, through a ref.
- A `NavigationStack`'s bar doesn't mirror, and the window has no direction (MAUI's behavior). `Tabs` and `Flyout`
  (MAUI's `TabbedPage` and `FlyoutPage`) haven't been characterized under right to left yet; Shell's bars do mirror.

**Accessibility.** `.Semantics(description, hint, headingLevel)` sets what a screen reader announces, writing only the
fields it is given; WinUI's names `.AutomationName(…)`, `.HelpText(…)` and `.HeadingLevel(…)` set one each, in either
order with it. Three modifiers decide what is in the accessibility tree:

- `.AccessibilityHidden()` hides the view itself; its children stay reachable (WinUI's name for MAUI's
  `IsInAccessibleTree = false`).
- `.IsInAccessibleTree(true)` makes a view an element. On a layout it groups differently per platform: on iOS and Mac
  Catalyst the layout becomes one element and its children are no longer reached separately; on Android the layout is
  focusable but TalkBack still reaches its children.
- `.ExcludedWithChildren()` hides the view and its whole subtree.

```csharp
Image(chart).AccessibilityHidden()                              // decorative
CheckBox(done, setDone)
    .IsInAccessibleTree(true).AutomationName(task.Title)        // a named check box, its state still announced
```

Clearing any of these restores exactly what a view that never had it shows, on both platforms, and a declared inclusion
wins over a description added later (by Reactor, an app style or a binding). `.AutomationId(id)` is for UI tests; it is
never announced.

Reactor writes the platform's flags itself and leaves MAUI's `AutomationProperties` attached properties unset, so
`AutomationProperties.GetIsInAccessibleTree(view)` reads its default; setting those properties yourself (through
`.Set(…)`) on a view that uses these modifiers isn't supported. `.Set(…)` runs after Reactor's own writes on every
render, so a native flag it writes wins; a write through a ref lasts until the view's next semantic mapping (a semantic
or inclusion change, a style or binding that maps semantics, or a new handler).

**Not supported yet:** WinUI's other automation properties (`LabeledBy`, `LiveRegion`, `PositionInSet`, …),
`.AccessibilityView(…)`'s Content and Control views, BiDi-aware margins, and leading and trailing slide edges (spec 905
§4.11). On Windows the modifiers write WinUI's accessibility view, and `.ExcludedWithChildren()` hides the whole subtree
itself (WinUI has no subtree hide; spec 908 WX1); Narrator and the other assistive tools on Windows haven't been verified
by hand.

## Pointer, pinch, pan, drag and drop

WinUI's modifiers, over MAUI's gesture recognizers (spec 906 §3). Each renders a Controls view on the direct registry,
as `.OnTap` does.

```csharp
Card(item)
    .OnPointerEntered((_, _) => setHover(true))
    .OnPointerExited((_, _) => setHover(false))
    .OnPinch(g => setZoom(g.Scale))
    .OnDragStart(() => item, onEnd: e => { if (e.CompletedOperation == DragOperations.Move) remove(item); });

Cart(order)
    .OnDragEnter(_ => setAccepting(true))
    .OnDragLeave(_ => setAccepting(false))
    .OnDrop<CartElement, Item>(addToOrder);
```

- **Pointer:** `.OnPointerPressed`, `Moved`, `Released`, `Entered` and `Exited`, for the primary and secondary buttons
  (`e.Button`); `e.GetPosition(sender as View)` is view-local (the sender is the Controls view). The platform's semantics are MAUI's: hover needs a
  pointer (a Mac, an iPad with a pointer, Android with a mouse), and a press dragged out of the view ends with
  `Exited` on iOS but `Released` on Android.
- **Pinch:** `.OnPinch(onChanged, onEnded, onBegan, onCancelled)` reports WinUI's cumulative `Scale` (1 when the pinch
  began), whatever the view's own `Scale`, even when `onChanged` writes it. `onEnded` reports `Scale` 1, as WinUI's
  does.
- **Pan:** WinUI's `.OnPan(Action<PanGesture> onChanged, …, minimumDistance, axis)` beside MAUI's
  `.OnPan(Action<PanUpdatedEventArgs>)`; a lambda that compiles against both (`.OnPan(e => …)`) binds to MAUI's, as it
  did before. For WinUI's shape, type the parameter (`.OnPan((PanGesture g) => …)`) or name it (`.OnPan(onChanged: g => …)`). `Translation` counts from where the platform's pan began (after UIKit's 10-point hysteresis on Apple),
  `Position` is the event's own, and **`Velocity` is in device-independent units per millisecond**, as WinUI's is.
  `withInertia` is accepted; `IsInertial` is always false.
- **Drag and drop:** `.OnDragStart(() => payload, allowedOperations, onEnd)`, `.DraggableWhen` (after `.OnDragStart`,
  which replaces the whole source), `.OnDrop<T, TPayload>`, `.OnDrop(args => …)`, `.OnDragEnter`, `.OnDragOver` and
  `.OnDragLeave`: typed payloads, text and custom formats (eager or from a provider, resolved once as the drag starts),
  no files or bitmaps. **In process only:** a Reactor drag carries nothing another app can read (on Apple an empty item
  provider, no text or snapshot; on Android no global flags, so it stays **within its window**), and a Reactor target
  refuses drags from other apps (files, text from another app or from a native text field on Apple; on Android, a drag
  from another window, whose local state isn't this window's) with no callback; a plain-MAUI drag in the same app (on
  Android, the same window) arrives as text. Dragging between windows or apps is a future opt-in. The payload is taken once when the drag starts. A target's `AcceptedOperation` starts at
  WinUI's negotiation; set `None` in `.OnDragOver` or `.OnDrop` to reject (`.OnDragEnter` only notifies). `onEnd`
  reports the operation a drop committed, or `None` and cancelled; it isn't called when the source element is
  unmounted, or its cell rebound to another item, before the end, so clean up a move in the target's `.OnDrop`. A
  source's view stays connected until the platform ends its drag, and a target's while a drag is over it, even when
  they are removed mid-drag. **One drag at a time per view:** while a source's drag runs, a second
  lift of it (UIKit's multi-touch) is refused; while a target has a drag over it, another drag over it is refused with
  no callback and leaves the first alone, and a drop ends only its own drag's visit. Concurrent drags from or onto one
  view aren't supported (Android allows one drag at a time anyway). MAUI's Apple delegate reports no end for a drop a
  target rejected, so Reactor watches UIKit's own end of each drag through one observing drop interaction on every
  window that has a Reactor drag source or drop target, and releases the target there. It never takes a drop: it
  accepts a drag only where the drag first crosses a plain area (no drop interaction or text input under it, usually
  at the lift) and declines it from then on, so drops onto native text fields and empty space land as without it. A
  drag that never crosses a plain area (lifted from a drop target straight onto others) isn't observed: its targets rely
  on MAUI's leave and drop and its session's completion. On Apple a source waits for MAUI's own completion (UIKit is
  still using it when the window hears the end): if the platform never reports a drag's end, its source stays
  connected and refuses further drags, and a target whose visit's end is never reported stays held and refuses other
  drags (on iOS and iPadOS a long press that never becomes a drag — released without movement, or taken by a context
  menu — is ended by Reactor itself, spec 906 §7.4.8). A busy target stays held for a drag it refused until that drag's own end. A window gets its observer when a
  Reactor drag source or drop target in it is set up, loaded, given a new handler, starts a drag or is visited: a
  plain-MAUI drag from a window that has none yet (a view moved there in one turn, keeping its loaded state and
  handler) installs it only when it reaches a Reactor target, and is heard ending only if it then crosses a plain area
  (spec 906 §3.8.10–§3.8.12). On iOS, changing a hovered target's container mid-drag (adding or removing a background,
  shadow or clip on it) crashes MAUI's drop delegate: change the look from state after the drop, not during the hover.
  A render your callback runs synchronously applies its gesture-recognizer changes after the platform's dispatch.
- **Lists:** in a `CollectionView` with `ReuseItemTrees`, a gesture or drop that began on one item never reaches the
  item its cell shows next.

`PanGesture`, `PinchGesture`, `DragData`, `DragTargetArgs` and the configs have WinUI's full names, so code using
their shared members compiles against either renderer; they are different types in different assemblies, so a library
that serves both renderers is built once for each (**one renderer per compilation**). WinUI's `Modifiers` and
`UIOverride` on `DragTargetArgs`, and its other pointer events (`OnPointerCanceled`, `OnPointerCaptureLost`,
`OnPointerWheelChanged`), have no MAUI counterpart.

## Context menus, the menu bar, tooltips and the keyboard order

WinUI's names (spec 906 §7):

```csharp
Page("Notes", content)
    .MenuBar(
        Menu("File",
            MenuItem("New", newNote) with { KeyboardAccelerators = [Accelerator("N", KeyboardAcceleratorModifiers.Cmd)] },
            MenuSeparator(),
            MenuSubItem("Export", MenuItem("PDF", exportPdf), MenuItem("Text", exportText))),
        Menu("Edit", MenuItem("Delete", delete) with { IsEnabled = selection is not null }));

Card(note)
    .WithContextFlyout(MenuItems(MenuItem("Duplicate", () => duplicate(note)), MenuItem("Delete", () => deleteNote(note))))
    .ToolTip(note.Title);

Entry(title, setTitle).TabIndex(1);
Entry(body, setBody).TabIndex(2);
Button("Help", help).IsTabStop(false);
```

- **Context menus** (`.WithContextFlyout(MenuItems(...))`): on Mac Catalyst, iOS and iPadOS a context menu of Reactor's
  own (a secondary click, or a long press), on both registries; on Android a popup on a long press and a mouse's context
  click (a Controls view, since the long press is MAUI's recognizer, which also makes the view keyboard-focusable and
  opens the menu on Enter when it has no tap). The menu is built from the records each time it opens; an item runs the
  callback it was built with (WinUI runs the item's current one), and nothing once its view is removed or its cell
  rebound. A view that is also a drag source shows the menu and lets UIKit lift a drag from it. On the Mac a view with
  both `.OnPointerPressed` and a context flyout gets the secondary press and then the menu, once per click. Context menus
  show no accelerators (left out, with one diagnostic) and no `IconSource` (an `Icon` file name only; an `IconSource` is
  ignored with one diagnostic); Android's popup shows no icons at all.
- **The menu bar** (`Page(...).MenuBar(Menu(...))`): Mac Catalyst and iPadOS; inert on Android. The iPhone shows no
  menu bar, though UIKit still builds its commands there (the shipping gate dispatches one). Any change
  rebuilds it from new objects (a change of callbacks only rebinds them); an item runs only while its build is current
  and its page shown, so a command UIKit kept from an older build does nothing. Items are Reactor's own commands,
  dispatched through a selector Reactor adds to the app delegate's class the first time a page declares a menu bar
  (nothing replaced); if it can't be added, Reactor's menu-bar items aren't installed and a diagnostic says why. An item
  runs only in the window that has the keyboard (among several windows, the one that is the app's key window and drawn
  active; when that can't be told apart, nothing runs). **Call `UseReactor()`** (or
  `UseReactorDirectViews()`, which includes it) on the `MauiAppBuilder`, whichever registry you use: it registers the
  menu items' handler (and the pages' keyboard-order host). Enabling is per item
  (WinUI's records have none for menus or sub-menus). Images: an item's `Icon` or a file `IconSource`
  (`FileImageSource`; another kind is left out with one diagnostic), and a sub-menu's `Icon`. On the Mac a change made while a menu is open waits until it
  closes.
- **Accelerators** (`KeyboardAccelerators`): MAUI's literal modifiers (`Ctrl` is ⌃ on Apple, `Cmd` ⌘); Apple platforms
  use the first; a disabled item's accelerator does nothing. A key the system's menus already use (⌘U is Underline) would
  make UIKit drop the whole menu, so Reactor leaves that accelerator out (the item stays) and a diagnostic names the
  system's command.
- **Tooltips** (`.ToolTip(text)`, `null` or `""` clears): shown by a hovering pointer and Android's long press; both
  registries, no Controls view.
- **The keyboard order** (`.TabIndex(n)`, `.IsTabStop(false)`): a page whose views set a `TabIndex` or
  `IsTabStop(false)` owns WinUI's order (`IsTabStop(true)` alone is the default and doesn't) —
  `TabIndex` ascending, unset after set, ties in tree order; excluded, hidden (or under a hidden ancestor), disabled and
  exiting views left out — on pages Reactor creates (`Page(...)`, `ReactorWindow`, `ReactorPage`); views on other pages
  keep the platform's order and links. Android follows it with Tab and ⇧Tab (Reactor
  writes the views' next-focus links while the page owns the order and restores them after; a view whose id another
  view on the page shares, as every `SearchBar`'s query editor does, gets a unique id meanwhile); Mac Catalyst redirects
  UIKit's Tab between text inputs, logically under RTL, and leaves a text view's own Tab alone. **iPadOS keeps UIKit's
  order** (no focus system with Full Keyboard Access off, so UIKit doesn't ask about every Tab): a diagnostic says so.
  Full Keyboard Access and VoiceOver haven't been verified.

## Windows

Windows (WinUI-backed MAUI) is phase 4g's (spec 908): the renderer builds and runs there, on both registries, and CI
runs the device suite on it in gate mode (`.github/workflows/maui-windows.yml`). Know that:

- **Dialogs**: WinUI shows one `ContentDialog` per window. Reactor's dialogs wait while any
  `ContentDialog` is open in the window (yours included) and show once it closes.
- **The menu bar** shows only on a page inside a `NavigationStack` (or Shell): MAUI's Windows menu bar lives in the
  navigation toolbar, so a bare `Page(...).MenuBar(...)` shows nothing, and neither does a Flyout's or a Tabs' page
  unless it is in a `NavigationStack` (Reactor says so once in the log). A covered page's or an inactive window's menu
  items and accelerators don't run.
- **Context menus** (`.WithContextFlyout`) are WinUI's own: Reactor's `MenuFlyout` on the view's `ContextFlyout`,
  opened by a right click (and WinUI's other context requests), built from the records each time it opens. Removing
  it brings back what the view had before (a text block's copy menu, or a flyout of your own); a flyout someone else
  set meanwhile is left alone.
- **The keyboard order** (`.TabIndex`, `.IsTabStop`) is written to WinUI's `TabIndex` and `IsTabStop` on each view's
  focus target (an entry's text box, a search bar's inner text box and its `AutoSuggestBox`, whose own `TabIndex`
  places it among its siblings; never a layout, a content host or a scroll view),
  and Tab follows WinUI's order; removing a declaration restores the previous values. Tooltips work.
- **Pointer, pan, pinch and drag and drop** work with the mouse and touch input CI injects (`SendInput`,
  `InputInjector`). A real touch screen's pinch, dragging by the title bar's drag region and dragging the window frame
  are PENDING-MANUAL. MAUI's Windows pan reports only a translation: Reactor reads the position and the velocity from
  the pan's own pointer from its press to its release (another touch or the mouse doesn't move it or take it over),
  and a pointer held still longer than 100 ms
  before its release ends at velocity 0 (the velocity is the pointer's own over its last 100 ms, or over a pause, the
  move over the pause). The velocity is timed by the input's own timestamps, so a busy UI thread doesn't slow it. Two
  things differ from the other platforms for the pan's **first** update (`onBegan` and its `onChanged`): WinUI starts
  the pan before the pointer move that caused it, so Reactor holds that update until the move arrives (at most 100 ms;
  without a move it's timed since the press, when it was handled); and Windows stamps the press 17–30 ms late relative
  to the moves, so its velocity can read up to about 2× the finger's speed for a 60 ms first step (less for longer
  steps). A first step shorter than that offset can't be timed at all and gets the since-the-press estimate. Later
  updates read the pointer's speed. Reactor refuses input to a view MAUI reads
  disabled (WinUI's text blocks and panels have no enabled state). With MAUI 11.0.0, `InputTransparent` on a view with
  a background doesn't let a click through to the view beneath (fixed in MAUI 11.0.10), as in plain MAUI.
- **Carousels** have their position port, through Reactor's Windows handler (see Carousels).
- **Right to left**: a translation and a rotation follow the flow direction under RTL on Windows (+30 moves left, a
  rotation turns counter-clockwise), as plain MAUI's do there; on the other platforms they are physical.
- **Swipe views**: MAUI's Windows swipe view maps no `SwipeItemView`, so an item with `Content` shows as its text and
  icon there (said once in the log); WinUI decides the reveal distance (`Threshold` has no effect), and opening one from
  code through a ref (`Open`) does nothing.
- **The title bar, window properties and a second window**: see Window properties, more windows and the title bar.
  The title bar's back button reaches `UseSystemBackButton` (see The back key).

## Hot reload

Reactor registers a .NET Hot Reload handler: after an edit is applied, every live Reactor tree
re-renders, keeping component state. State whose value is of a type the edit changed (a record or class you added a
field to) is migrated to the new shape before the re-render (spec 049 §6, WinUI's rule): fields are copied by name,
a new field gets its default, a removed one is dropped. A component whose edited `Render` calls different hooks starts
over with fresh state instead of failing.

On Windows, hot reload hasn't been verified with real edits yet: on the CI runner `dotnet watch` reports "No managed
code changes to apply" for every edit, so it's owed as a manual check (Visual Studio Hot Reload and `dotnet watch` on a
Windows machine; spec 908 WH1). Reactor's own handler is the same on every platform.

## Samples and tests

- [`samples/maui/Reactor.Maui.Sample`](https://github.com/microsoft/microsoft-ui-reactor/tree/main/samples/maui/Reactor.Maui.Sample):
  a gallery app with tabs, a navigation stack, controls, a `CollectionView` and the app hooks. Set
  `REACTOR_RENDERER=direct` to use the direct renderer, or `REACTOR_SAMPLE_ROUTE=<demo>` to open a
  demo at startup.
- [`tests/Reactor.Maui.DeviceTests`](https://github.com/microsoft/microsoft-ui-reactor/tree/main/tests/Reactor.Maui.DeviceTests):
  fixtures that run against the real platform controls (`run.sh maccatalyst|ios|android`).
