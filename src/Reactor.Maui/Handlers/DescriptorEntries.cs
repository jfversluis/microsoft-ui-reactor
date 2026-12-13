using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using System.Runtime.CompilerServices;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// One entry of a <see cref="ControlDescriptor{TElement, TView}"/> or an <see cref="ObjectDescriptor{TElement, TObject}"/>:
/// a value of the element written to the native, or an event of the native reported through the element.
/// </summary>
internal abstract class DescriptorEntry<TElement, TNative>
    where TElement : Element
    where TNative : BindableObject
{
    /// <summary>The member the entry writes, named by <c>AfterParent</c> (spec 907 WG11).</summary>
    public string? Member { get; set; }

    /// <summary>The deferred member whose write must come first (WG11's <c>After</c>).</summary>
    public string? After { get; set; }

    /// <summary>Whether the entry's first write waits for the native's first parent (WG11).</summary>
    public bool AtParent { get; set; }

    /// <summary>Writes the element's value to a new native (before events are wired), unless <see cref="AtParent"/>.</summary>
    public abstract void Mount(HandlerContext<TElement> context, TNative native, TElement element);

    public virtual void Wire(HandlerContext<TElement> context, TNative native) { }

    /// <summary>After every entry is wired, at mount (unless <see cref="AtParent"/>): a write whose echo the entry consumes itself.</summary>
    public virtual void Wired(HandlerContext<TElement> context, TNative native, TElement element) { }

    public virtual void Update(HandlerContext<TElement> context, TNative native, TElement oldElement, TElement newElement) { }

    /// <summary>WG11: the deferred first write, at the native's first parent, with the element's latest value.</summary>
    public virtual void WriteAtParent(HandlerContext<TElement> context, TNative native, TElement element) => Mount(context, native, element);

    /// <summary>The element is unmounted: what the entry set up for the native ends.</summary>
    public virtual void Unmount(TNative native) { }
}

/// <summary>
/// What <see cref="ControlDescriptor{TElement, TView}"/> and <see cref="ObjectDescriptor{TElement, TObject}"/> share
/// (review M10): the entries, WG11's deferred writes, and the order of a mount, an update and an unmount. A control
/// descriptor adds the shared modifiers between the values and the wiring.
/// </summary>
internal sealed class DescriptorCore<TElement, TNative>(Func<TElement, TNative> create)
    where TElement : Element
    where TNative : BindableObject
{
    private readonly List<DescriptorEntry<TElement, TNative>> _entries = [];
    private readonly AfterParentWrites<TElement, TNative> _atParent = new();

    public Action<TNative>? Unmounted { get; set; }
    public Func<TElement, TElement, bool>? CanUpdate { get; set; }

    public void Add(DescriptorEntry<TElement, TNative> entry) => _entries.Add(entry);

    public void AfterParent(string member, string? after)
    {
        DescriptorChecks.AfterParent(_entries, member);
        var entry = _entries[^1];
        (entry.Member, entry.After, entry.AtParent) = (member, after, true);
        _atParent.Add(entry);
    }

    public bool AwaitsParent(TNative native) => _atParent.IsPending(native);

    public int ArmedOn(TNative native) => _entries.OfType<IArmedEntry>().Sum(e => e.ArmedOn(native));

    public int LiveTemplateViews(TNative native) => _entries.OfType<TemplateEntry<TElement, TNative>>().Sum(t => t.LiveViews(native));

    /// <summary>Creates the native and writes every value that isn't deferred; events aren't wired yet.</summary>
    public TNative Create(HandlerContext<TElement> context, TElement element)
    {
        var native = create(element);
        foreach (var entry in _entries) if (!entry.AtParent) entry.Mount(context, native, element);
        return native;
    }

    /// <summary>Wires the events, then the writes whose echo their entry consumes, then schedules the deferred ones.</summary>
    public void Wire(HandlerContext<TElement> context, TNative native, TElement element)
    {
        foreach (var entry in _entries) entry.Wire(context, native);
        foreach (var entry in _entries) if (!entry.AtParent) entry.Wired(context, native, element);
        if (!_atParent.IsEmpty) _atParent.Schedule(context, native, element);
    }

    public void Update(HandlerContext<TElement> context, TElement oldElement, TElement newElement, TNative native)
    {
        // WG11: before the parent, a deferred entry waits and writes the latest declaration then.
        var waiting = !_atParent.IsEmpty && _atParent.Update(native, newElement);
        foreach (var entry in _entries) if (!(waiting && entry.AtParent)) entry.Update(context, native, oldElement, newElement);
    }

    public void Unmount(TNative native)
    {
        if (!_atParent.IsEmpty) _atParent.Cancel(native);
        foreach (var entry in _entries) entry.Unmount(native);
        Unmounted?.Invoke(native);
    }

    public bool UpdatesInPlace(TElement oldElement, TElement newElement) => CanUpdate?.Invoke(oldElement, newElement) ?? true;
}

