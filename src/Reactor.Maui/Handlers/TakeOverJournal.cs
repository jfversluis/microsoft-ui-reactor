using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// PR #28 N5–N7: a mount that takes a view over from a live owner (another node places it, in this root or another) is a
/// transaction. From the start of its modifiers to the end of its hand-over, every property write to the view is recorded
/// with the value it replaced, and the view's ownership state (interaction, desktop, inclusion) is captured before. The
/// declaration's configuration and mount hook run after; if the mount then fails, the engine undoes the journal: a property
/// goes back to its prior value only while it still holds the value the takeover wrote (V4's guard), and the ownership state
/// goes back unconditionally, so the surviving owner's taps, menu and keyboard order dispatch to it again. On success the
/// journal is dropped.
/// <para>
/// Round 3c: an entry is recorded before its write (J2); recording is scoped to the takeover's own view, and journals nest
/// (J4); a change the takeover deferred (inside a gesture's dispatch) carries the journal's ticket, which the undo cancels
/// (J1); each undo step is isolated, and its failures are returned to be reported after the mount's own exception (J3).
/// </para>
/// </summary>
internal sealed class TakeOverJournal
{
    // The journals recording now, innermost last (a takeover inside another's change notification nests).
    [ThreadStatic] private static List<TakeOverJournal>? t_recording;
    [ThreadStatic] private static List<TakeOverJournal>? t_pending;

    private readonly Node _owner;
    private readonly Node _node;
    private readonly View _view;
    private readonly List<Entry> _writes = [];
    private readonly object? _interaction;
    private readonly object? _desktop;
    private readonly object? _inclusion;
    private readonly ReactorBehaviors.Attached[]? _behaviors;
    private readonly Ticket _ticket = new();

    /// <summary>A recorded write: what the property held before, and what the takeover left in it.</summary>
    internal sealed class Entry(BindableObject target, BindableProperty? property, bool wasSet, object? prior)
    {
        public BindableObject Target { get; } = target;
        public BindableProperty? Property { get; } = property;
        public bool WasSet { get; } = wasSet;
        public object? Prior { get; } = prior;
        public object? Written { get; set; }
    }

    /// <summary>J1: the takeover's deferred changes run only while it isn't rolled back.</summary>
    internal sealed class Ticket
    {
        public bool Cancelled { get; set; }
    }

    private TakeOverJournal(Node owner, Node node, View view)
    {
        _owner = owner;
        _node = node;
        _view = view;
        _interaction = Interaction.Snapshot(view);
        _desktop = Desktop.Snapshot(view);
        _inclusion = Inclusion.Snapshot(view);
        _behaviors = ReactorBehaviors.Snapshot(view);
    }

    /// <summary>The innermost journal recording writes to <paramref name="target"/> now, if any (J4: only its own view's).</summary>
    internal static TakeOverJournal? For(object target)
    {
        if (t_recording is not { Count: > 0 } recording) return null;
        for (var i = recording.Count - 1; i >= 0; i--)
            if (ReferenceEquals(recording[i]._view, target)) return recording[i];
        return null;
    }

    /// <summary>The ticket of the journal recording changes to <paramref name="view"/> now, if any (J1).</summary>
    internal static Ticket? TicketFor(View view) => For(view)?._ticket;

    /// <summary>Starts recording <paramref name="node"/>'s takeover of <paramref name="view"/> from its live owner.</summary>
    internal static TakeOverJournal Begin(Node owner, Node node, View view)
    {
        var journal = new TakeOverJournal(owner, node, view);
        (t_pending ??= []).Add(journal);
        (t_recording ??= []).Add(journal);
        return journal;
    }

    /// <summary>Stops recording: the declaration's configuration and mount hook are the app's, not the takeover's.</summary>
    internal void EndRecording() => t_recording?.Remove(this);

