using System.Collections.Concurrent;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// A synchronization context the test drains itself. An app's event handler continues on its UI thread's context; a test
/// that drives one continues on this one instead of the thread pool, whose pickup time isn't bounded in a loaded parallel
/// run (DialogTests.TheReadmeSnippets_AskAndAct waited 2 s for it: the flake ledger, round 4).
/// </summary>
internal sealed class QueueSynchronizationContext : SynchronizationContext
{
    private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _posted = new();

    public override void Post(SendOrPostCallback d, object? state) => _posted.Enqueue((d, state));

    public override void Send(SendOrPostCallback d, object? state) => d(state);

    /// <summary>Installs this context on the calling thread until the scope is disposed.</summary>
    public IDisposable Install()
    {
        var previous = Current;
        SetSynchronizationContext(this);
        return new Scope(previous);
    }

    /// <summary>Runs what was posted, and what that posts, on the calling thread with this context current; returns the count.</summary>
    public int Drain()
    {
        var count = 0;
        using (Install())
        {
            while (_posted.TryDequeue(out var work))
            {
                work.Callback(work.State);
                count++;
            }
        }
        return count;
    }

    private sealed class Scope(SynchronizationContext? previous) : IDisposable
    {
        public void Dispose() => SetSynchronizationContext(previous);
    }
}
