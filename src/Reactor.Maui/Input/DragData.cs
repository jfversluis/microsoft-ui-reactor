using Microsoft.Maui.Graphics;

namespace Microsoft.UI.Reactor.Input;

// WinUI's drag-and-drop types under their full names (spec 072 §3.1, §3.3.4). In process only: typed payloads, text
// and custom formats. Source compatible with WinUI's for those members, not binary interchangeable.

/// <summary>
/// A drag's payload: typed payloads, text and custom formats, in process. The source's <c>GetData</c> is called once
/// when the drag starts, and every target of that drag reads the same instance.
/// </summary>
public sealed class DragData
{
    /// <summary>The format id of text, WinUI's <c>StandardDataFormats.Text</c>.</summary>
    internal const string TextFormatId = "Text";

    private readonly Dictionary<string, object?> _formats = new(StringComparer.Ordinal);

    /// <summary>Creates an empty payload; add formats with the <c>With…</c> methods.</summary>
    public DragData() { }

    /// <summary>A payload holding <paramref name="text"/>.</summary>
    public static DragData Text(string text) => new DragData().WithText(text);

    /// <summary>A payload holding <paramref name="payload"/> under <typeparamref name="T"/>'s typed format.</summary>
    public static DragData Typed<T>(T payload) => new DragData().WithTypedPayload(payload);

    /// <summary>The format id of a typed payload of <typeparamref name="T"/>.</summary>
    public static string TypedFormatId<T>() => "reactor/typed/" + typeof(T).FullName;

    /// <summary>The format ids this payload holds.</summary>
    public IReadOnlyCollection<string> AvailableFormats => [.. _formats.Keys];

    /// <summary>Whether the payload holds <paramref name="formatId"/>.</summary>
    public bool HasFormat(string formatId) => _formats.ContainsKey(formatId);

    /// <summary>Adds text; a drop on a view outside Reactor reads it.</summary>
    public DragData WithText(string text)
    {
        _formats[TextFormatId] = text;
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

    /// <summary>The text, if the payload holds one.</summary>
    public bool TryGetText(out string value) => TryGet(TextFormatId, out value);

    /// <summary>The typed payload of <typeparamref name="T"/>, if the payload holds one.</summary>
    public bool TryGetTypedPayload<T>(out T payload) => TryGet(TypedFormatId<T>(), out payload);

    /// <summary>The value under <paramref name="formatId"/>, if the payload holds one of type <typeparamref name="T"/>.</summary>
    public bool TryGetCustomFormat<T>(string formatId, out T value) => TryGet(formatId, out value);

    private bool TryGet<T>(string formatId, out T value)
    {
        if (_formats.TryGetValue(formatId, out var stored) && stored is T cast)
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

    /// <summary>When it returns false, the drag is cancelled as it starts.</summary>
    public Func<bool>? CanDrag { get; init; }

    /// <summary>Called once when the drag ends: the committed operation, or <see cref="DragOperations.None"/> and cancelled.</summary>
    public Action<DragEndContext>? OnEnd { get; init; }
}

/// <summary>A drop target's configuration, set by <c>.OnDrop</c>, <c>.OnDragEnter</c>, <c>.OnDragOver</c> and <c>.OnDragLeave</c>.</summary>
public sealed record DropTargetConfig
{
    /// <summary>The drop handler with the full <see cref="DragTargetArgs"/>.</summary>
    public Action<DragTargetArgs>? OnDrop { get; init; }

    /// <summary>The typed drop handler; it runs instead of <see cref="OnDrop"/> when set.</summary>
    public Action<DragTargetArgs>? TypedDrop { get; init; }

    /// <summary>Called when a drag enters the view, before its first <see cref="OnDragOver"/>.</summary>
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
