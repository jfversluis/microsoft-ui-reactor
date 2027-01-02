using System.Runtime.CompilerServices;
using Microsoft.Maui.Layouts;
using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Base of the Controls handlers: creates the view, then applies the control's own properties
/// and the shared <see cref="ViewModifiers"/>. Subclasses only describe their control.
/// </summary>
internal abstract class ViewHandler<TElement, TView> : Reactor.Hosting.IElementHandler<TElement, TView>
    where TElement : ViewElement
    where TView : View
{
    public TView Mount(HandlerContext<TElement> context, TElement element)
    {
        var view = Create(context, element);
        Apply(context, view, null, element);
        ViewApplier.Apply(context, view, null, element.Modifiers, mounting: true);
        AfterModifiers(context, view, element);
        return view;
    }

    public void Update(HandlerContext<TElement> context, TElement oldElement, TElement newElement, TView control)
    {
        Apply(context, control, oldElement, newElement);
        ViewApplier.Apply(context, control, oldElement.Modifiers, newElement.Modifiers, mounting: false);
        AfterModifiers(context, control, newElement);
    }

    /// <summary>Runs after the shared modifiers are applied, for a value the control derives from both.</summary>
    protected virtual void AfterModifiers(HandlerContext<TElement> context, TView view, TElement element) { }

    public virtual void Unmount(TView control) { }

    /// <summary>Whether the new element can update the mounted view; <c>false</c> remounts it.</summary>
    public virtual bool CanUpdate(TElement oldElement, TElement newElement) => true;

    public virtual IChildrenStrategy<TElement, TView>? Children => null;

    /// <summary>Creates the view and subscribes its events. Events invoke callbacks through <c>context.Live</c>.</summary>
    protected abstract TView Create(HandlerContext<TElement> context, TElement element);

    /// <summary>Applies the control's own properties. <paramref name="previous"/> is <c>null</c> on mount.</summary>
    protected abstract void Apply(HandlerContext<TElement> context, TView view, TElement? previous, TElement next);
}

/// <summary>Property-writing helpers shared by the handlers.</summary>
internal static class Props
{
    [ThreadStatic] private static Action<BindableObject, BindableProperty>? t_written;

    /// <summary>Called for each write a handler issues through these helpers (spec 905 §3.1's attempted writes); for tests.</summary>
    internal static Action<BindableObject, BindableProperty>? Written { get => t_written; set => t_written = value; }

    [ThreadStatic] private static bool t_takingBack;

    /// <summary>
    /// PR #28 V4: set while Reactor takes back what a previous declaration wrote (a retained view leaving, a view another
    /// node takes over). A property is then cleared only while it still holds what Reactor wrote: a value the app wrote
    /// since stays. (A binding lives in another layer of the property, which a clear never removes.)
    /// </summary>
    internal static bool TakingBack { get => t_takingBack; set => t_takingBack = value; }

    /// <summary>Sets a property, recorded by a takeover's journal while one records (PR #28 N6).</summary>
    internal static void Write(BindableObject target, BindableProperty property, object? value)
    {
        if (TakeOverJournal.For(target) is not { } journal)
        {
            target.SetValue(property, value);
            return;
        }
        // J2: recorded before the write, so a write whose change notification throws is still undone.
        var entry = journal.Record(target, property);
        try
        {
            target.SetValue(property, value);
        }
        finally
        {
            journal.Written(entry, target.GetValue(property));
        }
    }

    /// <summary>Clears a property, recorded by a takeover's journal while one records (PR #28 N6).</summary>
    internal static void Clear(BindableObject target, BindableProperty property)
    {
        if (TakeOverJournal.For(target) is not { } journal)
        {
            target.ClearValue(property);
            return;
        }
        var entry = journal.Record(target, property);
        try
        {
            target.ClearValue(property);
        }
        finally
        {
            journal.Written(entry, target.GetValue(property));
        }
    }