/// <summary>
/// Spec 907 WG7d: a <see cref="DataTemplate"/> member made from a render function of the item (review H2). Each view the
/// template creates is a child root of the element's node (<see cref="HandlerContext{TElement}.CreateChildRoot"/>, the
/// pattern of the list's cells): it inherits the contexts and services above the element, its errors reach the
/// element's error boundaries, and it unmounts with the element. A view bound to another item renders it on the same
/// tree, keeping the state of what still matches; unbound (a <see langword="null"/> item) it unmounts.
/// </summary>
internal sealed class TemplateEntry<TElement, TNative>(Func<TElement, Func<object?, Element?>?> get, Action<TNative, DataTemplate?> set)
    : DescriptorEntry<TElement, TNative>
    where TElement : Element
    where TNative : BindableObject
{
    private readonly ConditionalWeakTable<TNative, TemplateHost> _hosts = [];

    public override void Mount(HandlerContext<TElement> context, TNative native, TElement element)
    {
        if (get(element) is { } render) set(native, Host(context, native).Template(render));
    }

    public override void Update(HandlerContext<TElement> context, TNative native, TElement oldElement, TElement newElement)
    {
        var next = get(newElement);
        if (ReferenceEquals(get(oldElement), next)) return;
        var host = Host(context, native);
        // Verification V2: the replaced template's views are the control's to drop; their trees end now, or a render
        // function made anew each render would leave a tree per item per render.
        host.Retire();
        set(native, next is null ? null : host.Template(next));
    }

    public override void Unmount(TNative native)
    {
        if (!_hosts.TryGetValue(native, out var host)) return;
        _hosts.Remove(native);
        host.Stop();
    }

    private TemplateHost Host(HandlerContext<TElement> context, TNative native) =>
        _hosts.GetValue(native, _ => new TemplateHost(context.CreateChildRoot, context.ReportError));

    /// <summary>For tests: the template views <paramref name="native"/>'s templates created that still hold a tree.</summary>
    internal int LiveViews(TNative native) => _hosts.TryGetValue(native, out var host) ? host.LiveViews : 0;
}

/// <summary>
/// The template views of one mounted element (WG7d): they create child roots of it, report to it, and stop with it. A
/// view is tracked while it holds a tree (from its first bind, verification V2), so a view created before another and
/// bound after is still unmounted with the element; a replaced template's views are retired.
/// </summary>
internal sealed class TemplateHost(Func<Action<object?>, ReactorRoot> createRoot, Action<Exception> report)
{
    private readonly HashSet<TemplateView> _views = [];

    public bool Stopped { get; private set; }

    /// <summary>The current template; a view of an earlier one renders nothing.</summary>
    public int Generation { get; private set; }

    public int LiveViews => _views.Count;

    public DataTemplate Template(Func<object?, Element?> render)
    {
        var generation = ++Generation;
        return new(() => new TemplateView(this, render, generation));
    }

    public ReactorRoot CreateRoot(Action<object?> setRootNative) => createRoot(setRootNative);

