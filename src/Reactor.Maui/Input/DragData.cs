using Microsoft.Maui.Graphics;

namespace Microsoft.UI.Reactor.Input;

// WinUI's drag-and-drop types under their full names (spec 906 §3.1, §3.3.4). In process only: typed payloads, text
// and custom formats. Source compatible with WinUI's for those members, not binary interchangeable.

/// <summary>
/// A drag's payload: typed payloads, text and custom formats. The source's <c>GetData</c> is called once when the drag
/// starts, and every target of that drag reads the same instance.
/// </summary>
/// <remarks>
/// In process only: a Reactor drag carries nothing another app can read (Apple: an empty item provider, no text or
/// snapshot; Android: no global drag flags, so it stays in its window), and a Reactor drop target refuses drags from
/// other apps (on Android, from other windows: a drag's local state is its window's). Dragging between windows or apps
/// is a future opt-in. A plain-MAUI drag in the same app (on Android, the same window) arrives as text.
/// </remarks>
public sealed class DragData
{
    /// <summary>The format id of text, WinUI's <c>StandardDataFormats.Text</c>.</summary>
    internal const string TextFormatId = "Text";

    private readonly Dictionary<string, object?> _formats = new(StringComparer.Ordinal);

    // A sync provider, called on each read (as WinUI's are).
    private sealed class Provider(Func<object?> resolve)
    {
        public object? Resolve() => resolve();
    }

    /// <summary>Creates an empty payload; add formats with the <c>With…</c> methods.</summary>
    public DragData() { }

    /// <summary>A payload holding <paramref name="text"/>.</summary>
    public static DragData Text(string text) => new DragData().WithText(text);

    /// <summary>A payload holding <paramref name="payload"/> under <typeparamref name="T"/>'s typed format.</summary>
    public static DragData Typed<T>(T payload) => new DragData().WithTypedPayload(payload);

    /// <summary>The format id of a typed payload of <typeparamref name="T"/>.</summary>
    public static string TypedFormatId<T>() => "reactor/typed/" + typeof(T).FullName;

    /// <summary>The format ids this payload holds.</summary>
    public IReadOnlyCollection<string> AvailableFormats => (string[])[.. _formats.Keys];

    /// <summary>Whether the payload holds <paramref name="formatId"/>.</summary>
    public bool HasFormat(string formatId) => _formats.ContainsKey(formatId);

    /// <summary>Adds text; a drop on a plain-MAUI view in the same app reads it.</summary>
    public DragData WithText(string text)
    {
        _formats[TextFormatId] = text;
        return this;
    }

    /// <summary>Adds text produced by <paramref name="provider"/>; a drag resolves it once, as it starts.</summary>
    public DragData WithText(Func<string> provider)
    {
        _formats[TextFormatId] = new Provider(() => provider());
        return this;
    }

    /// <summary>Adds <paramref name="payload"/> under <typeparamref name="T"/>'s typed format.</summary>
    public DragData WithTypedPayload<T>(T payload)
    {
        _formats[TypedFormatId<T>()] = payload;
        return this;
    }

    /// <summary>Adds <paramref name="payload"/> under <paramref name="formatId"/>.</summary>
    public DragData WithCustomFormat(string formatId, object payload)
    {
        _formats[formatId] = payload;
        return this;
    }

    /// <summary>Adds the value <paramref name="provider"/> produces under <paramref name="formatId"/>; a drag resolves it once, as it starts.</summary>
    public DragData WithCustomFormat(string formatId, Func<object> provider)
    {
        _formats[formatId] = new Provider(() => provider());
        return this;
    }

    /// <summary>
    /// The payload a drag pins (spec 906 DD2): every provider resolved now, once, so a drag's start runs all of the
    /// app's code (and its errors) before the drag is published, and every target reads the same values.
    /// </summary>
    internal DragData Resolved()
    {
        var hasProvider = false;
        foreach (var value in _formats.Values) hasProvider |= value is Provider;
        if (!hasProvider) return this;
        var resolved = new DragData();
        foreach (var (format, value) in _formats) resolved._formats[format] = value is Provider provider ? provider.Resolve() : value;
        return resolved;
    }

    /// <summary>The text, if the payload holds one.</summary>
    public bool TryGetText(out string value) => TryGet(TextFormatId, out value);

    /// <summary>The typed payload of <typeparamref name="T"/>, if the payload holds one.</summary>
    public bool TryGetTypedPayload<T>(out T payload) => TryGet(TypedFormatId<T>(), out payload);

