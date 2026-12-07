# UseOptionalService

As [`UseService`](UseService.md), but `default` when the service isn't registered. Still throws without a scope.

```csharp
public static T? UseOptionalService<T>(this RenderContext context)
```

An extension method on [`RenderContext`](../components/RenderContext.md), declared in `ServiceHooks`. Package: `Microsoft.UI.Reactor.Core`. Add `using Microsoft.UI.Reactor.Core;`.

**Learn more:** [Services and dependency injection](../../services.md), [Hooks](../../hooks.md)

## Use from a class component

Class components can call the same hook directly. These overloads forward to the ones above:

```csharp
protected T? UseOptionalService<T>()
```