    public void Report(Exception error) => report(error);

    internal void Track(TemplateView view) => _views.Add(view);

    internal void Untrack(TemplateView view) => _views.Remove(view);

    /// <summary>The current template is replaced: its views' trees end, and they render nothing again.</summary>
    public void Retire()
    {
        Generation++;
        foreach (var view in _views.ToList()) view.Unmount();
    }

    public void Stop()
    {
        Stopped = true;
        foreach (var view in _views.ToList()) view.Unmount();
        _views.Clear();
    }
}

/// <summary>A view a WG7d template created: renders its item into a child root of the element.</summary>
internal sealed class TemplateView(TemplateHost host, Func<object?, Element?> render, int generation) : ContentView
{
    private ReactorRoot? _root;
    private bool _rendered;

    public bool HasTree => _root is not null;

    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        Render();
    }

    private void Render()
    {
        if (host.Stopped || generation != host.Generation)
        {
            Unmount();
            return;
        }
        if (BindingContext is not { } item)
        {
            Unmount();
            return;
        }
        Element? element;
        try
        {
            element = render(item);
        }
        catch (Exception error)
        {
            // Called while the control binds the view: thrown, it would escape into the control's binding rather than
            // reach the boundaries above the element.
            Unmount();
            host.Report(error);
            return;
        }
        if (_root is null)
        {
            _root = host.CreateRoot(native => Content = native is null ? null : Props.AsView(native));
            host.Track(this);
        }
        var root = _root;
        element ??= EmptyElement.Instance;
        // Another item on the same tree: an ownership reset that keeps the state of what still matches (as a cell's).
        if (_rendered) root.RenderRebind(element);
        else root.Render(element);
        _rendered = true;
    }

    public void Unmount()
    {
        if (_root is null) return;
        _root.Unmount();
        _root = null;
        _rendered = false;
        host.Untrack(this);
    }
}

internal sealed class PropertyEntry<TElement, TNative, TValue>(BindableProperty property, Func<TElement, TValue> get, IEqualityComparer<TValue> comparer)
    : DescriptorEntry<TElement, TNative>
    where TElement : Element
    where TNative : BindableObject
{
    public override void Mount(HandlerContext<TElement> context, TNative native, TElement element)
    {
        // Nothing to clear on a new native.
        if (get(element) is { } value) native.SetValue(property, value);
    }

    public override void Update(HandlerContext<TElement> context, TNative native, TElement oldElement, TElement newElement)
    {
        var next = get(newElement);
        if (comparer.Equals(get(oldElement), next)) return;
        if (next is null) native.ClearValue(property);
        else native.SetValue(property, next);
    }
}

internal sealed class OneWayEntry<TElement, TNative, TValue>(Func<TElement, TValue> get, Action<TNative, TValue> set, IEqualityComparer<TValue> comparer)
    : DescriptorEntry<TElement, TNative>
    where TElement : Element
    where TNative : BindableObject
{
    public override void Mount(HandlerContext<TElement> context, TNative native, TElement element) => set(native, get(element));

    public override void Update(HandlerContext<TElement> context, TNative native, TElement oldElement, TElement newElement)
    {
        var next = get(newElement);
        if (!comparer.Equals(get(oldElement), next)) set(native, next);
    }
}

internal sealed class InitialEntry<TElement, TNative, TValue>(Func<TElement, TValue> get, Action<TNative, TValue> set)
    : DescriptorEntry<TElement, TNative>
    where TElement : Element
    where TNative : BindableObject
{
    public override void Mount(HandlerContext<TElement> context, TNative native, TElement element) => set(native, get(element));
}

