using System.Runtime.CompilerServices;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>A native view's inclusion flags: iOS's element and hidden flags; Android's raw importance.</summary>
internal readonly record struct InclusionFlags(bool Element, bool Hidden, int Importance);

/// <summary>What an intrinsic is remembered by (spec 905 §4.4.2 AX5, B3): registry, managed type, handler and native type.</summary>
internal readonly record struct InclusionKind(bool Direct, Type View, Type Handler, Type Native);

/// <summary>The platform side of inclusion (AX4): reading and writing the flags, Android's delegate unwind, isolation.</summary>
internal interface IInclusionPort
{
    InclusionFlags Read(object native);

    void Write(object native, InclusionFlags flags);

    /// <summary>Whether a clean native's flags are its intrinsic now (Apple: once it is in a window; Android: always).</summary>
    bool CanReadIntrinsic(object native);

    /// <summary>The platform's documented default for the native's type, the intrinsic's last resort.</summary>
    InclusionFlags DocumentedDefault(object native);

    /// <summary>Android: removes MAUI's semantic wrapper when it is the top delegate, putting back what it wrapped (B1).</summary>
    void UnwindSemanticDelegate(object native);

    /// <summary>
    /// Whether MAUI's own mapping demotes this native when its semantics no longer promote, and needs it still promoted to
    /// do so: iOS's layout path resets a layout's synthesized label only from a promoted native. Layer 1 then follows
    /// MAUI's mapping instead of preceding it.
    /// </summary>
    bool DemotesItself(IView view, object native) => false;

    /// <summary>Layer 3: each declared flag on its own (and Mac Catalyst's leaf fallback, B4).</summary>
    void ApplyDeclared(object native, bool? inTree, bool? excluded);

    /// <summary>A ghost's isolation (spec 905 §3.4.5 E9), written again whenever its native maps semantics (AX7).</summary>
    void Isolate(object native);

    /// <summary>
    /// A native that left its place (a retained one detached, or another node took it; #30 MF2): the hides its former
    /// ancestors' exclusions wrote into its subtree follow where it is now. Only WinUI writes such hides (WX1).
    /// </summary>
    void Moved(IView view) { }
}

/// <summary>A handler that reports MAUI's connect pass itself (the headless tests' stubs).</summary>
internal interface IConnectingHandler
{
    bool IsConnecting { get; }
}

/// <summary>
/// Whether a handler is in MAUI's connect pass: the one that creates its native and maps every key
/// (<c>ElementHandler.SetVirtualView</c>, <c>ElementHandlerState.Connecting</c>, read through MAUI's internal
/// <c>IsConnectingHandler</c>). Unknown (a handler MAUI's state doesn't cover, or the accessor missing) reads false.
/// </summary>
internal static class HandlerStates
{
    private static readonly ConnectProbe Probe = new(static handler => IsConnectingHandler(null, handler));

    internal static bool IsConnecting(IElementHandler handler) =>
        handler is IConnectingHandler reported ? reported.IsConnecting : Probe.IsConnecting(handler);

    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "IsConnectingHandler")]
    private static extern bool IsConnectingHandler(
        [UnsafeAccessorType("Microsoft.Maui.InternalElementHandlerExtensions, Microsoft.Maui")] object? owner, IElementHandler? handler);
}

/// <summary>
/// An accessor into MAUI's internals, bound once, lazily: a binding that fails (MAUI moved or renamed the member, its
/// type or its assembly) makes the probe unavailable for good, and every read is unknown (false), never an exception
/// on a mapping.
/// </summary>
internal sealed class ConnectProbe(Func<IElementHandler?, bool> accessor)
{
    private Func<IElementHandler?, bool>? _bound;

    /// <summary>Whether binding failed; every read is then false.</summary>
    public bool Unavailable { get; private set; }

    public bool IsConnecting(IElementHandler handler)
    {
        if (Unavailable) return false;
        try
        {
            // The first call binds the accessor; MAUI's method reads a null handler as not connecting.
            if (_bound is null)
            {
                accessor(null);
                _bound = accessor;
            }
            return _bound(handler);
        }
        catch (Exception error) when (IsBindFailure(error))
        {
            Unavailable = true;
            _bound = null;
            return false;
        }
    }

