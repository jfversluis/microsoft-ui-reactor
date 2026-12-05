# ReactorElement

The framework-neutral base of every Reactor element: an immutable description of a UI node that the reconciler matches across renders. A renderer derives its own element base from it and adds that framework's modifiers; WinUI's `Element` does (spec 901).

```csharp
public abstract record ReactorElement
```

Namespace: `Microsoft.UI.Reactor.Core`. Package: `Microsoft.UI.Reactor.Core`.

**Learn more:** [Reconciliation](../../reconciliation.md)

## Constructors

### `ReactorElement`

```csharp
protected ReactorElement()
```

## Properties

### `Key`

Optional key for stable identity across re-renders (like React's key prop). When set, the reconciler uses it to match elements across list reorderings.

```csharp
public string? Key  // get, init
```
