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
/// later, outside it (iOS, X2b). Reactor's write arms a one-shot match on the value it wrote, bound to the mount's epoch;
/// the first change event with that value is the echo and is dropped, the first with another value is the user's and
/// clears the arm. Never a blacklist of the last written value: the user may choose it again.
/// </summary>
internal sealed class ArmedControlledEntry<TElement, TNative, TValue>(
    Func<TElement, bool> declared,
    Func<TElement, TValue> get,
    Func<TNative, TValue> read,
    Action<TNative, TValue> write,
    Action<TNative, Action<TValue>> subscribe,
    Func<TElement, Action<TValue>?> callback,
    IEqualityComparer<TValue> comparer) : DescriptorEntry<TElement, TNative>
    where TElement : Element
    where TNative : BindableObject
{
    private sealed class Arm(TValue value, MountEpoch epoch)
    {
        public TValue Value { get; } = value;
        public MountEpoch Epoch { get; } = epoch;
    }

    private readonly ConditionalWeakTable<TNative, Arm> _arms = [];

    // The mount's write runs once events are wired (Wired), armed like any other: its echo arrives inside the write on
    // Android and after load on iOS (X2), and either is consumed. Written before the wiring, an in-write echo would be
    // lost and its arm would outlive it.
    public override void Mount(HandlerContext<TElement> context, TNative native, TElement element) { }

    public override void Wired(HandlerContext<TElement> context, TNative native, TElement element) => Write(context, native, element);

    public override void Wire(HandlerContext<TElement> context, TNative native) =>
        subscribe(native, value =>
        {
            if (!context.IsMounted) return;
            if (_arms.TryGetValue(native, out var arm))
            {
                // Consumed once, whether it matches or not: a mismatch is the user's change, superseding the write.
                _arms.Remove(native);
                if (arm.Epoch.IsCurrent && comparer.Equals(arm.Value, value)) return;
            }
            if (context.Live is not { } live) return;
            callback(live)?.Invoke(value);
            context.RestoreAfterEvent();
        });

    public override void Update(HandlerContext<TElement> context, TNative native, TElement oldElement, TElement newElement) =>
        Write(context, native, newElement);

    public override void WriteAtParent(HandlerContext<TElement> context, TNative native, TElement element) => Write(context, native, element);

    // Compared with the native: a write that changes nothing raises nothing and arms nothing. A new write re-arms with
    // its own value.
    private void Write(HandlerContext<TElement> context, TNative native, TElement element)
    {
        if (!declared(element)) return;
        var value = get(element);
        if (comparer.Equals(read(native), value)) return;
        _arms.AddOrUpdate(native, new Arm(value, MountEpoch.Of(context.Node, native)));
        try
        {
            write(native, value);
        }
        catch
        {
            _arms.Remove(native);
            throw;
        }
    }

    /// <summary>For tests: whether <paramref name="native"/> has an arm.</summary>
    internal bool IsArmed(TNative native) => _arms.TryGetValue(native, out _);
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