    // What a binding throws when its target isn't there (CoreCLR resolves the type and its assembly at the first call:
    // TypeLoadException, FileNotFoundException), or can't be loaded or bound on this runtime.
    internal static bool IsBindFailure(Exception error) =>
        error is MissingMemberException or TypeLoadException or global::System.IO.FileNotFoundException or global::System.IO.FileLoadException
            or NotSupportedException or BadImageFormatException;
}

/// <summary>
/// Inclusion in three layers per native (spec 905 §4.4.2 AX5–AX7): the intrinsic, MAUI's semantic promotion recomputed,
/// then the declared flags; computed around MAUI's own <c>Semantics</c> mapping, so every pass (connect, reconnect, a late
/// semantic producer) orders them the same way (AX6). Only views that have had a declaration or a Reactor semantic clear
/// take part; any other view keeps MAUI's behaviour and costs one table lookup per semantic mapping.
/// </summary>
internal static class Inclusion
{
    private sealed class State
    {
        public bool? InTree;
        public bool? Excluded;
        public object? Native;
        public InclusionFlags? Intrinsic;
        public bool FromDefault;
        public bool Exiting;
        // Layer 1 waits for MAUI's own demotion in this pass (DemotesItself).
        public bool Deferred;
    }

    private static readonly ConditionalWeakTable<IView, State> States = new();

    private sealed record Captured(State? State, bool? InTree, bool? Excluded);

    /// <summary>The view's inclusion declarations before a takeover (PR #28 N7).</summary>
    internal static object Snapshot(IView view) =>
        States.TryGetValue(view, out var state) ? new Captured(state, state.InTree, state.Excluded) : new Captured(null, null, null);

    /// <summary>A native left its place (#30 MF2): see <see cref="IInclusionPort.Moved"/>.</summary>
    internal static void Moved(IView view) => Port.Moved(view);

    /// <summary>A takeover failed (PR #28 N7): the owner's inclusion declarations, mapped again.</summary>
    internal static void Restore(IView view, object? snapshot)
    {
        var captured = (Captured)snapshot!;
        States.TryGetValue(view, out var current);
        if (captured.State is { } state)
        {
            (state.InTree, state.Excluded) = (captured.InTree, captured.Excluded);
            if (!ReferenceEquals(current, state)) States.AddOrUpdate(view, state);
        }
        else if (current is not null) (current.InTree, current.Excluded) = (null, null);
        if (current is not null || captured.State is not null) Enforce(view);
    }
    // I2: each native's semantic history, by identity. Born: the seam has seen it since MAUI's connect pass created it,
    // and nothing has written semantics or inclusion into it since. Unknown: first seen partway through its life (created
    // before the seam was installed), so it may already be promoted. Touched: anything has mapped semantics into it or
    // declared on it, whoever wrote them (Reactor, a style, a binding, an app's SemanticProperties or
    // AutomationProperties). Only a born native's flags are ever read as an intrinsic.
    private static readonly ConditionalWeakTable<object, object> History = new();
    private static readonly object s_born = new(), s_unknown = new(), s_touched = new();
    // Per UI thread (the seam only runs there); tests on parallel threads get their own.
    [ThreadStatic] private static Dictionary<InclusionKind, InclusionFlags>? t_kinds;
    private static Dictionary<InclusionKind, InclusionFlags> Kinds => t_kinds ??= [];
    private static volatile bool s_installed;
    private static readonly Lock s_installGate = new();

    [ThreadStatic] private static IInclusionPort? t_port;

    /// <summary>The platform port; tests replace it.</summary>
    internal static IInclusionPort Port { get => t_port ??= new PlatformInclusionPort(); set => t_port = value; }

    /// <summary>Called for each enforcement step ("intrinsic", "declared", "isolate") with its view; for tests.</summary>
    [ThreadStatic] internal static Action<string, IView>? Observer;

    /// <summary>
    /// Installs the seam, once (AX6): around the <c>Semantics</c> key of MAUI's view mapper, and of the concrete mappers of
    /// the handlers Reactor renders with. A concrete mapper caches what it resolved through its chain, so one that has
    /// already mapped a view would never see a change to the view mapper alone. Called when the first root mounts.
    /// </summary>
    internal static void EnsureInstalled()
    {
        if (s_installed) return;
        // MAUI's mappers are process-wide dictionaries: a root rendering on another thread (parallel tests, a window on
        // its own thread) waits here until the wraps are in, rather than reading a mapper while it is modified.
        lock (s_installGate)
        {
            if (s_installed) return;
            Install(Mappers());
            s_installed = true;
        }
    }