    /// <summary>Writes a changed value, or clears the property back to its default when it was unset.</summary>
    public static void Set<T>(BindableObject target, BindableProperty property, T? previous, T? next) where T : struct
    {
        if (Nullable.Equals(previous, next)) return;
        if (next is null && t_takingBack && !(target.GetValue(property) is T current && previous is { } wrote && current.Equals(wrote))) return;
        t_written?.Invoke(target, property);
        if (next is { } value) Write(target, property, value);
        else Clear(target, property);
    }

    /// <summary>Reference-type variant of <see cref="Set{T}(BindableObject, BindableProperty, T?, T?)"/>, compared with <see cref="object.Equals(object?, object?)"/>.</summary>
    public static void SetRef<T>(BindableObject target, BindableProperty property, T? previous, T? next) where T : class
    {
        if (Equals(previous, next)) return;
        if (next is null && t_takingBack && !Equals(target.GetValue(property), previous)) return;
        if (next is not null) Write(target, property, next);
        else Clear(target, property);
    }

    /// <summary>Applies the shared text settings of a <see cref="TextViewElement"/>.</summary>
    /// <remarks>Every Controls text control shares the same font and text-color bindable properties.</remarks>
    public static void ApplyText(BindableObject view, TextViewElement? previous, TextViewElement next)
    {
        Set(view, Label.FontSizeProperty, previous?.FontSize, next.FontSize);
        Set(view, Label.FontAttributesProperty, previous?.FontAttributes, next.FontAttributes);
        SetRef(view, Label.FontFamilyProperty, previous?.FontFamily, next.FontFamily);
        SetRef(view, Label.TextColorProperty, previous?.TextColor, next.TextColor);
        Set(view, Label.CharacterSpacingProperty, previous?.CharacterSpacing, next.CharacterSpacing);
    }

    /// <summary>
    /// Whether two image sources show the same image (spec 904 §4.6). Factories create a new source on
    /// every render, so reference equality would reload the image each time.
    /// </summary>
    public static bool SameImage(ImageSource? a, ImageSource? b) => ImageSources.Same(a, b);

    /// <summary>Writes a changed brush (compared by value), or clears the property when there is none.</summary>
    public static void SetBrush(BindableObject target, BindableProperty property, Brush? previous, Brush? next)
    {
        if (BrushComparer.Instance.Equals(previous, next)) return;
        if (BrushComparer.Normalize(next) is null && t_takingBack
            && !BrushComparer.Instance.Equals(target.GetValue(property) as Brush, BrushComparer.Normalize(previous))) return;
        WriteBrush(target, property, next);
    }

    /// <summary>Writes a brush, or clears the property for <c>null</c> and <see cref="Brush.Default"/>.</summary>
    public static void WriteBrush(BindableObject target, BindableProperty property, Brush? brush)
    {
        if (BrushComparer.Normalize(brush) is { } value) Write(target, property, value);
        else Clear(target, property);
    }

    public static void SetImage(BindableObject target, BindableProperty property, ImageSource? previous, ImageSource? next, bool mounting)
    {
        if (!mounting && SameImage(previous, next)) return;
        if (next is not null) Write(target, property, next);
        else if (!mounting) Clear(target, property);
    }

    private static readonly ConditionalWeakTable<IView, DirectViewHost> Wrappers = new();

    /// <summary>
    /// Controls-only slots (page, scroll view or border content) take a <see cref="View"/>. A view
    /// from another renderer, such as a direct view, is hosted in a Grid that is reused for it.
    /// </summary>
    public static View AsView(object native) =>
        native as View ?? Wrappers.GetValue((IView)native, static view =>
        {
            var wrapper = DirectViewHost.Create();
            Direct.BridgeTopology.SyncLayout(wrapper, (object[])[view]);
            return wrapper;
        });
}

/// <summary>Applies <see cref="ViewModifiers"/> to a Controls view.</summary>
internal static class ViewApplier
{