/// <summary>A controlled value whose change event is raised inside Reactor's write (the write scope's echo rule).</summary>
internal sealed class ControlledEntry<TElement, TNative, TValue>(
    Func<TElement, TValue> get,
    Func<TNative, TValue> read,
    Action<TNative, TValue> write,
    Action<TNative, Action<TValue>> subscribe,
    Func<TElement, Action<TValue>?> callback,
    IEqualityComparer<TValue> comparer) : DescriptorEntry<TElement, TNative>
    where TElement : Element
    where TNative : BindableObject
{
    // Events aren't wired yet, so the initial write reports nothing.
    public override void Mount(HandlerContext<TElement> context, TNative native, TElement element)
    {
        var value = get(element);
        if (!comparer.Equals(read(native), value)) write(native, value);
    }

    public override void Wire(HandlerContext<TElement> context, TNative native) =>
        subscribe(native, value =>
        {
            if (context.IsEchoing(native) || context.Live is not { } live) return;
            callback(live)?.Invoke(value);
            // Once state settles, the native shows whatever the element then declares.
            context.RestoreAfterEvent();
        });

    // Compared with the native, not the old element: the user may have changed it since the last render. A restore
    // after an input the app refused calls this with the same element twice.
    public override void Update(HandlerContext<TElement> context, TNative native, TElement oldElement, TElement newElement)
    {
        var value = get(newElement);
        if (!comparer.Equals(read(native), value)) context.WriteSuppressed(native, () => write(native, value));
    }

    public override void WriteAtParent(HandlerContext<TElement> context, TNative native, TElement element)
    {
        var value = get(element);
        if (!comparer.Equals(read(native), value)) context.WriteSuppressed(native, () => write(native, value));
    }
}

/// <summary>
/// Spec 907 WG6: a controlled value whose change event for Reactor's own write may arrive inside the write (Android) or
/// later, outside it (iOS, X2b). Each write Reactor makes arms a match on the value it wrote, bound to the mount's epoch,
/// queued in order (at most <c>MaxArms</c>: several writes can be outstanding before their late events arrive).
/// A change event consumes the arms up to and including the one it matches: the latest arm matches its value; an older
/// arm matches while the control shows another value, or shows the latest write's value (verification V1, X1: on a control
/// that never echoes its writes, the user choosing an earlier written value finds the control showing it and not the
/// latest write's, and is reported; per-write late echoes of 1 → 2 → 1 are each consumed). One that matches no arm is the
/// user's: it is reported, and the outstanding arms are dropped. Never a blacklist of the last written value.
/// </summary>
internal interface IArmedEntry
{
    /// <summary>For tests: the outstanding arms on <paramref name="native"/>.</summary>
    int ArmedOn(object native);
}

