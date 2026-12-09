using System.Reflection.Metadata;

[assembly: global::System.Reflection.Metadata.MetadataUpdateHandler(typeof(Microsoft.UI.Reactor.Hosting.HotReload))]

namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// Re-renders every live tree after a .NET Hot Reload edit, so changed <c>Render</c> methods show
/// immediately. Component state is kept: the components are the same instances, and state whose
/// value is of an edited type is migrated to the type's new shape (spec 049 §6, spec 907 §6).
/// </summary>
internal static class HotReload
{
    internal static void UpdateApplication(Type[]? updatedTypes) =>
        ReactorRoot.RerenderAll(TypesToMigrate(updatedTypes, MetadataUpdater.IsSupported));

    /// <summary>
    /// The edited types the pass migrates: none without the runtime's metadata updates (the reflection-bearing migration is
    /// then unreachable, and trimmed under NativeAOT, spec 049 §8) or for a whole-assembly reload (no list).
    /// </summary>
    internal static IReadOnlySet<Type>? TypesToMigrate(Type[]? updatedTypes, bool supported) =>
        !supported || updatedTypes is null || updatedTypes.Length == 0 ? null : new HashSet<Type>(updatedTypes);
}
