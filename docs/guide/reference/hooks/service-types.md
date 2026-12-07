# Service scopes

The scope a host provides to its tree, and the process-wide fallback.

**Learn more:** [Services and dependency injection](../../services.md)

## `ReactorServices`

Where components find their services (spec 907 SV2–SV4).

```csharp
public static class ReactorServices
```

Namespace: `Microsoft.UI.Reactor.Core`. Package: `Microsoft.UI.Reactor.Core`.

### Properties

#### `Default`

A process-wide scope the app opts into (SV4): used by hosts that have no services of their own, and by `UseService` where no host provided a scope. Null by default: nothing falls back silently.

```csharp
public static ServiceScope? Default  // get, set
```

### Fields

#### `Scope`

The scope a host provides to its tree; null where no host provided one yet. Provide another [`ServiceScope`](#servicescope) object to a subtree to give it other services. The MAUI renderer mounts the subtree again under a different scope object (spec 907 SV5); other renderers re-render it, and `UseService` resolves again from the new scope.

```csharp
public static readonly Context<ServiceScope?> Scope
```

## `ServiceScope`

What a host provides to the components it renders (spec 907 SV1): an [`IServiceProvider`](https://learn.microsoft.com/dotnet/api/system.iserviceprovider) with a stable identity, the object itself. `UseService` memoizes what it resolved with the scope it came from, so a component that renders under another scope resolves again, and never compares resolved services.

```csharp
public sealed class ServiceScope
```

Namespace: `Microsoft.UI.Reactor.Core`. Package: `Microsoft.UI.Reactor.Core`.

### Constructors

#### `ServiceScope`

```csharp
public ServiceScope(IServiceProvider provider, string? name = null)
```

**Parameters**

| Name | Type | Default | Description |
| --- | --- | --- | --- |
| `provider` | `IServiceProvider` |  | The services, such as a MAUI window's scope or an app's root provider. |
| `name` | `string?` | `null` | A name for diagnostics. |

### Properties

#### `Name`

The name given for diagnostics, if any.

```csharp
public string? Name  // get
```

#### `Provider`

The services this scope resolves from.

```csharp
public IServiceProvider Provider  // get
```

### Methods

#### `ToString`

Returns a string that represents this object.

```csharp
public override string ToString()
```