    /// <summary>Records a write to come (J2: before it, so a write whose notification throws is still undone).</summary>
    internal Entry Record(BindableObject target, BindableProperty property)
    {
        var entry = new Entry(target, property, target.IsSet(property), target.GetValue(property));
        _writes.Add(entry);
        return entry;
    }

    internal Entry RecordClasses(View view)
    {
        var entry = new Entry(view, null, true, ClassesOf(view));
        _writes.Add(entry);
        return entry;
    }

    internal void Written(Entry entry, object? value) => entry.Written = value;

    /// <summary>The engine has <paramref name="node"/>'s mount: its takeover stands.</summary>
    internal static void Succeeded(Node node)
    {
        if (t_pending is not { Count: > 0 } pending) return;
        for (var i = pending.Count - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(pending[i]._node, node)) continue;
            pending[i].EndRecording();
            pending.RemoveAt(i);
        }
    }

    /// <summary>
    /// <paramref name="node"/>'s mount threw: its takeover is undone, if the view is still its owner's. Returns the undo's
    /// own failures (J3), which the engine reports after the mount's exception.
    /// </summary>
    internal static List<Exception>? Failed(Node node)
    {
        if (t_pending is not { Count: > 0 } pending) return null;
        List<Exception>? errors = null;
        for (var i = pending.Count - 1; i >= 0; i--)
        {
            var journal = pending[i];
            if (!ReferenceEquals(journal._node, node)) continue;
            journal.EndRecording();
            pending.RemoveAt(i);
            journal._ticket.Cancelled = true;
            if (ReferenceEquals(MountRecords.Owner(journal._view), journal._owner)) journal.Undo(ref errors);
        }
        return errors;
    }

    private void Undo(ref List<Exception>? errors)
    {
        // Properties, last write first, each only while it still holds what the takeover wrote; one failing restore (a
        // change notification that throws) doesn't stop the others.
        for (var i = _writes.Count - 1; i >= 0; i--)
        {
            var entry = _writes[i];
            try
            {
                if (entry.Property is not { } property)
                {
                    var view = (View)entry.Target;
                    if (SameClasses(view.StyleClass, (string[]?)entry.Written)) view.StyleClass = (string[])entry.Prior!;
                    continue;
                }
                if (!Equals(entry.Target.GetValue(property), entry.Written)) continue;
                if (entry.WasSet) entry.Target.SetValue(property, entry.Prior);
                else entry.Target.ClearValue(property);
            }
            catch (Exception ex)
            {
                (errors ??= []).Add(ex);
            }
        }
        // Ownership, as it was: the desktop state first (its menu's recognizer is its own), then the interaction state.
        try
        {
            Desktop.Restore(_view, _desktop, _node);
        }
        catch (Exception ex)
        {
            (errors ??= []).Add(ex);
        }
        try
        {
            Interaction.Restore(_owner, _view, _interaction);
        }
        catch (Exception ex)
        {
            (errors ??= []).Add(ex);
        }
        try
        {
            Inclusion.Restore(_view, _inclusion);
        }
        catch (Exception ex)
        {
            (errors ??= []).Add(ex);
        }
        // Spec 907 §4.1: the owner's behaviors, the same instances; the ones the takeover attached go.
        try
        {
            ReactorBehaviors.Restore(_view, _behaviors);
            // PR #31 M5: an instance both declarations share (one identity) was updated with the takeover's values; the
            // owner's declaration writes its own again.
            if ((_owner.Applied as ViewElement)?.Modifiers?.Behaviors is { } owned) ReactorBehaviors.Reconcile(_view, owned, update: true);
        }
        catch (Exception ex)
        {
            (errors ??= []).Add(ex);
        }
    }

    internal static string[] ClassesOf(View view) => view.StyleClass is { } classes ? [.. classes] : [];

    private static bool SameClasses(IList<string>? current, string[]? written) =>
        written is not null && (current?.Count ?? 0) == written.Length && (current is null || current.SequenceEqual(written));
}