    /// <summary>The value under <paramref name="formatId"/>, if the payload holds one of type <typeparamref name="T"/>.</summary>
    public bool TryGetCustomFormat<T>(string formatId, out T value) => TryGet(formatId, out value);

    /// <summary>The text, or <see langword="null"/>; WinUI's asynchronous read (every value here is in process, so it completes at once).</summary>
    public Task<string?> GetTextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(TryGet<string>(TextFormatId, out var text) ? text : null);

    /// <summary>The value under <paramref name="formatId"/> as <typeparamref name="T"/>, or the default; WinUI's asynchronous read.</summary>
    public Task<T?> GetCustomFormatAsync<T>(string formatId, CancellationToken cancellationToken = default) =>
        Task.FromResult(TryGet<T>(formatId, out var value) ? value : default(T?));

    private bool TryGet<T>(string formatId, out T value)
    {
        if (_formats.TryGetValue(formatId, out var stored) && (stored is Provider provider ? provider.Resolve() : stored) is T cast)
        {
            value = cast;
            return true;
        }
        value = default!;
        return false;
    }
}

/// <summary>A drag source's configuration, set by <c>.OnDragStart</c> and <c>.DraggableWhen</c>.</summary>
public sealed record DragSourceConfig(
    Func<DragData> GetData)
{
    /// <summary>The operations the source allows; null means all.</summary>
    public DragOperations? AllowedOperations { get; init; }

    /// <summary>When it returns false, the drag is cancelled as it starts (set by <c>.DraggableWhen</c>, after <c>.OnDragStart</c>).</summary>
    public Func<bool>? CanDrag { get; init; }

    /// <summary>
    /// Called once when the drag ends: the committed operation, or <see cref="DragOperations.None"/> and cancelled. Not
    /// called when the source element is unmounted (or its cell rebound to another item) before the end: clean up a move
    /// in the target's <c>OnDrop</c> instead.
    /// </summary>
    public Action<DragEndContext>? OnEnd { get; init; }
}

/// <summary>
/// A drop target's configuration, set by <c>.OnDrop</c>, <c>.OnDragEnter</c>, <c>.OnDragOver</c> and <c>.OnDragLeave</c>.
/// In process only: a drag from another app (on Android, another window) is refused natively and never calls back.
/// </summary>
public sealed record DropTargetConfig
{
    /// <summary>The drop handler with the full <see cref="DragTargetArgs"/>.</summary>
    public Action<DragTargetArgs>? OnDrop { get; init; }

    /// <summary>The typed drop handler; it runs instead of <see cref="OnDrop"/> when set.</summary>
    public Action<DragTargetArgs>? TypedDrop { get; init; }

    /// <summary>
    /// Called when a drag enters the view, before its first <see cref="OnDragOver"/>. It only notifies: accept or reject in
    /// <see cref="OnDragOver"/> (and <see cref="OnDrop"/>); without an <see cref="OnDragOver"/>, the negotiated default holds.
    /// </summary>
    public Action<DragTargetArgs>? OnDragEnter { get; init; }

    /// <summary>Called as a drag moves over the view.</summary>
    public Action<DragTargetArgs>? OnDragOver { get; init; }

    /// <summary>Called when a drag leaves the view without dropping.</summary>
    public Action<DragTargetArgs>? OnDragLeave { get; init; }

    /// <summary>
    /// The operations the target accepts. Each callback's <see cref="DragTargetArgs.AcceptedOperation"/> starts at
    /// their negotiation with the source's (<see cref="DragOperationNegotiation.Negotiate"/>).
    /// </summary>
    public DragOperations AcceptedOperations { get; init; } = DragOperations.All;
}

/// <summary>The argument of a drop target's callbacks.</summary>
public sealed class DragTargetArgs
{
    /// <summary>Creates the arguments; <see cref="AcceptedOperation"/> starts at <see cref="DragOperations.None"/>.</summary>
    public DragTargetArgs(DragData data, Point position, DragOperations allowedOperations)
    {
        Data = data;
        Position = position;
        AllowedOperations = allowedOperations;
    }

    /// <summary>The drag's payload.</summary>
    public DragData Data { get; }

    /// <summary>The pointer's position in the target view (physical).</summary>
    public Point Position { get; }

    /// <summary>The operations the source allows.</summary>
    public DragOperations AllowedOperations { get; }

    /// <summary>The operation the target accepts; <see cref="DragOperations.None"/> rejects the drag.</summary>
    public DragOperations AcceptedOperation { get; set; }
}
