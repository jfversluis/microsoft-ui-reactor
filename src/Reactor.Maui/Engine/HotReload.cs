[assembly: global::System.Reflection.Metadata.MetadataUpdateHandler(typeof(Microsoft.UI.Reactor.Hosting.HotReload))]

namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// Re-renders every live tree after a .NET Hot Reload edit, so changed <c>Render</c> methods show
/// immediately. Component state is kept: the components are the same instances, and state whose
/// value is of an edited type is migrated to the type's new shape (spec 049 §6, spec 907 §6).
/// </summary>
internal static class HotReload
{
    // The runtime gate (MetadataUpdater.IsSupported) is at the migration's call, in each root's pass (spec 907 §4.6.2 item 8).
    internal static void UpdateApplication(Type[]? updatedTypes) =>
        ReactorRoot.RerenderAll(updatedTypes is { Length: > 0 } ? new HashSet<Type>(updatedTypes) : null);
}