internal sealed class ArmedControlledEntry<TElement, TNative, TValue>(
    Func<TElement, bool> declared,
    Func<TElement, TValue> get,
    Func<TNative, TValue> read,
    Action<TNative, TValue> write,
    Action<TNative, Action<TValue>> subscribe,
    Func<TElement, Action<TValue>?> callback,
    IEqualityComparer<TValue> comparer) : DescriptorEntry<TElement, TNative>, IArmedEntry
    where TElement : Element
    where TNative : BindableObject
{
    private readonly record struct Arm(TValue Value, MountEpoch Epoch);

    /// <summary>The most outstanding arms a native keeps; a new write drops the oldest.</summary>
    internal const int MaxArms = 8;

    // Oldest first.
    private readonly ConditionalWeakTable<TNative, List<Arm>> _arms = [];

    // The mount's write runs once events are wired (Wired), armed like any other: its echo arrives inside the write on
    // Android and after load on iOS (X2), and either is consumed. Written before the wiring, an in-write echo would be
    // lost and its arm would outlive it.
    public override void Mount(HandlerContext<TElement> context, TNative native, TElement element) { }

    public override void Wired(HandlerContext<TElement> context, TNative native, TElement element) => Write(context, native, element);

    public override void Wire(HandlerContext<TElement> context, TNative native) =>
        subscribe(native, value =>
        {
            if (!context.IsMounted) return;
            if (IsEcho(native, value)) return;
            if (context.Live is not { } live) return;
            callback(live)?.Invoke(value);
            context.RestoreAfterEvent();
        });

    private bool IsEcho(TNative native, TValue value)
    {
        if (!_arms.TryGetValue(native, out var arms)) return false;
        // Read once: an older write's late echo arrives while the control shows a later write's value.
        var shows = default(TValue);
        var readBack = false;
        for (var i = 0; i < arms.Count; i++)
        {
            // An arm of an ended epoch (a rebind, a remount) matches nothing.
            if (!arms[i].Epoch.IsCurrent || !comparer.Equals(arms[i].Value, value)) continue;
            if (i < arms.Count - 1)
            {
                if (!readBack)
                {
                    shows = read(native);
                    readBack = true;
                }
                // Verification X1: the control showing the latest write's value is consistent with per-write echoes
                // still arriving (1 → 2 → 1: the first echo of 1 is the oldest arm's).
                if (comparer.Equals(shows!, value) && !comparer.Equals(shows!, arms[^1].Value)) continue;
            }
            arms.RemoveRange(0, i + 1);
            if (arms.Count == 0) _arms.Remove(native);
            return true;
        }
        _arms.Remove(native);
        return false;
    }

    public override void Update(HandlerContext<TElement> context, TNative native, TElement oldElement, TElement newElement) =>
        Write(context, native, newElement);

    public override void WriteAtParent(HandlerContext<TElement> context, TNative native, TElement element) => Write(context, native, element);

    // Compared with the native: a write that changes nothing raises nothing and arms nothing.
    private void Write(HandlerContext<TElement> context, TNative native, TElement element)
    {
        if (!declared(element)) return;
        var value = get(element);
        if (comparer.Equals(read(native), value)) return;
        var arms = _arms.GetValue(native, static _ => []);
        var arm = new Arm(value, MountEpoch.Of(context.Node, native));
        // Bounded: a control that never raises an event for Reactor's writes would otherwise keep every one.
        if (arms.Count == MaxArms) arms.RemoveAt(0);
        arms.Add(arm);
        try
        {
            write(native, value);
        }
        catch
        {
            // Only this write's arm: an in-write echo may have consumed it already.
            var index = arms.LastIndexOf(arm);
            if (index >= 0) arms.RemoveAt(index);
            throw;
        }
    }

    /// <summary>For tests: the number of outstanding arms on <paramref name="native"/>.</summary>
    internal int Armed(TNative native) => _arms.TryGetValue(native, out var arms) ? arms.Count : 0;

    int IArmedEntry.ArmedOn(object native) => native is TNative typed ? Armed(typed) : 0;

    /// <summary>For tests: whether <paramref name="native"/> has an arm.</summary>
    internal bool IsArmed(TNative native) => Armed(native) > 0;
}

internal sealed class EventEntry<TElement, TNative>(Action<HandlerContext<TElement>, TNative> wire) : DescriptorEntry<TElement, TNative>
    where TElement : Element
    where TNative : BindableObject
{
    public override void Mount(HandlerContext<TElement> context, TNative native, TElement element) { }
    public override void Wire(HandlerContext<TElement> context, TNative native) => wire(context, native);
}

