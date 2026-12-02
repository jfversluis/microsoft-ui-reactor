namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// The renderer's UI thread. The core never touches a dispatcher directly: state
/// written off this thread is posted here, and re-renders are batched into one
/// posted flush.
/// </summary>
public interface IRenderScheduler
{
    /// <summary>Whether the caller is on the render thread.</summary>
    bool CheckAccess();

    /// <summary>
    /// Queues <paramref name="work"/> to run on the render thread, after the caller returns: Reactor posts work out of
    /// MAUI's animation callbacks to run once they unwind, so running it inline defers it to the next render instead.
    /// </summary>
    void Post(Action work);
}