    /// <summary>
    /// Wraps each mapper's <c>Semantics</c> key, once per mapping pass (<see cref="MapperWraps"/>), and MAUI's
    /// <c>AutomationProperties</c> keys, which Controls maps under their own names, never through <c>Semantics</c>.
    /// </summary>
    internal static void Install(IEnumerable<IPropertyMapper> mappers)
    {
        var list = mappers as IReadOnlyCollection<IPropertyMapper> ?? (IPropertyMapper[])[.. mappers];
        MapperWraps.Install(list, nameof(IView.Semantics), Seam);
        InstallAutomation(list);
    }

    internal static IEnumerable<IPropertyMapper> Mappers() =>
    (IPropertyMapper[])[
        ViewHandler.ViewMapper,
        LabelHandler.Mapper, ButtonHandler.Mapper, EntryHandler.Mapper, EditorHandler.Mapper, ImageHandler.Mapper,
        ImageButtonHandler.Mapper, CheckBoxHandler.Mapper, SwitchHandler.Mapper, SliderHandler.Mapper, StepperHandler.Mapper,
        ProgressBarHandler.Mapper, ActivityIndicatorHandler.Mapper, LayoutHandler.Mapper, BorderHandler.Mapper,
        ContentViewHandler.Mapper, ScrollViewHandler.Mapper, PickerHandler.Mapper, DatePickerHandler.Mapper,
        TimePickerHandler.Mapper, SearchBarHandler.Mapper, RadioButtonHandler.Mapper, ShapeViewHandler.Mapper,
        GraphicsViewHandler.Mapper, RefreshViewHandler.Mapper, SwipeViewHandler.Mapper, IndicatorViewHandler.Mapper,
        WebViewHandler.Mapper, DirectLabelHandler.DirectMapper, DirectEntryHandler.DirectMapper,
        // The items handlers Reactor's lists get: MAUI's second generation on Apple platforms, the first elsewhere.
#if IOS || MACCATALYST
        Microsoft.Maui.Controls.Handlers.Items2.CollectionViewHandler2.Mapper,
        Microsoft.Maui.Controls.Handlers.Items2.CarouselViewHandler2.Mapper,
#else
        Microsoft.Maui.Controls.Handlers.Items.CollectionViewHandler.Mapper,
        Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler.Mapper,
#endif
    ];

    private static void Seam(IViewHandler handler, IView view, Action<IElementHandler, IElement>? previous)
    {
        var state = States.TryGetValue(view, out var found) ? found : null;
        Before(handler, view, state);
        previous?.Invoke(handler, view);
        After(handler, view, state);
    }

    /// <summary>
    /// Called by both registries before they write a semantic or inclusion change: a view starts taking part once it
    /// declares inclusion or Reactor clears its semantics.
    /// </summary>
    internal static void Prepare(IView view, ViewModifiers previous, ViewModifiers next, bool mounting)
    {
        if (!States.TryGetValue(view, out var state))
        {
            if (next.IsInAccessibleTree is null && next.ExcludedWithChildren is null && !Clears(previous, next)) return;
            EnsureInstalled();
            state = new State { Native = mounting ? null : view.Handler?.PlatformView };
            States.Add(view, state);
        }
        state.InTree = next.IsInAccessibleTree;
        state.Excluded = next.ExcludedWithChildren;
    }

    /// <summary>A declaration changed without a semantic change: runs the three layers through MAUI's mapping.</summary>
    internal static void Enforce(IView view) => view.Handler?.UpdateValue(nameof(IView.Semantics));

    /// <summary>AX7: a ghost's natives take E9's isolation at every later semantic mapping (a reconnect, a late producer).</summary>
    internal static void MarkExiting(IView view)
    {
        EnsureInstalled();
        States.GetValue(view, static _ => new State()).Exiting = true;
    }

    /// <summary>Whether the view takes part; for tests.</summary>
    internal static bool IsManaged(IView view) => States.TryGetValue(view, out _);

