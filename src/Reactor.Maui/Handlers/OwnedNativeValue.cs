namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// The native-property side of <see cref="OwnedNativeValue"/>: WinUI's dependency properties on Windows, a fake in the
/// headless tests. A property is an opaque key (a <c>DependencyProperty</c>).
/// </summary>
internal interface INativeValuePort
{
    /// <summary>The "no local value" marker (<c>DependencyProperty.UnsetValue</c>).</summary>
    object Unset { get; }

    /// <summary>The native's local value of the property (<c>ReadLocalValue</c>): <see cref="Unset"/> or the value.</summary>
    object ReadLocal(object native, object property);

    void Write(object native, object property, object value);

    /// <summary><c>ClearValue</c>: the default (theme, style) returns.</summary>
    void Clear(object native, object property);

    /// <summary>Calls <paramref name="changed"/> after every change of the property's value on the native, until disposed.</summary>
    IDisposable Watch(object native, object property, Action changed);
}

/// <summary>
/// Spec 908 G-14, WCX2, WK2: a native value Reactor writes, recorded at the add and restored only while Reactor still owns
/// it. At the add the exact native, the property, the prior local value (<see cref="INativeValuePort.Unset"/> or the value
/// object) and Reactor's value are recorded, and the property is watched. Reactor owns the value while the native's local
/// value is the one it wrote (by reference; a value type by equality) and no change was seen outside Reactor's own writes
/// (that is a newer owner: the app's code, MAUI's mapper, another library). At release, on the recorded native: prior unset
/// → <c>ClearValue</c> (the default returns and follows theme and style); a prior value → written back; a newer owner →
/// nothing. Either way the watch ends.
/// </summary>
internal sealed class OwnedNativeValue
{
    private readonly INativeValuePort _port;
    private readonly object _prior;
    private IDisposable? _watch;
    private object _written;
    private bool _writing;

    private OwnedNativeValue(INativeValuePort port, object native, object property, object value)
    {
        _port = port;
        Native = native;
        Property = property;
        _prior = port.ReadLocal(native, property);
        _written = value;
        WriteOwn(value);
        _watch = port.Watch(native, property, OnChanged);
    }

    /// <summary>The native the value was written to (the cleanup's target, even after the view's handler changed).</summary>
    public object Native { get; }

    public object Property { get; }

    /// <summary>Whether a change outside Reactor's writes was seen (a newer owner).</summary>
    public bool Superseded { get; private set; }

    public bool Released { get; private set; }

    /// <summary>Whether Reactor still owns the value: not superseded, and the local value is still Reactor's.</summary>
    public bool Owned => !Released && !Superseded && Same(_port.ReadLocal(Native, Property), _written);

    /// <summary>Records the native's prior local value and writes <paramref name="value"/> over it.</summary>
    public static OwnedNativeValue Take(INativeValuePort port, object native, object property, object value) =>
        new(port, native, property, value);

    /// <summary>A changed declaration: written while Reactor owns the value; a newer owner's value is left.</summary>
    public void Rewrite(object value)
    {
        if (!Owned) return;
        _written = value;
        WriteOwn(value);
    }

    /// <summary>Restores the prior value if Reactor still owns it, and stops watching. Idempotent.</summary>
    public void Release()
    {
        if (Released) return;
        var owned = Owned;
        Released = true;
        _watch?.Dispose();
        _watch = null;
        if (!owned) return;
        _writing = true;
        try
        {
            if (ReferenceEquals(_prior, _port.Unset)) _port.Clear(Native, Property);
            else _port.Write(Native, Property, _prior);
        }
        finally
        {
            _writing = false;
        }
    }

    private void WriteOwn(object value)
    {
        _writing = true;
        try
        {
            _port.Write(Native, Property, value);
        }
        finally
        {
            _writing = false;
        }
    }

    private void OnChanged()
    {
        if (_writing || Released) return;
        Superseded = true;
    }

    private static bool Same(object current, object written) =>
        ReferenceEquals(current, written) || written.GetType().IsValueType && written.Equals(current);
}
