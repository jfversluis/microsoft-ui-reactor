# Component

Base class for stateful components (like React class components, but using hooks). Components hold a RenderContext that tracks their hook state across re-renders. The shared hooks (`UseState`, `UseEffect`, …) come from [`ReactorComponent`](ReactorComponent.md), the framework-neutral base (spec 901); this class adds WinUI's.

```csharp
public abstract class Component : ReactorComponent
```

Namespace: `Microsoft.UI.Reactor.Core`. Inherits from [`ReactorComponent`](ReactorComponent.md).

**Learn more:** [Components](../../components.md)

## Constructors

### `Component`

```csharp
protected Component()
```

## Methods

### `PickFileAsync`

Opens a single-file picker owned by this component's window. Not a hook: call from a UI-thread event handler.

```csharp
protected Task<PickFileResult?> PickFileAsync(FilePickerOptions options)
```

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [`FilePickerOptions`](../hosting/file-pickers.md#filepickeroptions) |  |

### `PickFolderAsync`

Opens a single-folder picker owned by this component's window. Not a hook: call from a UI-thread event handler.

```csharp
protected Task<PickFolderResult?> PickFolderAsync(FolderPickerOptions options)
```

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [`FolderPickerOptions`](../hosting/file-pickers.md#folderpickeroptions) |  |

### `PickMultipleFilesAsync`

Opens a multiple-file picker owned by this component's window. Not a hook: call from a UI-thread event handler.

```csharp
protected Task<IReadOnlyList<PickFileResult>> PickMultipleFilesAsync(FilePickerOptions options)
```

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [`FilePickerOptions`](../hosting/file-pickers.md#filepickeroptions) |  |

### `PickMultipleFoldersAsync`

Opens a multiple-folder picker owned by this component's window. Not a hook: call from a UI-thread event handler.

```csharp
protected Task<IReadOnlyList<PickFolderResult>> PickMultipleFoldersAsync(FolderPickerOptions options)
```

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [`FolderPickerOptions`](../hosting/file-pickers.md#folderpickeroptions) |  |

### `PickSaveFileAsync`

Opens a save-file picker owned by this component's window. Not a hook: call from a UI-thread event handler.

```csharp
protected Task<PickFileResult?> PickSaveFileAsync(SaveFilePickerOptions options)
```

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [`SaveFilePickerOptions`](../hosting/file-pickers.md#savefilepickeroptions) |  |

### `Render`

Override to describe the UI. Use UseState, UseEffect, etc. from the context. Must call hooks in the same order every render.

```csharp
public abstract Element Render()
```

## Hooks

- [`UseAnimatedValue`](../hooks/UseAnimatedValue.md)
- [`UseAnnounce`](../hooks/UseAnnounce.md)
- [`UseBreakpoint`](../hooks/UseBreakpoint.md)
- [`UseClosingGuard`](../hooks/UseClosingGuard.md)
- [`UseColorScheme`](../hooks/UseColorScheme.md)
- [`UseCommand`](../hooks/UseCommand.md)
- [`UseDataSource`](../hooks/UseDataSource.md)
- [`UseDisplays`](../hooks/UseDisplays.md)
- [`UseDpi`](../hooks/UseDpi.md)
- [`UseHighContrast`](../hooks/UseHighContrast.md)
- [`UseHighContrastScheme`](../hooks/UseHighContrastScheme.md)
- [`UseInfiniteResource`](../hooks/UseInfiniteResource.md)
- [`UseIntl`](../hooks/UseIntl.md)
- [`UseIsActive`](../hooks/UseIsActive.md)
- [`UseIsCovered`](../hooks/UseIsCovered.md)
- [`UseIsDarkTheme`](../hooks/UseIsDarkTheme.md)
- [`UseMutation`](../hooks/UseMutation.md)
- [`UseNavigation`](../hooks/UseNavigation.md)
- [`UseNavigationLifecycle`](../hooks/UseNavigationLifecycle.md)
- [`UseObservableTree`](../hooks/UseObservableTree.md)
- [`UseOpenWindow`](../hooks/UseOpenWindow.md)
- [`UseReducedMotion`](../hooks/UseReducedMotion.md)
- [`UseResource`](../hooks/UseResource.md)
- [`UseSystemBackButton`](../hooks/UseSystemBackButton.md)
- [`UseTrayIcon`](../hooks/UseTrayIcon.md)
- [`UseWindow`](../hooks/UseWindow.md)
- [`UseWindowAspectRatio`](../hooks/UseWindowAspectRatio.md)
- [`UseWindowDragMove`](../hooks/UseWindowDragMove.md)
- [`UseWindowPosition`](../hooks/UseWindowPosition.md)
- [`UseWindowSize`](../hooks/UseWindowSize.md)
- [`UseWindowState`](../hooks/UseWindowState.md)