    /// <summary>MAUI's promotion rule (Android <c>ViewHandler.Android.cs</c> 197–201, iOS <c>SemanticExtensions</c> 196–216).</summary>
    internal static bool Promotes(string? description, string? hint) =>
        !string.IsNullOrWhiteSpace(description) || !string.IsNullOrWhiteSpace(hint);

    /// <summary>
    /// I1: a Reactor change that leaves MAUI's earlier promotion in place (MAUI never demotes): the previous semantics
    /// promoted and the next don't, by MAUI's rule, so a heading kept alone or a blank description counts.
    /// </summary>
    internal static bool Clears(ViewModifiers previous, ViewModifiers next) =>
        Promotes(previous.SemanticDescription, previous.SemanticHint) && !Promotes(next.SemanticDescription, next.SemanticHint);

    // Any semantic field present, whether or not MAUI promotes on it: the view's native isn't provably clean.
    private static bool HasAny(Semantics? s) =>
        s is not null && (s.Description is not null || s.Hint is not null || s.HeadingLevel != SemanticHeadingLevel.None);

    // I2: the native's flags are its intrinsic: the seam has seen it since its creation, it has never had semantics mapped
    // or a declaration applied, and the view asks for none (no description, no AutomationProperties value, from any source).
    private static bool IsClean(IView view, object native) =>
        History.TryGetValue(native, out var history) && ReferenceEquals(history, s_born) && !HasAny(view.Semantics) && !AutomationSet(view);

    // A Controls view's AutomationProperties set by anyone (a style, a binding, .Set): MAUI maps them onto the native.
    private static bool AutomationSet(IView view) =>
        view is BindableObject b
        && (b.IsSet(AutomationProperties.IsInAccessibleTreeProperty) || b.IsSet(AutomationProperties.ExcludedWithChildrenProperty));

    // The seam's first sight of a native decides whether its history is known: only MAUI's connect pass, which created
    // it, is its beginning.
    private static void Observe(IViewHandler handler, object native)
    {
        if (History.TryGetValue(native, out _)) return;
        History.Add(native, HandlerStates.IsConnecting(handler) ? s_born : s_unknown);
    }

    private static InclusionKind KindOf(IViewHandler handler, IView view, object native) =>
        new(view is DirectView, view.GetType(), handler.GetType(), native.GetType());

    // Layers 1 and 2's preparation, before MAUI maps Semantics: the intrinsic written, Android's wrapper unwound.
    internal static void Before(IViewHandler handler, IView view) =>
        Before(handler, view, States.TryGetValue(view, out var state) ? state : null);

    private static void Before(IViewHandler handler, IView view, State? state)
    {
        if (handler.PlatformView is not { } native) return;
        Observe(handler, native);
        if (state is null)
        {
            Record(handler, view, native);
            return;
        }
        if (!ReferenceEquals(native, state.Native))
        {
            // A new native (a connect, a reconnect, a replacement): its own intrinsic, read from it if it is clean.
            state.Native = native;
            state.Intrinsic = null;
        }
        if (state.Exiting) return;
        var port = Port;
        if (state.Intrinsic is null || state.FromDefault)
        {
            var kind = KindOf(handler, view, native);
            if (IsClean(view, native) && port.CanReadIntrinsic(native))
            {
                var read = port.Read(native);
                state.Intrinsic = read;
                state.FromDefault = false;
                // A read fills a missing entry; it never replaces one.
                Kinds.TryAdd(kind, read);
            }
            else if (Kinds.TryGetValue(kind, out var known))
            {
                state.Intrinsic = known;
                state.FromDefault = false;
            }
            else if (state.Intrinsic is null)
            {
                state.Intrinsic = port.DocumentedDefault(native);
                state.FromDefault = true;
            }
        }
        // A pass that promotes nothing on a native MAUI demotes itself: layer 1 after MAUI's mapping, which then sees the
        // promoted native it needs (nothing is promoted in this pass for layer 1 to undo).
        state.Deferred = !Promotes(view.Semantics?.Description, view.Semantics?.Hint) && port.DemotesItself(view, native);
        if (!state.Deferred)
        {
            Observer?.Invoke("intrinsic", view);
            port.Write(native, state.Intrinsic!.Value);
        }
        port.UnwindSemanticDelegate(native);
    }

