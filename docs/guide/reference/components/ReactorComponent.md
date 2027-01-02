# ReactorComponent

The framework-neutral base of every stateful component (spec 901). A component holds a [`RenderContext`](RenderContext.md) that tracks its hook state across re-renders. A renderer derives its own component base from it (WinUI's `Component`, whose `Render` returns its `Element`), adding that framework's hook shortcuts.

```csharp
public abstract class ReactorComponent
```

Namespace: `Microsoft.UI.Reactor.Core`. Package: `Microsoft.UI.Reactor.Core`.

**Learn more:** [Components](../../components.md)

## Constructors

### `ReactorComponent`

```csharp
protected ReactorComponent()
```

## Methods

### `Render`

Override to describe the UI. Use UseState, UseEffect, etc. from the context. Must call hooks in the same order every render.

```csharp
public abstract ReactorElement? Render()
```

### `ShouldUpdate`

Controls whether this propless component should re-render when its parent re-renders. Default: false — propless components only re-render from their own state changes or context changes. Override and return true to re-render whenever the parent re-renders and creates this component's element again; an element instance the parent hands back unchanged (cached, or a pass the parent itself skipped) re-renders it only when a context it reads changed, whatever this returns. Overriding it is rarely needed: context reads through UseContext are already tracked, and other data the component shows belongs in state, a context or an observable. A `Component<TProps>` never calls this overload; it uses `ShouldUpdate(oldProps, newProps)`.

```csharp
protected virtual bool ShouldUpdate()
```

## Hooks

- [`UseCallback`](../hooks/UseCallback.md)
- [`UseCollection`](../hooks/UseCollection.md)
- [`UseContext`](../hooks/UseContext.md)
- [`UseEffect`](../hooks/UseEffect.md)
- [`UseExternalStore`](../hooks/UseExternalStore.md)
- [`UseMemo`](../hooks/UseMemo.md)
- [`UseObservable`](../hooks/UseObservable.md)
- [`UseObservableProperty`](../hooks/UseObservableProperty.md)
- [`UseOptionalService`](../hooks/UseOptionalService.md)
- [`UsePersisted`](../hooks/UsePersisted.md)
- [`UseReducer`](../hooks/UseReducer.md)
- [`UseRef`](../hooks/UseRef.md)
- [`UseService`](../hooks/UseService.md)
- [`UseState`](../hooks/UseState.md)
