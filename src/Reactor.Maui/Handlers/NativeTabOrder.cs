using System.Runtime.CompilerServices;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Spec 908 WK1–WK3: the keyboard order on Windows is WinUI's own. WinUI already orders Tab by <c>Control.TabIndex</c>
/// (ascending, unset last, ties in tree order) and skips a control whose <c>IsTabStop</c> is false, disabled or collapsed,
/// so Reactor writes a view's declared <c>.TabIndex(n)</c> and <c>.IsTabStop(false)</c> on its focus endpoint (the native
/// that takes focus, inside any wrapper; KA4's rule) and needs none of the KA/KO machinery. Each write is an
/// <see cref="OwnedNativeValue"/> (WK2, WCX2's rule): the prior local value is restored at removal, on the recorded
/// endpoint, only while Reactor still owns it. A new endpoint (a handler change) gets the declarations and the old one is
/// restored. Reactor never writes the endpoint's <c>IsEnabled</c> (MAUI's mapper owns it, W24.6). Where WinUI scopes the
/// endpoint's <c>TabIndex</c> to a control around it (<c>TabFocusNavigation = Local</c>: a search bar's
/// <c>AutoSuggestBox</c>), the <c>TabIndex</c> goes on that scope too, by the same rule (verification M7).
/// </summary>
internal static class NativeTabOrder
{
    private sealed class Entry(IView view)
    {
        public readonly IView View = view;
        public int? TabIndex;
        public bool? IsTabStop;
        public object? Endpoint;
        public OwnedNativeValue? Index;
        public OwnedNativeValue? Stop;
        public object? Scope;
        public OwnedNativeValue? ScopeIndex;
        public IDisposable? Watch;
    }

    private static readonly ConditionalWeakTable<IView, Entry> Entries = new();
    [ThreadStatic] private static int t_writes;

    /// <summary>Test seam: endpoints written on this thread (each take or rewrite).</summary>
    internal static int Writes { get => t_writes; set => t_writes = value; }

    /// <summary>The view's declarations changed (both null: none).</summary>
    public static void Declare(IView view, int? tabIndex, bool? isTabStop)
    {
        if (tabIndex is null && isTabStop is null)
        {
            Released(view);
            return;
        }
        var port = InteractionPort.Current;
        if (!Entries.TryGetValue(view, out var entry))
        {
            entry = new Entry(view);
            Entries.Add(view, entry);
            entry.Watch = port.WatchEndpoint(view, () => Sync(entry));
        }
        entry.TabIndex = tabIndex;
        entry.IsTabStop = isTabStop;
        Sync(entry);
    }

    /// <summary>The view left Reactor: its endpoint's values are restored (if still Reactor's) and the record dropped.</summary>
    public static void Released(IView view)
    {
        if (!Entries.TryGetValue(view, out var entry)) return;
        Entries.Remove(view);
        entry.Watch?.Dispose();
        entry.Watch = null;
        ReleaseValues(entry);
    }

    private static void Sync(Entry entry)
    {
        if (!Entries.TryGetValue(entry.View, out var live) || !ReferenceEquals(live, entry)) return;
        var port = InteractionPort.Current;
        var endpoint = port.FocusEndpoint(entry.View);
        if (!ReferenceEquals(endpoint, entry.Endpoint))
        {
            // The old endpoint is cleaned up on itself (the recorded native), never on the new one.
            ReleaseValues(entry);
            entry.Endpoint = endpoint;
        }
        if (endpoint is null) return;
        entry.Index = Apply(port, endpoint, port.TabIndexProperty!, entry.Index, entry.TabIndex is { } index ? index : null);
        entry.Stop = Apply(port, endpoint, port.IsTabStopProperty!, entry.Stop, entry.IsTabStop is { } stop ? stop : null);
        var scope = port.TabIndexScope(entry.View, endpoint);
        if (!ReferenceEquals(scope, entry.Scope))
        {
            entry.ScopeIndex?.Release();
            entry.ScopeIndex = null;
            entry.Scope = scope;
        }
        if (scope is not null)
            entry.ScopeIndex = Apply(port, scope, port.TabIndexProperty!, entry.ScopeIndex, entry.TabIndex is { } scoped ? scoped : null);
    }

    private static OwnedNativeValue? Apply(InteractionPort port, object endpoint, object property, OwnedNativeValue? owned, object? value)
    {
        if (value is null)
        {
            owned?.Release();
            return null;
        }
        if (owned is null)
        {
            t_writes++;
            return OwnedNativeValue.Take(port.NativeValues!, endpoint, property, value);
        }
        if (!Equals(owned.Native, endpoint) || value.Equals(port.NativeValues!.ReadLocal(endpoint, property))) return owned;
        t_writes++;
        owned.Rewrite(value);
        return owned;
    }

    private static void ReleaseValues(Entry entry)
    {
#if WINDOWS
        if (entry.Endpoint is Microsoft.UI.Xaml.Controls.Control ep && (entry.Index is not null || entry.Stop is not null))
        {
            if (entry.Index is not null) ep.TabIndex = 0;
            if (entry.Stop is not null) ep.IsTabStop = true;
            entry.Index = null;
            entry.Stop = null;
            entry.Endpoint = null;
            return;
        }
#endif
        entry.Index?.Release();
        entry.Stop?.Release();
        entry.ScopeIndex?.Release();
        entry.Index = null;
        entry.Stop = null;
        entry.ScopeIndex = null;
        entry.Scope = null;
        entry.Endpoint = null;
    }
}