    // mounting is explicit: an update can pass null modifiers too (an element without any), so a null
    // previous doesn't mean a mount.
    public static void Apply<TElement>(HandlerContext<TElement> context, View view, ViewModifiers? previous, ViewModifiers? next, bool mounting)
        where TElement : ViewElement
    {
        var n = next ?? ViewModifiers.Empty;
        var owner = mounting ? MountRecords.Previous(view, context.Node) : null;
        // PR #28 N5–N7: a takeover from a live owner is journaled until the engine has the mount, so a mount that throws
        // (in the configuration, the hook or the handler's own code) leaves the owner's view as it was.
        var journal = owner is not null && ReferenceEquals(MountRecords.Owner(view), owner) ? TakeOverJournal.Begin(owner, context.Node, view) : null;
        if (mounting) context.Node.ModifiersApplied = true;
        // PR #31 M2: a first mount (no owner to give the view back to) that fails takes back the behaviors it attached, so
        // an app-owned view, which outlives the failed mount, keeps none of them.
        if (mounting && journal is null && n.Behaviors is not null) ReactorBehaviors.BeginMount(context.Node, view);
        ApplyModifiers(context.Node, view, previous ?? ViewModifiers.Empty, n, mounting);
        // Spec 907 BH1: a view taken over (a move) by a declaration without behaviors loses the previous owner's.
        if (owner is not null && n.Behaviors is null) ReactorBehaviors.DetachAll(view);
        // PR #28 V2/N1: a view another node applied its modifiers to (a move, in either order) loses what only that node
        // declared, here, before this declaration's configuration and mount hook, which keep the last word.
        if (owner is { ModifiersApplied: true })
            TakeBack(context.Node, view, (owner.Applied as ViewElement)?.Modifiers ?? ViewModifiers.Empty, n);
        journal?.EndRecording();
        n.Configure?.Invoke(view);
        // Spec 907 OM1: once per native, after the modifiers (Configure included) and before a descriptor wires events.
        if (mounting) n.OnMount?.Invoke(view);
    }

    /// <summary>
    /// Takes back everything <paramref name="previous"/> wrote (a retained view leaving Reactor, PR #28's review): the
    /// properties it set are cleared, its recognizers removed, and its tooltip, menu and keyboard-order declarations end.
    /// </summary>
    public static void Clear(Node node, View view, ViewModifiers? previous)
    {
        if (previous is null) return;
        TakeBack(node, view, previous, ViewModifiers.Empty);
    }

    /// <summary>
    /// PR #28 V2: <paramref name="node"/> mounted the view <paramref name="previous"/> applied its modifiers to (a move, in
    /// either order). Its own modifiers were applied as on a fresh view, so what only the previous owner declared (a margin,
    /// a grid cell, a recognizer, a menu, a keyboard-order declaration) is taken back, by a diff from the previous owner's.
    /// </summary>
    public static void HandOver(Node previous, Node node, View view)
    {
        var p = (previous.Applied as ViewElement)?.Modifiers ?? ViewModifiers.Empty;
        var n = node.ModifiersApplied ? (node.Applied as ViewElement)?.Modifiers ?? ViewModifiers.Empty : ViewModifiers.Empty;
        TakeBack(node, view, p, n);
    }

    /// <summary>The engine has <paramref name="node"/>'s mount: its takeover, if any, stands.</summary>
    internal static void MountSucceeded(Node node)
    {
        TakeOverJournal.Succeeded(node);
        List<Exception>? none = null;
        ReactorBehaviors.EndMount(node, failed: false, ref none);
    }

    /// <summary><paramref name="node"/>'s mount threw (PR #28 N5–N7): its takeover's journal is undone.</summary>
    internal static List<Exception>? MountFailed(Node node)
    {
        var errors = TakeOverJournal.Failed(node);
        ReactorBehaviors.EndMount(node, failed: true, ref errors);
        return errors;
    }

