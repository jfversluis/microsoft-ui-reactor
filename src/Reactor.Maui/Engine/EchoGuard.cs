namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// Tracks controls that are being written by the reconciler, so the change event a
/// programmatic write raises is not mistaken for user input.
/// </summary>
public sealed class EchoGuard
{
    private readonly HashSet<object> _writing = new(ReferenceEqualityComparer.Instance);

    public void WriteSuppressed(object control, Action write)
    {
        // A nested write to the same control stays suppressed until the outer one ends.
        var added = _writing.Add(control);
        try
        {
            write();
        }
        finally
        {
            if (added) _writing.Remove(control);
        }
    }

    /// <summary>
    /// <see cref="WriteSuppressed(object, Action)"/> for a write that needs state: with a static
    /// <paramref name="write"/>, nothing is allocated (a look pass writes every themed host).
    /// </summary>
    internal void WriteSuppressed<TState>(object control, TState state, Action<object, TState> write)
    {
        var added = _writing.Add(control);
        try
        {
            write(control, state);
        }
        finally
        {
            if (added) _writing.Remove(control);
        }
    }

    public bool IsSuppressed(object control) => _writing.Contains(control);
}
