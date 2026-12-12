#if REACTOR_INTEROP
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Controls.Maps;
using Microsoft.UI.Reactor.Wrappers;
using SkiaSharp.Views.Maui.Controls;
using Syncfusion.Maui.Toolkit.Charts;
using Syncfusion.Maui.Toolkit.SegmentedControl;
using Syncfusion.Maui.Toolkit.Shimmer;
using Syncfusion.Maui.Toolkit.TextInputLayout;
using Map = Microsoft.Maui.Controls.Maps.Map;
// The generated factory is named after the control (SegmentedElement.SfSegmentedControl(…)), and an attribute on the
// record binds names in the record's scope, so nameof() names the control through an alias.
using ChartType = Syncfusion.Maui.Toolkit.Charts.SfCircularChart;
using ExpanderType = CommunityToolkit.Maui.Views.Expander;
using MapControl = Microsoft.Maui.Controls.Maps.Map;
using SegmentedType = Syncfusion.Maui.Toolkit.SegmentedControl.SfSegmentedControl;

namespace Reactor.Maui.DeviceTests.Wrappers;

// Spec 907 §5.4 (4f-3): the validation set's generated wrappers, as an app declares them. The device fixtures
// (WrapperFixtures.Libraries.cs) and the headless suite (tests/Reactor.Maui.Wrappers.Tests, which compiles this file
// against the same packages) use them; the generator's snapshots are of these declarations.

/// <summary>WG5, WG6, WG11: the selection is controlled; the items and the selection wait for the first parent (X2, X2b).</summary>
[GenerateReactorWrapper(typeof(SfSegmentedControl))]
[WrapControlled(nameof(SegmentedType.SelectedIndex), ChangedEvent = nameof(SegmentedType.SelectionChanged), Arg = nameof(Syncfusion.Maui.Toolkit.SegmentedControl.SelectionChangedEventArgs.NewIndex))]
[WrapAfterParent(nameof(SegmentedType.ItemsSource))]
[WrapAfterParent(nameof(SegmentedType.SelectedIndex), After = nameof(SegmentedType.ItemsSource))]
public partial record SegmentedElement;

/// <summary>WG7a: Content, LeadingView and TrailingView are Controls-view slots.</summary>
[GenerateReactorWrapper(typeof(SfTextInputLayout))]
public partial record TextInputLayoutElement;

/// <summary>WG7a: Content and CustomView.</summary>
[GenerateReactorWrapper(typeof(SfShimmer))]
public partial record ShimmerElement;

/// <summary>WG7c: the chart's series collection, updated in place.</summary>
[GenerateReactorWrapper(typeof(SfCircularChart))]
[WrapCollection(nameof(ChartType.Series))]
public partial record CircularChartElement;

/// <summary>A non-visual target: a child of <see cref="CircularChartElement.Series"/>.</summary>
[GenerateReactorObject(typeof(DoughnutSeries))]
public partial record DoughnutSeriesElement;

/// <summary>WG8: PaintSurface reports inside the draw.</summary>
[GenerateReactorWrapper(typeof(SKCanvasView))]
public partial record CanvasElement;

/// <summary>WG7c over a getter-only collection: the map's pins.</summary>
[GenerateReactorWrapper(typeof(Map))]
[WrapCollection(nameof(MapControl.Pins), Move = false)]
public partial record MapViewElement;

/// <summary>A non-visual target: a child of <see cref="MapViewElement.Pins"/>.</summary>
[GenerateReactorObject(typeof(Pin))]
public partial record PinElement;

/// <summary>WG7b: Header and Content are IView slots; IsExpanded is controlled through ExpandedChanged.</summary>
[GenerateReactorWrapper(typeof(Expander))]
[WrapControlled(nameof(ExpanderType.IsExpanded), ChangedEvent = nameof(ExpanderType.ExpandedChanged), Arg = nameof(ExpandedChangedEventArgs.IsExpanded))]
public partial record ExpanderElement;

[GenerateReactorWrapper(typeof(AvatarView))]
public partial record AvatarElement;
#endif
