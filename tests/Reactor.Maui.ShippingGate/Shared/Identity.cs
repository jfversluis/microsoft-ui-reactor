#if !SHIP_PUBLISH
using System.Reflection;

namespace ShipApp;

/// <summary>
/// Hot Reload's premises (spec 071 §2.14 premise 10): no Reactor type shares its full name with another loaded type
/// (ReactorHotReloadCopier matches by full name), and the edit pass the runtime triggers keeps the bridge topology.
/// Reflection only, so it isn't compiled into the trimmed and AOT publishes.
/// </summary>
public static class Identity
{
    public static void CheckNoCollidingTypes()
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        var reactor = assemblies.Where(a => a.GetName().Name!.StartsWith("Microsoft.UI.Reactor", StringComparison.Ordinal)).ToList();
        var owners = new Dictionary<string, List<string>>();
        foreach (var assembly in assemblies)
            foreach (var type in Types(assembly))
                if (type.FullName is { } name)
                {
                    if (!owners.TryGetValue(name, out var list)) owners[name] = list = [];
                    list.Add(assembly.GetName().Name!);
                }
        var shared = reactor.SelectMany(Types).Select(t => t.FullName).OfType<string>().Distinct().Where(n => owners[n].Count > 1).ToList();
        // Reactor's own types are the ones in its namespaces. The rest are emitted into every assembly that uses their
        // feature (the compiler's <PrivateImplementationDetails>, MAUI's GeneratedBindingInterceptors) and are the
        // positive control: the scan does see a full name that two loaded assemblies share.
        var collisions = shared.Where(n => n.StartsWith("Microsoft.UI.Reactor", StringComparison.Ordinal)).ToList();
        var control = shared.Contains("<PrivateImplementationDetails>");
        var seen = owners.ContainsKey("Microsoft.UI.Reactor.Hosting.ReactorRoot") && owners.ContainsKey("Microsoft.UI.Reactor.Maui.Direct.ReactorBridge");
        Ship.Check(reactor.Count >= 2 && seen && control && collisions.Count == 0, "hot reload: no Reactor type's full name collides with another loaded type",
            $"{reactor.Count} Reactor assemblies, {owners.Count} type names, {shared.Count - collisions.Count} generated per-assembly names shared " +
            $"(control {(control ? "seen" : "MISSING")}), Reactor collisions [{string.Join(", ", collisions.Take(5))}]");
    }

    private static Type[] Types(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException partial)
        {
            return [.. partial.Types.OfType<Type>()];
        }
    }

    /// <summary>What the runtime calls after a Hot Reload edit: the Reactor assembly's <c>MetadataUpdateHandler</c>.</summary>
    public static int ApplyMetadataUpdate()
    {
        var handlers = typeof(Microsoft.UI.Reactor.Hosting.ReactorRoot).Assembly.GetCustomAttributes<System.Reflection.Metadata.MetadataUpdateHandlerAttribute>().ToList();
        foreach (var handler in handlers)
            handler.HandlerType.GetMethod("UpdateApplication", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(null, [null]);
        return handlers.Count;
    }
}
#endif
