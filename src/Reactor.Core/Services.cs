namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// What a host provides to the components it renders (spec 907 SV1): an <see cref="IServiceProvider"/> with a stable
/// identity, the object itself. <c>UseService</c> memoizes what it resolved with the scope it came from, so a component
/// that renders under another scope resolves again, and never compares resolved services.
/// </summary>
public sealed class ServiceScope
{
    /// <param name="provider">The services, such as a MAUI window's scope or an app's root provider.</param>
    /// <param name="name">A name for diagnostics.</param>
    public ServiceScope(IServiceProvider provider, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        Provider = provider;
        Name = name;
    }

    /// <summary>The services this scope resolves from.</summary>
    public IServiceProvider Provider { get; }

    /// <summary>The name given for diagnostics, if any.</summary>
    public string? Name { get; }

    public override string ToString() => Name ?? $"ServiceScope({Provider.GetType().Name})";
}

/// <summary>Where components find their services (spec 907 SV2–SV4).</summary>
public static class ReactorServices
{
    /// <summary>
    /// The scope a host provides to its tree; null where no host provided one yet. Provide another <see cref="ServiceScope"/>
    /// object to a subtree to give it other services. The MAUI renderer mounts the subtree again under a different scope
    /// object (spec 907 SV5); other renderers re-render it, and <c>UseService</c> resolves again from the new scope.
    /// </summary>
    public static readonly Context<ServiceScope?> Scope = new(null);

    /// <summary>
    /// A process-wide scope the app opts into (SV4): used by hosts that have no services of their own, and by
    /// <c>UseService</c> where no host provided a scope. Null by default: nothing falls back silently.
    /// </summary>
    public static ServiceScope? Default { get; set; }
}

/// <summary>Reads services from the scope the tree is rendered under (spec 907 SV1, SV3).</summary>
public static class ServiceHooks
{
    /// <summary>
    /// Resolves <typeparamref name="T"/> once per component instance and scope, from the nearest provided
    /// <see cref="ReactorServices.Scope"/>, else <see cref="ReactorServices.Default"/>. Throws when neither exists or the
    /// service isn't registered. Follows the hook rules.
    /// </summary>
    public static T UseService<T>(this RenderContext context) where T : notnull
    {
        var slot = Resolve<T>(context, required: true);
        return slot.Value!;
    }

    /// <summary>As <see cref="UseService{T}"/>, but <c>default</c> when the service isn't registered. Still throws without a scope.</summary>
    public static T? UseOptionalService<T>(this RenderContext context) => Resolve<T>(context, required: false).Value;

    private sealed class Slot<T>(ServiceScope scope, T? value)
    {
        public ServiceScope Scope { get; } = scope;
        public T? Value { get; } = value;
    }

    private static Slot<T> Resolve<T>(RenderContext context, bool required)
    {
        ArgumentNullException.ThrowIfNull(context);
        var provided = context.UseContext(ReactorServices.Scope);
        var memo = context.UseRef<Slot<T>?>(null);
        var scope = provided ?? ReactorServices.Default ?? throw new InvalidOperationException(
            $"UseService<{typeof(T).Name}>() found no services: no ServiceScope is provided above this component. Provide one " +
            "(ReactorServices.Scope.Provide(new ServiceScope(provider), tree), which hosts that have services do for you), " +
            "or set ReactorServices.Default.");
        if (memo.Current is { } slot && ReferenceEquals(slot.Scope, scope)) return slot;
        var service = scope.Provider.GetService(typeof(T));
        if (service is null && required)
            throw new InvalidOperationException($"No service of type {typeof(T).FullName} is registered in {scope}.");
        return memo.Current = new Slot<T>(scope, service is null ? default : (T)service);
    }
}
