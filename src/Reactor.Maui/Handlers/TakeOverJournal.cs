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
/// </summary>
internal sealed class TakeOverJournal
{
    [ThreadStatic] private static TakeOverJournal? t_recording;
    [ThreadStatic] private static List<TakeOverJournal>? t_pending;

    private readonly Node _owner;
    private readonly Node _node;
    private readonly View _view;
    private readonly List<Write> _writes = [];
    private readonly object? _interaction;
    private readonly object? _desktop;
    private readonly object? _inclusion;

    private readonly record struct Write(BindableObject Target, BindableProperty? Property, bool WasSet, object? Prior, object? Written);

    private TakeOverJournal(Node owner, Node node, View view)
    {
        _owner = owner;
        _node = node;
        _view = view;
        _interaction = Interaction.Snapshot(view);
        _desktop = Desktop.Snapshot(view);
        _inclusion = Inclusion.Snapshot(view);
    }

    /// <summary>The journal recording writes now, if any.</summary>
    internal static TakeOverJournal? Recording => t_recording;

    /// <summary>Starts recording <paramref name="node"/>'s takeover of <paramref name="view"/> from its live owner.</summary>
    internal static TakeOverJournal Begin(Node owner, Node node, View view)
    {
        var journal = new TakeOverJournal(owner, node, view);
        (t_pending ??= []).Add(journal);
        t_recording = journal;
        return journal;
    }

    /// <summary>Stops recording: the declaration's configuration and mount hook are the app's, not the takeover's.</summary>
    internal void EndRecording()
    {
        if (ReferenceEquals(t_recording, this)) t_recording = null;
    }

    internal void Record(BindableObject target, BindableProperty property, bool wasSet, object? prior) =>
        _writes.Add(new Write(target, property, wasSet, prior, target.GetValue(property)));

    internal void RecordClasses(View view, string[] prior, string[] written) =>
        _writes.Add(new Write(view, null, true, prior, written));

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

    /// <summary><paramref name="node"/>'s mount threw: its takeover is undone, if the view is still its owner's.</summary>
    internal static void Failed(Node node)
    {
        if (t_pending is not { Count: > 0 } pending) return;
        for (var i = pending.Count - 1; i >= 0; i--)
        {
            var journal = pending[i];
            if (!ReferenceEquals(journal._node, node)) continue;
            journal.EndRecording();
            pending.RemoveAt(i);
            if (ReferenceEquals(MountRecords.Owner(journal._view), journal._owner)) journal.Undo();
        }
    }

    private void Undo()
    {
        // Properties, last write first, each only while it still holds what the takeover wrote.
        for (var i = _writes.Count - 1; i >= 0; i--)
        {
            var (target, property, wasSet, prior, written) = _writes[i];
            if (property is null)
            {
                var view = (View)target;
                if (SameClasses(view.StyleClass, (string[])written!)) view.StyleClass = (string[])prior!;
                continue;
            }
            if (!Equals(target.GetValue(property), written)) continue;
            if (wasSet) target.SetValue(property, prior);
            else target.ClearValue(property);
        }
        // Ownership, as it was: the desktop state first (its menu's recognizer is its own), then the interaction state.
        Desktop.Restore(_view, _desktop, _node);
        Interaction.Restore(_owner, _view, _interaction);
        Inclusion.Restore(_view, _inclusion);
    }

    internal static string[] ClassesOf(View view) => view.StyleClass is { } classes ? [.. classes] : [];

    private static bool SameClasses(IList<string>? current, string[] written) =>
        (current?.Count ?? 0) == written.Length && (current is null || current.SequenceEqual(written));
}