/// <summary>
/// Spec 907 WG11: entries whose first write waits for the native's first non-null <c>Parent</c> (Syncfusion's
/// <c>ItemsSource</c> throws on Android when set before, X2). Written in one turn, dependencies first, with the latest
/// value only; cancelled by an unmount, a remount or a native replacement before the parent (the mount's epoch); the
/// <c>ParentChanged</c> handler is added once and removed when it fires or at the unmount; a write that throws is
/// reported to the element's error boundaries, naming the member, and the writes after it are skipped.
/// </summary>
internal sealed class AfterParentWrites<TElement, TNative>
    where TElement : Element
    where TNative : BindableObject
{
    private readonly List<DescriptorEntry<TElement, TNative>> _entries = [];
    private DescriptorEntry<TElement, TNative>[]? _ordered;
    private readonly ConditionalWeakTable<TNative, Pending> _pending = [];

    private sealed class Pending
    {
        public required TElement Latest;
        public required MountEpoch Epoch;
        public EventHandler? Handler;
    }

    public void Add(DescriptorEntry<TElement, TNative> entry)
    {
        _entries.Add(entry);
        _ordered = null;
    }

    public bool IsEmpty => _entries.Count == 0;

    /// <summary>For tests: whether <paramref name="native"/>'s writes are still waiting.</summary>
    internal bool IsPending(TNative native) => _pending.TryGetValue(native, out _);

    public void Schedule(HandlerContext<TElement> context, TNative native, TElement element)
    {
        var ordered = Ordered();
        if (native is not Microsoft.Maui.Controls.Element child || child.Parent is not null)
        {
            Write(context, native, element, ordered);
            return;
        }
        var pending = new Pending { Latest = element, Epoch = MountEpoch.Of(context.Node, native) };
        pending.Handler = (_, _) =>
        {
            if (child.Parent is null) return;
            child.ParentChanged -= pending.Handler;
            _pending.Remove(native);
            // A later parent of a retired native writes nothing; a rebound one writes the latest item's values.
            if (!pending.Epoch.OwnsNative) return;
            Write(context, native, pending.Latest, ordered);
        };
        // A native another mount scheduled first (a view a descriptor creates once and two mounts share) keeps only the
        // latest mount's writes.
        if (_pending.TryGetValue(native, out var earlier)) child.ParentChanged -= earlier.Handler;
        _pending.AddOrUpdate(native, pending);
        child.ParentChanged += pending.Handler;
    }

    /// <summary>An update before the parent: only the latest declaration is written then. Whether the writes still wait.</summary>
    public bool Update(TNative native, TElement latest)
    {
        if (!_pending.TryGetValue(native, out var pending)) return false;
        pending.Latest = latest;
        return true;
    }

    public void Cancel(TNative native)
    {
        // Only the unmounting mount's own writes: a native another live mount took over keeps that mount's.
        if (!_pending.TryGetValue(native, out var pending) || pending.Epoch.OwnsNative) return;
        _pending.Remove(native);
        if (native is Microsoft.Maui.Controls.Element child) child.ParentChanged -= pending.Handler;
    }

    private static void Write(HandlerContext<TElement> context, TNative native, TElement element, DescriptorEntry<TElement, TNative>[] ordered)
    {
        foreach (var entry in ordered)
        {
            try
            {
                entry.WriteAtParent(context, native, element);
            }
            catch (Exception ex)
            {
                context.ReportError(new InvalidOperationException(
                    $"Writing {typeof(TNative).Name}.{entry.Member} at its first parent failed: {ex.GetType().Name}: {ex.Message}", ex));
                return;
            }
        }
    }

    // Declaration order, each entry after the one it names in After.
    private DescriptorEntry<TElement, TNative>[] Ordered()
    {
        if (_ordered is { } done) return done;
        var byName = new Dictionary<string, DescriptorEntry<TElement, TNative>>(StringComparer.Ordinal);
        foreach (var entry in _entries) byName[entry.Member!] = entry;
        var result = new List<DescriptorEntry<TElement, TNative>>();
        var state = new Dictionary<DescriptorEntry<TElement, TNative>, bool>(ReferenceEqualityComparer.Instance);
        void Visit(DescriptorEntry<TElement, TNative> entry)
        {
            if (state.TryGetValue(entry, out var finished))
            {
                if (!finished) throw new InvalidOperationException($"{typeof(TNative).Name}.{entry.Member}: its AfterParent dependencies form a cycle.");
                return;
            }
            state[entry] = false;
            if (entry.After is { } after)
            {
                if (!byName.TryGetValue(after, out var first))
                    throw new InvalidOperationException(
                        $"{typeof(TNative).Name}.{entry.Member} is written after {after}, which isn't written at the parent (AfterParent).");
                Visit(first);
            }
            state[entry] = true;
            result.Add(entry);
        }
        foreach (var entry in _entries) Visit(entry);
        return _ordered = [.. result];
    }
}