    /// <summary>Whether a take-back may clear a value: only while it still holds what Reactor wrote (PR #28 V4, N2).</summary>
    private static bool MayTakeBack<T>(T current, T wrote) => !Props.TakingBack || EqualityComparer<T>.Default.Equals(current, wrote);

    private static void TakeBack(Node node, View view, ViewModifiers p, ViewModifiers n)
    {
        var was = Props.TakingBack;
        Props.TakingBack = true;
        try
        {
            ApplyModifiers(node, view, p, n, mounting: false);
        }
        finally
        {
            Props.TakingBack = was;
        }
    }

    private static void ApplyModifiers(Node node, View view, ViewModifiers p, ViewModifiers n, bool mounting)
    {
        if (!ReferenceEquals(p, n))
        {
            if (mounting) { if (n.AutomationId is { } automationId) view.AutomationId = automationId; }
            else if (!Props.TakingBack) AutomationIds.WarnIfChanged(view, p.AutomationId, n.AutomationId, "View.AutomationId");

            Props.Set(view, View.MarginProperty, p.Margin, n.Margin);
            Props.Set(view, VisualElement.WidthRequestProperty, p.Width, n.Width);
            Props.Set(view, VisualElement.HeightRequestProperty, p.Height, n.Height);
            Props.Set(view, VisualElement.MinimumWidthRequestProperty, p.MinWidth, n.MinWidth);
            Props.Set(view, VisualElement.MinimumHeightRequestProperty, p.MinHeight, n.MinHeight);
            Props.Set(view, VisualElement.MaximumWidthRequestProperty, p.MaxWidth, n.MaxWidth);
            Props.Set(view, VisualElement.MaximumHeightRequestProperty, p.MaxHeight, n.MaxHeight);
            Props.Set(view, View.HorizontalOptionsProperty, p.HorizontalOptions, n.HorizontalOptions);
            Props.Set(view, View.VerticalOptionsProperty, p.VerticalOptions, n.VerticalOptions);

            Props.Set(view, Microsoft.Maui.Controls.Grid.RowProperty, p.GridRow, n.GridRow);
            Props.Set(view, Microsoft.Maui.Controls.Grid.ColumnProperty, p.GridColumn, n.GridColumn);
            Props.Set(view, Microsoft.Maui.Controls.Grid.RowSpanProperty, p.GridRowSpan, n.GridRowSpan);
            Props.Set(view, Microsoft.Maui.Controls.Grid.ColumnSpanProperty, p.GridColumnSpan, n.GridColumnSpan);
            Props.Set(view, Microsoft.Maui.Controls.FlexLayout.GrowProperty, p.FlexGrow, n.FlexGrow);
            Props.Set(view, Microsoft.Maui.Controls.FlexLayout.ShrinkProperty, p.FlexShrink, n.FlexShrink);
            Props.Set(view, Microsoft.Maui.Controls.FlexLayout.BasisProperty, p.FlexBasis, n.FlexBasis);
            Props.Set(view, Microsoft.Maui.Controls.FlexLayout.AlignSelfProperty, p.FlexAlignSelf, n.FlexAlignSelf);
            Props.Set(view, Microsoft.Maui.Controls.AbsoluteLayout.LayoutBoundsProperty, p.AbsoluteBounds, n.AbsoluteBounds);
            Props.Set(view, Microsoft.Maui.Controls.AbsoluteLayout.LayoutFlagsProperty, p.AbsoluteFlags, n.AbsoluteFlags);

            Props.SetRef(view, VisualElement.BackgroundColorProperty, p.BackgroundColor, n.BackgroundColor);
            Props.SetBrush(view, VisualElement.BackgroundProperty, p.Background, n.Background);
            Props.Set(view, VisualElement.OpacityProperty, p.Opacity, n.Opacity);
            Props.Set(view, VisualElement.IsVisibleProperty, p.IsVisible, n.IsVisible);
            Props.Set(view, VisualElement.IsEnabledProperty, p.IsEnabled, n.IsEnabled);
            Props.Set(view, VisualElement.RotationProperty, p.Rotation, n.Rotation);
            Props.Set(view, VisualElement.ScaleProperty, p.Scale, n.Scale);
            Props.Set(view, VisualElement.TranslationXProperty, p.TranslationX, n.TranslationX);
            Props.Set(view, VisualElement.TranslationYProperty, p.TranslationY, n.TranslationY);
            Props.Set(view, VisualElement.ZIndexProperty, p.ZIndex, n.ZIndex);
            Props.SetRef(view, VisualElement.ShadowProperty, p.Shadow, n.Shadow);
            Props.SetRef(view, VisualElement.ClipProperty, p.Clip, n.Clip);
            Props.Set(view, VisualElement.InputTransparentProperty, p.InputTransparent, n.InputTransparent);
            Props.SetRef(view, NavigableElement.StyleProperty, p.Style, n.Style);
            if (!SameClasses(p.StyleClass, n.StyleClass) && (n.StyleClass is not null || !Props.TakingBack || SameClasses(view.StyleClass?.ToArray(), p.StyleClass)))
                WriteClasses(view, n.StyleClass ?? []);

            var semanticsChanged = p.SemanticDescription != n.SemanticDescription || p.SemanticHint != n.SemanticHint
                || p.SemanticHeadingLevel != n.SemanticHeadingLevel;
            var inclusionChanged = p.IsInAccessibleTree != n.IsInAccessibleTree || p.ExcludedWithChildren != n.ExcludedWithChildren;
            if (semanticsChanged || inclusionChanged) Inclusion.Prepare(view, p, n, mounting);
            if (p.SemanticDescription != n.SemanticDescription && (n.SemanticDescription is not null || MayTakeBack(SemanticProperties.GetDescription(view), p.SemanticDescription)))
                Props.Write(view, SemanticProperties.DescriptionProperty, n.SemanticDescription);
            if (p.SemanticHint != n.SemanticHint && (n.SemanticHint is not null || MayTakeBack(SemanticProperties.GetHint(view), p.SemanticHint)))
                Props.Write(view, SemanticProperties.HintProperty, n.SemanticHint);
            if (p.SemanticHeadingLevel != n.SemanticHeadingLevel
                && (n.SemanticHeadingLevel is not null || MayTakeBack(SemanticProperties.GetHeadingLevel(view), p.SemanticHeadingLevel ?? SemanticHeadingLevel.None)))
            {
                // Never cleared: with nothing else set, MAUI's Semantics would be null and the platform would keep the
                // heading (spec 905 §4.4.2 AX2). None is what a fresh view reads.
                Props.Written?.Invoke(view, SemanticProperties.HeadingLevelProperty);
                Props.Write(view, SemanticProperties.HeadingLevelProperty, n.SemanticHeadingLevel ?? SemanticHeadingLevel.None);
            }
            if (!semanticsChanged && inclusionChanged) Inclusion.Enforce(view);

            Props.Set(view, VisualElement.FlowDirectionProperty, p.FlowDirection, n.FlowDirection);
            if (!mounting && p.FlowDirection != n.FlowDirection) FlowRepair.AfterDeclaredChange(view);

            ApplyGestures(node, view, p, n);
            // Tooltips, context menus and the keyboard order (spec 906 §7), on both registries.
            Desktop.Apply(node, view, p, n);
        }
        // Spec 907 §4.1: before the configuration and the mount hook, which see them. Outside the guard above: shared
        // modifiers (`template with { … }`) still run the updates, which can read anything (PR #31 M1). Kept per native: a
        // take-back leaves them to the pass end, which detaches them only if no node mounts the view then (BH3).
        if (!Props.TakingBack && (p.Behaviors is not null || n.Behaviors is not null)) ReactorBehaviors.Reconcile(view, n.Behaviors, update: true);
    }

