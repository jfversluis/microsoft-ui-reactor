# UseService

Resolves `T` once per component instance and scope, from the nearest provided [`ReactorServices.Scope`](service-types.md#scope), else [`ReactorServices.Default`](service-types.md#default). Throws when neither exists or the service isn't registered. Follows the hook rules.

```csharp
public static T UseService<T>(this RenderContext context) where T : notnull
```

An extension method on [`RenderContext`](../components/RenderContext.md), declared in `ServiceHooks`. Package: `Microsoft.UI.Reactor.Core`. Add `using Microsoft.UI.Reactor.Core;`.

**Learn more:** [Services and dependency injection](../../services.md), [Hooks](../../hooks.md)

## Use from a class component

Class components can call the same hook directly. These overloads forward to the ones above:

```csharp
protected T UseService<T>() where T : notnull
```