    // A clean native of a kind the table hasn't seen gives the kind's intrinsic, read before MAUI maps its semantics (on
    // Android at its connect; on Apple once it is in a window). One lookup per mapping once the kind is known.
    private static void Record(IViewHandler handler, IView view, object native)
    {
        if (!IsClean(view, native)) return;
        var kind = KindOf(handler, view, native);
        if (Kinds.ContainsKey(kind)) return;
        var port = Port;
        if (port.CanReadIntrinsic(native)) Kinds.TryAdd(kind, port.Read(native));
    }

    // Layer 3, after MAUI's promotion; a ghost's isolation instead. Any view: the native's semantic history.
    internal static void After(IViewHandler handler, IView view) =>
        After(handler, view, States.TryGetValue(view, out var state) ? state : null);

    private static void After(IViewHandler handler, IView view, State? state)
    {
        if (handler.PlatformView is { } mapped && (HasAny(view.Semantics) || state is { InTree: not null } or { Excluded: not null } or { Exiting: true }))
            History.AddOrUpdate(mapped, s_touched);
        if (state is null) return;
        var port = Port;
        if (state.Exiting)
        {
            if ((handler.ContainerView ?? handler.PlatformView) is { } outer)
            {
                Observer?.Invoke("isolate", view);
                port.Isolate(outer);
            }
            return;
        }
        if (handler.PlatformView is not { } native) return;
        if (state.Deferred)
        {
            state.Deferred = false;
            Observer?.Invoke("intrinsic", view);
            port.Write(native, state.Intrinsic!.Value);
        }
        Observer?.Invoke("declared", view);
        port.ApplyDeclared(native, state.InTree, state.Excluded);
    }

    /// <summary>MAUI mapped an <c>AutomationProperties</c> key (<c>IsInAccessibleTree</c>, <c>ExcludedWithChildren</c>).</summary>
    internal static void AutomationMapped(IViewHandler handler, IView view)
    {
        // Every connect pass maps every key: only a set value is a write into the native.
        if (handler.PlatformView is { } native && AutomationSet(view)) History.AddOrUpdate(native, s_touched);
    }

    /// <summary>Wraps MAUI's <c>AutomationProperties</c> keys: their mapping is a write into the native's history.</summary>
    internal static void InstallAutomation(IEnumerable<IPropertyMapper> mappers)
    {
        foreach (var key in AutomationKeys)
            MapperWraps.Install(mappers, key, static (handler, view, previous) =>
            {
                previous?.Invoke(handler, view);
                AutomationMapped(handler, view);
            });
    }

    // Element.Mapper.cs maps these on ViewHandler.ViewMapper under the attached properties' names.
    private static readonly string[] AutomationKeys =
        [AutomationProperties.IsInAccessibleTreeProperty.PropertyName, AutomationProperties.ExcludedWithChildrenProperty.PropertyName];

    /// <summary>Whether anything has written semantics or inclusion into the native; for tests.</summary>
    internal static bool IsTouched(object native) => History.TryGetValue(native, out var history) && ReferenceEquals(history, s_touched);

    /// <summary>The kind table's entry; for tests.</summary>
    internal static InclusionFlags? KnownIntrinsic(InclusionKind kind) => Kinds.TryGetValue(kind, out var flags) ? flags : null;

    internal static void ResetForTests() => Kinds.Clear();
}

/// <summary>UIKit's element and hidden flags; Android's importance and MAUI's semantic delegate; WinUI's accessibility view.</summary>
internal sealed class PlatformInclusionPort : IInclusionPort
{
#if IOS || MACCATALYST
    public InclusionFlags Read(object native) =>
        native is UIKit.UIView v ? new(v.IsAccessibilityElement, v.AccessibilityElementsHidden, 0) : default;

    public void Write(object native, InclusionFlags flags)
    {
        if (native is not UIKit.UIView v) return;
        if (v.IsAccessibilityElement != flags.Element) v.IsAccessibilityElement = flags.Element;
        if (v.AccessibilityElementsHidden != flags.Hidden) v.AccessibilityElementsHidden = flags.Hidden;
    }