    private static void WriteClasses(View view, string[] classes)
    {
        if (TakeOverJournal.For(view) is not { } journal)
        {
            view.StyleClass = classes;
            return;
        }
        var entry = journal.RecordClasses(view);
        try
        {
            view.StyleClass = classes;
        }
        finally
        {
            journal.Written(entry, TakeOverJournal.ClassesOf(view));
        }
    }

    private static bool SameClasses(string[]? a, string[]? b) =>
        ReferenceEquals(a, b) || (a is not null && b is not null && a.AsSpan().SequenceEqual(b));

    // Recognizers are added once and read the current element when they fire, so a re-render
    // that only swaps the callback does not touch the view.
    private static void ApplyGestures(Node node, View view, ViewModifiers p, ViewModifiers n)
    {
        if (p.OnTap is null && n.OnTap is null && p.OnSwipe is null && n.OnSwipe is null
            && !Interaction.Has(p) && !Interaction.Has(n) && Interaction.StateOf(view) is null)
            return;
        UpdateGestures(node, view, p, n);
    }

    // Apart from ApplyGestures so that a view without gestures allocates nothing: the recognizers' callbacks capture
    // the parameters, and a closure over parameters is allocated on entry to the method that declares them.
    private static void UpdateGestures(Node node, View view, ViewModifiers p, ViewModifiers n)
    {
        var port = InteractionPort.Current;
        var state = Interaction.Track(node, view);

        if (n.OnTap is not null && state.Tap is null)
        {
            state.Tap = NewTap();
            Interaction.AddTap(node, view, state, state.Tap, port);
        }
        else if (n.OnTap is null && state.Tap is not null)
        {
            var removed = state.Tap;
            Interaction.RemoveRecognizer(node, view, removed);
            state.Tap = null;
            Interaction.AfterTapRemovedDeferred(node, view, state, removed, port);
        }
        // Written only when it changes: a bindable property's write boxes the value.
        if (state.Tap is { } current && current.NumberOfTapsRequired != (n.TapCount ?? 1)) current.NumberOfTapsRequired = n.TapCount ?? 1;

        if (n.OnSwipe is not null && state.Swipes is null)
        {
            state.Swipes = NewSwipes();
            foreach (var swipe in state.Swipes) Interaction.AddRecognizer(node, view, swipe);
        }
        else if (n.OnSwipe is null && state.Swipes is not null)
        {
            foreach (var swipe in state.Swipes) Interaction.RemoveRecognizer(node, view, swipe);
            state.Swipes = null;
        }

        // MAUI's pan, WinUI's pan, pointer, pinch, drag and drop (spec 906 §3.3).
        Interaction.Apply(node, view, p, n);
    }

