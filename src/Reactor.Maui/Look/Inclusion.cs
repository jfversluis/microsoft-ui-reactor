using System.Runtime.CompilerServices;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>A native view's inclusion flags: iOS's element and hidden flags; Android's raw importance.</summary>
internal readonly record struct InclusionFlags(bool Element, bool Hidden, int Importance);

/// <summary>What an intrinsic is remembered by (spec 071 §4.4.2 AX5, B3): registry, managed type, handler and native type.</summary>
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

    /// <summary>Layer 3: each declared flag on its own (and Mac Catalyst's leaf fallback, B4).</summary>
    void ApplyDeclared(object native, bool? inTree, bool? excluded);

    /// <summary>A ghost's isolation (spec 071 §3.4.5 E9), written again whenever its native maps semantics (AX7).</summary>
    void Isolate(object native);
}

/// <summary>
/// Inclusion in three layers per native (spec 071 §4.4.2 AX5–AX7): the intrinsic, MAUI's semantic promotion recomputed,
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
        // The native's flags are still its intrinsic: nothing mapped semantics into it nor declared anything.
        public bool Clean;
        public bool Exiting;
    }

    private static readonly ConditionalWeakTable<IView, State> States = new();
    // Per UI thread (the seam only runs there); tests on parallel threads get their own.
    [ThreadStatic] private static Dictionary<InclusionKind, InclusionFlags>? t_kinds;
    private static Dictionary<InclusionKind, InclusionFlags> Kinds => t_kinds ??= [];
    private static bool s_installed;

    [ThreadStatic] private static IInclusionPort? t_port;

    /// <summary>The platform port; tests replace it.</summary>
    internal static IInclusionPort Port { get => t_port ??= new PlatformInclusionPort(); set => t_port = value; }

    /// <summary>Called for each enforcement step ("intrinsic", "declared", "isolate") with its view; for tests.</summary>
    [ThreadStatic] internal static Action<string, IView>? Observer;

    // The handler whose Semantics mapping the seam is running: a concrete mapper's seam wraps the view mapper's (below), and
    // the inner one only passes through.
    [ThreadStatic] private static IElementHandler? t_mapping;

    /// <summary>
    /// Installs the seam, once (AX6): around the <c>Semantics</c> key of MAUI's view mapper, and of the concrete mappers of
    /// the handlers Reactor renders with. A concrete mapper caches what it resolved through its chain, so one that has
    /// already mapped a view would never see a change to the view mapper alone. Called when the first root mounts.
    /// </summary>
    internal static void EnsureInstalled()
    {
        if (s_installed) return;
        s_installed = true;
        Install(Mappers());
    }

    /// <summary>Wraps each mapper's <c>Semantics</c> key; the re-entrancy guard makes a pass through two wraps run once.</summary>
    internal static void Install(IEnumerable<IPropertyMapper> mappers)
    {
        foreach (var mapper in mappers)
            ((IPropertyMapper<IElement, IElementHandler>)mapper).ModifyMapping<IView, IViewHandler>(nameof(IView.Semantics), Seam);
    }

    internal static IEnumerable<IPropertyMapper> Mappers() =>
    [
        ViewHandler.ViewMapper,
        LabelHandler.Mapper, ButtonHandler.Mapper, EntryHandler.Mapper, EditorHandler.Mapper, ImageHandler.Mapper,
        ImageButtonHandler.Mapper, CheckBoxHandler.Mapper, SwitchHandler.Mapper, SliderHandler.Mapper, StepperHandler.Mapper,
        ProgressBarHandler.Mapper, ActivityIndicatorHandler.Mapper, LayoutHandler.Mapper, BorderHandler.Mapper,
        ContentViewHandler.Mapper, ScrollViewHandler.Mapper, PickerHandler.Mapper, DatePickerHandler.Mapper,
        TimePickerHandler.Mapper, SearchBarHandler.Mapper, RadioButtonHandler.Mapper, ShapeViewHandler.Mapper,
        GraphicsViewHandler.Mapper, RefreshViewHandler.Mapper, SwipeViewHandler.Mapper, IndicatorViewHandler.Mapper,
        WebViewHandler.Mapper, DirectLabelHandler.DirectMapper,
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
        if (ReferenceEquals(t_mapping, handler))
        {
            previous?.Invoke(handler, view);
            return;
        }
        var outer = t_mapping;
        t_mapping = handler;
        try
        {
            Before(handler, view);
            previous?.Invoke(handler, view);
            After(handler, view);
        }
        finally
        {
            t_mapping = outer;
        }
    }

    /// <summary>
    /// Called by both registries before they write a semantic or inclusion change: a view starts taking part once it
    /// declares inclusion or Reactor clears its semantics.
    /// </summary>
    internal static void Prepare(IView view, ViewModifiers previous, ViewModifiers next, bool mounting)
    {
        if (!States.TryGetValue(view, out var state))
        {
            var hadSemantics = HasSemantics(previous);
            var clears = hadSemantics && !HasSemantics(next);
            if (next.IsInAccessibleTree is null && next.ExcludedWithChildren is null && !clears) return;
            EnsureInstalled();
            state = new State
            {
                // An existing native that never had semantics or a declaration still shows its intrinsic.
                Native = mounting ? null : view.Handler?.PlatformView,
                Clean = mounting || !hadSemantics,
            };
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

    private static bool HasSemantics(ViewModifiers m) =>
        m.SemanticDescription is not null || m.SemanticHint is not null || m.SemanticHeadingLevel is not null;

    // Layers 1 and 2's preparation, before MAUI maps Semantics: the intrinsic written, Android's wrapper unwound.
    internal static void Before(IViewHandler handler, IView view)
    {
        if (handler.PlatformView is not { } native) return;
        if (!States.TryGetValue(view, out var state))
        {
            Record(handler, view, native);
            return;
        }
        if (!ReferenceEquals(native, state.Native))
        {
            // A new native (a connect, a reconnect, a replacement): its own flags are its intrinsic until written.
            state.Native = native;
            state.Intrinsic = null;
            state.Clean = true;
        }
        if (state.Exiting) return;
        var port = Port;
        var kind = new InclusionKind(view is DirectView, view.GetType(), handler.GetType(), native.GetType());
        if (state.Intrinsic is null || state.FromDefault)
        {
            if (state.Clean && port.CanReadIntrinsic(native))
            {
                var read = port.Read(native);
                state.Intrinsic = read;
                state.FromDefault = false;
                Kinds[kind] = read;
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
        state.Clean = false;
        Observer?.Invoke("intrinsic", view);
        port.Write(native, state.Intrinsic!.Value);
        port.UnwindSemanticDelegate(native);
    }

    // A clean native of a kind the table hasn't seen gives the kind's intrinsic, read before MAUI maps its semantics (on
    // Android at its connect; on Apple once it is in a window). One lookup per mapping once the kind is known.
    private static void Record(IViewHandler handler, IView view, object native)
    {
        var kind = new InclusionKind(view is DirectView, view.GetType(), handler.GetType(), native.GetType());
        if (Kinds.ContainsKey(kind) || view.Semantics is { } s && (s.Description is not null || s.Hint is not null || s.HeadingLevel != SemanticHeadingLevel.None))
            return;
        var port = Port;
        if (port.CanReadIntrinsic(native)) Kinds[kind] = port.Read(native);
    }

    // Layer 3, after MAUI's promotion; a ghost's isolation instead.
    internal static void After(IViewHandler handler, IView view)
    {
        if (!States.TryGetValue(view, out var state)) return;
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
        Observer?.Invoke("declared", view);
        port.ApplyDeclared(native, state.InTree, state.Excluded);
    }

    /// <summary>The kind table's entry; for tests.</summary>
    internal static InclusionFlags? KnownIntrinsic(InclusionKind kind) => Kinds.TryGetValue(kind, out var flags) ? flags : null;

    internal static void ResetForTests() => Kinds.Clear();
}

/// <summary>UIKit's element and hidden flags; Android's importance and MAUI's semantic delegate.</summary>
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

    public bool CanReadIntrinsic(object native) => native is UIKit.UIView { Window: not null };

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