    // In a window and laid out: a button in the window reads False until its first layout and True after (I3, characterized
    // on Mac Catalyst for a MAUI Button and a bare UIButton); an empty bounds means no arrange yet, so the table answers.
    public bool CanReadIntrinsic(object native) => native is UIKit.UIView { Window: not null } v && !v.Bounds.IsEmpty;

    // MAUI's iOS layout path (SemanticExtensions.UpdateSemantics): a promoted layout whose hint and description go blank is
    // demoted there, and only there is its children-synthesized label switched off (R12, characterized).
    public bool DemotesItself(IView view, object native) =>
        view is Microsoft.Maui.ILayout && native is Microsoft.Maui.Platform.MauiView { IsAccessibilityElement: true };

    // UIKit documents its standard controls and text views as accessible by default, other views as not.
    public InclusionFlags DocumentedDefault(object native) =>
        new(native is UIKit.UIControl or UIKit.UILabel or UIKit.UITextField or UIKit.UITextView, false, 0);

    public void UnwindSemanticDelegate(object native) { }

    public void ApplyDeclared(object native, bool? inTree, bool? excluded)
    {
        if (native is not UIKit.UIView v) return;
        var leafFallback = false;
        if (inTree is { } element)
        {
            v.IsAccessibilityElement = element;
            // Mac Catalyst's image view ignores a stored false (B4); on a leaf, hiding the subtree hides the element.
            leafFallback = !element && v.IsAccessibilityElement && v.Subviews.Length == 0;
        }
        if (excluded is { } hidden) v.AccessibilityElementsHidden = hidden || leafFallback;
        else if (leafFallback) v.AccessibilityElementsHidden = true;
    }

    public void Isolate(object native)
    {
        if (native is UIKit.UIView v) v.AccessibilityElementsHidden = true;
    }
#elif ANDROID
    public InclusionFlags Read(object native) =>
        native is global::Android.Views.View v ? new(false, false, (int)v.ImportantForAccessibility) : default;

    public void Write(object native, InclusionFlags flags)
    {
        if (native is global::Android.Views.View v && (int)v.ImportantForAccessibility != flags.Importance)
            v.ImportantForAccessibility = (global::Android.Views.ImportantForAccessibility)flags.Importance;
    }

    public bool CanReadIntrinsic(object native) => true;

    public InclusionFlags DocumentedDefault(object native) => new(false, false, (int)global::Android.Views.ImportantForAccessibility.Auto);

    public void UnwindSemanticDelegate(object native)
    {
        if (native is not global::Android.Views.View view) return;
        Unwind(view);
        if (SemanticElement(view) is { } element && !ReferenceEquals(element, view)) Unwind(element);

        static void Unwind(global::Android.Views.View target)
        {
            if (AndroidX.Core.View.ViewCompat.GetAccessibilityDelegate(target) is not Microsoft.Maui.Platform.MauiAccessibilityDelegateCompat maui) return;
            maui.Handler = null;
            // Only MAUI's wrapper goes: a RecyclerView's or Controls' delegate inside it stays (B1). A raw null when it
            // wrapped none, since ViewCompat's null installs a blank delegate that keeps an Auto view important.
            if (maui.WrappedDelegate is { } wrapped) AndroidX.Core.View.ViewCompat.SetAccessibilityDelegate(target, wrapped);
            else target.SetAccessibilityDelegate(null);
        }
    }

    // MAUI's PlatformInterop.getSemanticPlatformElement (internal there): a SearchView's text field, a TextInputLayout's EditText.
    private static global::Android.Views.View? SemanticElement(global::Android.Views.View view) => view switch
    {
        AndroidX.AppCompat.Widget.SearchView search when search.Context is { } context
            => search.FindViewById(context.Resources?.GetIdentifier("search_src_text", "id", context.PackageName) ?? 0),
        Google.Android.Material.TextField.TextInputLayout layout => layout.EditText,
        _ => null,
    };

    public void ApplyDeclared(object native, bool? inTree, bool? excluded)
    {
        if (native is not global::Android.Views.View v) return;
        if (excluded == true) v.ImportantForAccessibility = global::Android.Views.ImportantForAccessibility.NoHideDescendants;
        else if (inTree is { } element)
            v.ImportantForAccessibility = element ? global::Android.Views.ImportantForAccessibility.Yes : global::Android.Views.ImportantForAccessibility.No;
    }