    // The tap's and swipes' callbacks are static: they read the element of the node that mounts the sender now (the
    // view's interaction state), so a view another node re-hosts (a retained view, PR #28 H6) runs that node's callbacks.
    private static TapGestureRecognizer NewTap()
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += static (sender, _) =>
        {
            using var dispatch = Interaction.Dispatch();
            Interaction.LiveModifiersOf(sender as View)?.OnTap?.Invoke();
        };
        return tap;
    }

    private static readonly SwipeDirection[] s_swipeDirections = [SwipeDirection.Left, SwipeDirection.Right, SwipeDirection.Up, SwipeDirection.Down];

    private static SwipeGestureRecognizer[] NewSwipes()
    {
        var swipes = new SwipeGestureRecognizer[4];
        for (var i = 0; i < swipes.Length; i++)
        {
            var swipe = new SwipeGestureRecognizer { Direction = s_swipeDirections[i] };
            swipe.Swiped += static (sender, e) =>
            {
                using var dispatch = Interaction.Dispatch();
                Interaction.LiveModifiersOf(sender as View)?.OnSwipe?.Invoke(e.Direction);
            };
            swipes[i] = swipe;
        }
        return swipes;
    }
}

/// <summary>
/// The Grid that hosts a direct view in a Controls-only slot (page, scroll view or border content). A stock Grid in
/// enumeration: its logical child is the direct view's bridge, which represents the view (spec 905 §2.11.1 rule 3).
/// Plain MAUI has no node here, so app styles never reach it (rule 11).
/// </summary>
internal sealed class DirectViewHost : Grid
{
    private DirectViewHost() => Resources = Direct.StyleShields.NodeDictionary(typeof(DirectViewHost));