    public void Isolate(object native)
    {
        if (native is global::Android.Views.View v) v.ImportantForAccessibility = global::Android.Views.ImportantForAccessibility.NoHideDescendants;
    }
#elif WINDOWS
    // Spec 908: WinUI's inclusion is the element's AutomationProperties.AccessibilityView (Raw keeps it out of UI
    // Automation's control and content views), which MAUI's own IsInAccessibleTree mapping writes (Element.Windows.cs).
    // Importance carries the local value: -1 when unset (the control's own default), else the AccessibilityView.
    private static readonly Microsoft.UI.Xaml.DependencyProperty ViewProperty = Microsoft.UI.Xaml.Automation.AutomationProperties.AccessibilityViewProperty;

    public InclusionFlags Read(object native)
    {
        if (native is not Microsoft.UI.Xaml.UIElement e) return default;
        var local = e.ReadLocalValue(ViewProperty);
        var view = Microsoft.UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(e);
        return new(view != Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw, false,
            local == Microsoft.UI.Xaml.DependencyProperty.UnsetValue ? -1 : (int)view);
    }

    public void Write(object native, InclusionFlags flags)
    {
        if (native is not Microsoft.UI.Xaml.UIElement e) return;
        if (flags.Importance < 0)
        {
            if (e.ReadLocalValue(ViewProperty) != Microsoft.UI.Xaml.DependencyProperty.UnsetValue) e.ClearValue(ViewProperty);
        }
        else if ((int)Microsoft.UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(e) != flags.Importance
                 || e.ReadLocalValue(ViewProperty) == Microsoft.UI.Xaml.DependencyProperty.UnsetValue)
        {
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(e, (Microsoft.UI.Xaml.Automation.Peers.AccessibilityView)flags.Importance);
        }
    }

    public bool CanReadIntrinsic(object native) => true;

    public InclusionFlags DocumentedDefault(object native) => new(true, false, -1);

    public void UnwindSemanticDelegate(object native) { }