    public static DirectViewHost Create()
    {
        Direct.StyleShields.EnsureConstructorShield(typeof(DirectViewHost));
        return new DirectViewHost();
    }
}

#if IOS || MACCATALYST
/// <summary>
/// iOS and Mac Catalyst (spec 905 §4.12.3 deviation 19, the nested-list hang): what Core Animation's next commit may still
/// lay out after a view is disconnected stays reachable until then. The disconnect leaves the view's native detached but
/// marked for layout, and the commit lays it out with what it reaches:
/// <list type="bullet">
/// <item>the native it sat in (a direct view's host Grid, which nothing else keeps once the view is gone): had its
/// managed peer been collected, MAUI's safe-area walk from the view (<c>UIView.Superview</c>) couldn't marshal it;</item>
/// <item>the removed view and its visual-tree descendants: MAUI's items controllers reach their view through a weak
/// reference, and a removed inner list collected before that commit threw from its controller's layout
/// (<c>StructuredItemsViewController2.ViewWillLayoutSubviews</c> reads <c>ItemsView.Header</c>);</item>
/// <item>their handlers, which keep what the natives call back into: an items view's controller is a generic type,
/// whose managed peer can't be constructed again, so its layout callback couldn't be marshaled once the peer was
/// collected (the nested fixture's laid-out detached lists, PR #43's review).</item>
/// </list>
/// Either exception lands in AppKit's commit observer on Mac Catalyst, which spins (CI:
/// CollectionView_Nested_InnerListsLeaveTheOuterRows). The holds of one turn form a batch, released by a main-queue block
/// queued from a block queued at its first hold: each held object outlives at least two main-queue dispatches after its
/// hold. That is what is guaranteed, not a commit boundary: UIKit's commit runs at the end of the run-loop turn (iOS) or
/// from its update cycle (Mac Catalyst), and the two dispatches span it in every measured run (the nested fixture's
/// forced collections, flake ledger round 3), but no API orders a main-queue block after a given commit. A hold after
/// the batch's first dispatch starts a new batch, so a later removal never rides on an expiring one.
/// </summary>
internal static class ReleasedPeers
{
    private static List<object>? s_batch;

    public static void Hold(IView view)
    {
        var mode = ReleasedPeersSeams.Mode;
        if (mode == ReleasedHold.None || view.Handler?.PlatformView is not UIKit.UIView native) return;
        var batch = s_batch;
        if (batch is null)
        {
            s_batch = batch = [];
            var opened = batch;
            // The first dispatch closes the batch (a later hold starts its own); the second lets it go.
            // DIAG MUTANT (not for merge): the pre-review shared batch, released two dispatches after its FIRST hold.
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
                CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
                {
                    if (ReferenceEquals(s_batch, opened)) s_batch = null;
                }));
        }
        batch.Add(native);
        // The superview read by handle: a host whose peer is already gone has nothing left to hold.
        if (ObjCRuntime.Runtime.TryGetNSObject(NativeCell.Superview(native.Handle)) is { } host) batch.Add(host);
        if (mode != ReleasedHold.Full) return;
        // Their handlers too, read before the disconnect clears them: a handler keeps what its native calls back into (an
        // items view's generic controller, whose peer can't be constructed again once collected).
        batch.Add(view);
        if (view.Handler is { } own) batch.Add(own);
        if (view is IVisualTreeElement tree)
        {
            foreach (var descendant in tree.GetVisualTreeDescendants())
            {
                batch.Add(descendant);
                if (descendant is IView { Handler: { } handler }) batch.Add(handler);
            }
        }
    }
}

/// <summary>What <see cref="ReleasedPeers"/> holds: the product's <see cref="Full"/>, or a device test's mutant.</summary>
internal enum ReleasedHold
{
    /// <summary>The natives, their hosts, the views, their descendants and their handlers.</summary>
    Full,
    /// <summary>The natives and their hosts only (the items view's NRE returns).</summary>
    Natives,
    /// <summary>Nothing (the host's marshal failure returns too).</summary>
    None,
}

/// <summary>Test seam: the nested-list fixture's mutants.</summary>
internal static class ReleasedPeersSeams
{
    internal static ReleasedHold Mode { get; set; }
}
#endif

/// <summary>What happens to a view once Reactor has removed it.</summary>
internal static class RemovedViews
{
    /// <summary>
    /// Disconnects a removed view's handlers, with its subtree. MAUI keeps them otherwise, and some
    /// views stay subscribed to app-wide events: on Android a theme change then reached a removed
    /// <c>SearchBar</c>'s released native views and crashed (SIGSEGV in
    /// <c>SearchBarHandler.MapPlaceholderColor</c>). As MAUI does for a popped page, a view that is
    /// still loaded (still animating out, for example) is disconnected when it unloads.
    /// <c>HandlerDisconnectPolicy.Manual</c> opts a view out. Pages are left to MAUI, which
    /// disconnects a page, and its content, once it has been popped.
    /// </summary>
    public static void Release(object native)
    {
        // A leased drag source inside is skipped by MAUI's walk and released by its session's terminal (spec 906 DD5).
        DragSessions.NoteRelease(native);
        // Context menus retired, the keyboard order told, a page's menu-bar build retired (spec 906 CX3, KO4, MB4).
        Desktop.Released(native);
        if (native is Page || native is not IView { Handler: not null } view) return;
        if (view is VisualElement loaded && IsLoaded(loaded))
        {
            // Spec 907 OW2, the deferred path: a node that mounts the view again before it unloads (a move whose new
            // parent keeps it in the window, Android's Unloaded/Loaded flicker) owns it now, and the disconnect is dropped.
            AtNextUnloaded(loaded, () =>
            {
                if (!MountRecords.MayRelease(loaded, null)) return;
                try
                {
                    if (loaded.Handler is not null) Disconnect(loaded);
                }
                catch (Exception ex)
                {
                    global::System.Diagnostics.Trace.TraceError($"Reactor: disconnecting a removed view failed: {ex}");
                }
            });
            return;
        }
        Disconnect(view);
    }

    private static void Disconnect(IView view)
    {
#if IOS || MACCATALYST
        ReleasedPeers.Hold(view);
#endif
        view.DisconnectHandlers();
    }

    /// <summary>
    /// Runs <paramref name="release"/> once MAUI has disconnected <paramref name="page"/> (at once if it already has): a
    /// removed page is MAUI's to disconnect after its pop, and what its walk can't reach goes with it (spec 907 OW7).
    /// </summary>
    public static void AtPageDisconnect(Page page, Action release)
    {
        if (page.Handler is null)
        {
            release();
            return;
        }
        void OnHandlerChanged(object? sender, EventArgs e)
        {
            if (page.Handler is not null) return;
            page.HandlerChanged -= OnHandlerChanged;
            release();
        }
        page.HandlerChanged += OnHandlerChanged;
    }

    /// <summary>Whether a removed view is still loaded, so its disconnect waits for its <c>Unloaded</c>. Tests replace it.</summary>
    internal static Func<VisualElement, bool> IsLoaded { get; set; } = static view => view.IsLoaded;

    /// <summary>Runs an action once, at the view's next <c>Unloaded</c>, and unsubscribes. Tests replace it.</summary>
    internal static Action<VisualElement, Action> AtNextUnloaded { get; set; } = static (view, action) =>
    {
        void OnUnloaded(object? sender, EventArgs e)
        {
            view.Unloaded -= OnUnloaded;
            action();
        }
        view.Unloaded += OnUnloaded;
    };
}