    // MAUI's own values: Content for in the tree, Raw for out. WinUI has no subtree hide (a Raw element's children are lifted
    // into the nearest included ancestor's view) and MAUI's Windows mapping ignores ExcludedWithChildren, so Reactor's
    // declared exclusion hides the subtree itself: every descendant goes Raw, descendants added later too (each layout pass
    // of the excluded element hides what it doesn't yet), and lifting the exclusion restores each descendant's prior local
    // value where the Raw is still Reactor's (spec 908 WX1).
    public void ApplyDeclared(object native, bool? inTree, bool? excluded)
    {
        if (native is not Microsoft.UI.Xaml.UIElement e) return;
        // A value the element's own declaration sets is its own: an ancestor's lifted exclusion doesn't restore over it.
        if (excluded == true || inTree is not null) s_hide.Claim(e);
        if (excluded == true || inTree == false)
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(e, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        else if (inTree == true)
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(e, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Content);
        if (excluded == true) ExcludeSubtree(e);
        else LiftSubtree(e);
    }

    private sealed class XamlTree : ISubtreeHost<Microsoft.UI.Xaml.UIElement>
    {
        public IEnumerable<Microsoft.UI.Xaml.UIElement> Children(Microsoft.UI.Xaml.UIElement node)
        {
            var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++)
                if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i) is Microsoft.UI.Xaml.UIElement child) yield return child;
        }

        public Microsoft.UI.Xaml.UIElement? Parent(Microsoft.UI.Xaml.UIElement node) =>
            Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node) as Microsoft.UI.Xaml.UIElement;

        public bool IsHidden(Microsoft.UI.Xaml.UIElement node) =>
            Microsoft.UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(node) == Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw;

        public object Local(Microsoft.UI.Xaml.UIElement node) =>
            node.ReadLocalValue(ViewProperty) is var local && local == Microsoft.UI.Xaml.DependencyProperty.UnsetValue ? SubtreeHide<Microsoft.UI.Xaml.UIElement>.Unset : local;

        public void Hide(Microsoft.UI.Xaml.UIElement node) =>
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(node, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);

        public void Restore(Microsoft.UI.Xaml.UIElement node, object prior)
        {
            if (ReferenceEquals(prior, SubtreeHide<Microsoft.UI.Xaml.UIElement>.Unset)) node.ClearValue(ViewProperty);
            else node.SetValue(ViewProperty, prior);
        }
    }

    private static readonly SubtreeHide<Microsoft.UI.Xaml.UIElement> s_hide = new(new XamlTree());
    private static readonly ConditionalWeakTable<Microsoft.UI.Xaml.FrameworkElement, EventHandler<object>> s_rehide = new();

    /// <summary>
    /// Spec 908 WCP6.1: the carousel's placement keeps its scroll viewer's whole subtree out of UI Automation through this one
    /// instance (its acquisitions, re-hidden at each layout pass, composing with the app's declared exclusions).
    /// </summary>
    internal static void ExcludeSubtreeOf(Microsoft.UI.Xaml.UIElement root) => ExcludeSubtree(root);

    /// <summary>Spec 908 WCP6.3–6.5: the placement's exclusion ends; each node's acquisition is restored while it holds.</summary>
    internal static void LiftSubtreeOf(Microsoft.UI.Xaml.UIElement root) => LiftSubtree(root);

    private static void ExcludeSubtree(Microsoft.UI.Xaml.UIElement root)
    {
        if (!s_hide.Exclude(root) || root is not Microsoft.UI.Xaml.FrameworkElement fe) return;
        // Descendants added later go Raw at the excluded element's next layout pass.
        var weakRoot = new WeakReference<Microsoft.UI.Xaml.UIElement>(root);
        EventHandler<object> onLayout = (_, _) =>
        {
            if (weakRoot.TryGetTarget(out var r)) s_hide.Rehide(r);
        };
        s_rehide.AddOrUpdate(fe, onLayout);
        fe.LayoutUpdated += onLayout;
    }

    private static void LiftSubtree(Microsoft.UI.Xaml.UIElement root)
    {
        if (!s_hide.Lift(root)) return;
        if (root is Microsoft.UI.Xaml.FrameworkElement fe && s_rehide.TryGetValue(fe, out var onLayout))
        {
            fe.LayoutUpdated -= onLayout;
            s_rehide.Remove(fe);
        }
    }

    public void Moved(IView view)
    {
        if (((view.Handler as IViewHandler)?.ContainerView ?? view.Handler?.PlatformView) is Microsoft.UI.Xaml.UIElement outer) s_hide.Reconcile(outer);
    }

    private static readonly ConditionalWeakTable<Microsoft.UI.Xaml.FrameworkElement, object> s_isolated = new();

    // A ghost leaves the tree for good: its whole subtree goes Raw, since WinUI would otherwise lift its children into the
    // control view of the nearest included ancestor; and natives added to it later (a reconnect during the exit, AX7) go
    // Raw at the next layout pass, until the ghost unloads.
    public void Isolate(object native)
    {
        if (native is not Microsoft.UI.Xaml.UIElement root) return;
        s_hide.HideAll(root);
        if (root is not Microsoft.UI.Xaml.FrameworkElement fe || s_isolated.TryGetValue(fe, out _)) return;
        s_isolated.AddOrUpdate(fe, new object());
        var weak = new WeakReference<Microsoft.UI.Xaml.FrameworkElement>(fe);
        EventHandler<object>? onLayout = null;
        Microsoft.UI.Xaml.RoutedEventHandler? onUnloaded = null;
        onLayout = (_, _) =>
        {
            if (weak.TryGetTarget(out var r)) s_hide.HideAll(r);
        };
        onUnloaded = (sender, _) =>
        {
            if (sender is not Microsoft.UI.Xaml.FrameworkElement r) return;
            r.LayoutUpdated -= onLayout;
            r.Unloaded -= onUnloaded;
            s_isolated.Remove(r);
        };
        fe.LayoutUpdated += onLayout;
        fe.Unloaded += onUnloaded;
    }
#else
    public InclusionFlags Read(object native) => default;

    public void Write(object native, InclusionFlags flags) { }

    public bool CanReadIntrinsic(object native) => true;

    public InclusionFlags DocumentedDefault(object native) => default;

    public void UnwindSemanticDelegate(object native) { }

    public void ApplyDeclared(object native, bool? inTree, bool? excluded) { }

    public void Isolate(object native) { }
#endif
}
