using System.Reflection;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Spec 905 §4.6 (4d-3): every public <see cref="ViewModifiers"/> property has exactly one claim — a look descriptor
/// (4d-1's matrix covers it), a 4d-3 case, an event case, a named covering test, or an exclusion with a reason.
/// </summary>
public sealed class ModifierCensusTests
{
    // The 4d-3 cases (set, update, equal render, clear), named by the tests that hold them on each registry.
    private static readonly Dictionary<string, string> FourD3 = new(StringComparer.Ordinal)
    {
        [nameof(ViewModifiers.FlowDirection)] = $"controls: {nameof(FlowAndAccessibilityTests)}.{nameof(FlowAndAccessibilityTests.ControlsDirection_IsSetUpdatedAndClearedWithOneWriteEach)}; direct: {nameof(FlowAndAccessibilityTests)}.{nameof(FlowAndAccessibilityTests.DirectDirection_IsAFieldMappedOnce_AndInvalidatesMeasure)}",
        [nameof(ViewModifiers.IsInAccessibleTree)] = $"both: {nameof(FlowAndAccessibilityTests)}.{nameof(FlowAndAccessibilityTests.EveryFinalState_ReachedFromADirtyNative_EqualsAFreshOne)}, {nameof(FlowAndAccessibilityTests.ADeclarationOnlyChange_EnforcesOnce_AndAnEqualRenderNothing)}",
        [nameof(ViewModifiers.ExcludedWithChildren)] = $"both: {nameof(FlowAndAccessibilityTests)}.{nameof(FlowAndAccessibilityTests.EveryFinalState_ReachedFromADirtyNative_EqualsAFreshOne)}, {nameof(FlowAndAccessibilityTests.ADeclarationOnlyChange_EnforcesOnce_AndAnEqualRenderNothing)}",
        [nameof(ViewModifiers.SemanticDescription)] = $"direct: {nameof(FlowAndAccessibilityTests)}.{nameof(FlowAndAccessibilityTests.ADirectSemanticClear_WritesAnEmptySemantics_AndANeverSetViewKeepsNull)}; both: {nameof(FlowAndAccessibilityTests.EveryFinalState_ReachedFromADirtyNative_EqualsAFreshOne)}",
        [nameof(ViewModifiers.SemanticHint)] = $"direct: {nameof(FlowAndAccessibilityTests)}.{nameof(FlowAndAccessibilityTests.ADirectSemanticClear_WritesAnEmptySemantics_AndANeverSetViewKeepsNull)}; controls: the device fixture Semantics_Readback (spec 905 §4.7)",
        [nameof(ViewModifiers.SemanticHeadingLevel)] = $"controls: {nameof(FlowAndAccessibilityTests)}.{nameof(FlowAndAccessibilityTests.AControlsHeadingClear_WritesNone_SoMauisSemanticsStaysNonNull)}; direct: {nameof(FlowAndAccessibilityTests.ADirectSemanticClear_WritesAnEmptySemantics_AndANeverSetViewKeepsNull)}; both: {nameof(FlowAndAccessibilityTests.EveryFinalState_ReachedFromADirtyNative_EqualsAFreshOne)}",
    };

    // Events: the recognizer added once, a callback swap without a native write, removal on clear.
    private static readonly Dictionary<string, string> Events = new(StringComparer.Ordinal)
    {
        [nameof(ViewModifiers.OnTap)] = $"{nameof(ModifierTests)}.{nameof(ModifierTests.OnTap_AddsOneRecognizer_ThatCallsTheCurrentCallback_AndIsRemovedWithTheModifier)}",
        [nameof(ViewModifiers.TapCount)] = $"{nameof(ModifierTests)}.{nameof(ModifierTests.OnTap_AddsOneRecognizer_ThatCallsTheCurrentCallback_AndIsRemovedWithTheModifier)}",
        [nameof(ViewModifiers.OnSwipe)] = $"{nameof(FlowAndAccessibilityTests)}.{nameof(FlowAndAccessibilityTests.OnSwipe_AddsFourRecognizersOnce_CallsTheCurrentCallback_AndRemovesThem)}",
        [nameof(ViewModifiers.OnPan)] = $"{nameof(FlowAndAccessibilityTests)}.{nameof(FlowAndAccessibilityTests.OnPan_AddsOneRecognizerOnce_CallsTheCurrentCallback_AndRemovesIt)}",
        // Spec 906 §3.5 (4e-1).
        [nameof(ViewModifiers.OnPointerPressed)] = Pointer,
        [nameof(ViewModifiers.OnPointerMoved)] = Pointer,
        [nameof(ViewModifiers.OnPointerReleased)] = Pointer,
        [nameof(ViewModifiers.OnPointerEntered)] = Pointer,
        [nameof(ViewModifiers.OnPointerExited)] = Pointer,
        [nameof(ViewModifiers.Pinch)] = $"{nameof(InteractionTests)}.{nameof(InteractionTests.APinch_IsRetired_WhenItsViewGetsANewHandler_AndTheNextPinchWorks)}, {nameof(InteractionTests.AndroidPinch_InvertsMauisValues_WithTheScaleCapturedAtStarted_AndWritingScaleMidPinchChangesNothing)}",
        [nameof(ViewModifiers.Pan)] = $"{nameof(InteractionTests)}.{nameof(InteractionTests.BothPanShapes_ShareOneRecognizer_AndEachReceivesItsOwn)}",
        [nameof(ViewModifiers.DragSource)] = $"{nameof(InteractionTests)}.{nameof(InteractionTests.ClearingOnDragStartMidSession_KeepsTheRecognizer_UntilTheTerminal_WhichRemovesItAfterMauisEnumeration)}",
        [nameof(ViewModifiers.DropTarget)] = $"{nameof(InteractionTests)}.{nameof(InteractionTests.TwoRejectedVisits_EachEnterOnce_AndARejectedDropsVisit_IsClearedAtTheTerminal)}",
    };

    private const string Pointer =
        $"{nameof(InteractionTests)}.{nameof(InteractionTests.PointerModifiers_ShareOneRecognizer_AddedOnce_CallbacksSwappedWithoutAWrite_RemovedWithTheLast)}";

    // Covered by named tests with mutation evidence elsewhere.
    private static readonly Dictionary<string, string> Covered = new(StringComparer.Ordinal)
    {
        [nameof(ViewModifiers.AutomationId)] = $"{nameof(PageAuditTests)}.{nameof(PageAuditTests.AViewsAutomationId_IsSetAtMount_AndAChange_WritesNothing_AndWarnsOncePerView)}",
        [nameof(ViewModifiers.AnimationConfig)] = "Animation.AnimationMatrixTests (spec 905 §3.6)",
        [nameof(ViewModifiers.ElementTransition)] = "Animation.AnimationExitTests (spec 905 §3.6)",
        [nameof(ViewModifiers.Style)] = $"{nameof(StyleTests)} (spec 905 §2.7)",
        [nameof(ViewModifiers.StyleClass)] = $"{nameof(StyleTests)} (spec 905 §2.7)",
        [nameof(ViewModifiers.Configure)] = $"{nameof(ModifierTests)}.{nameof(ModifierTests.Set_RunsAgainstTheNativeView_OnMountAndUpdate)}",
        [nameof(ViewModifiers.GridRow)] = "the layout tests (placement)",
        [nameof(ViewModifiers.GridColumn)] = "the layout tests (placement)",
        [nameof(ViewModifiers.GridRowSpan)] = "the layout tests (placement)",
        [nameof(ViewModifiers.GridColumnSpan)] = "the layout tests (placement)",
        [nameof(ViewModifiers.FlexGrow)] = "the layout tests (placement)",
        [nameof(ViewModifiers.FlexShrink)] = "the layout tests (placement)",
        [nameof(ViewModifiers.FlexBasis)] = "the layout tests (placement)",
        [nameof(ViewModifiers.FlexAlignSelf)] = "the layout tests (placement)",
        [nameof(ViewModifiers.AbsoluteBounds)] = "the layout tests (placement)",
        [nameof(ViewModifiers.AbsoluteFlags)] = "the layout tests (placement)",
        // Spec 906 §7.5 (4e-2).
        [nameof(ViewModifiers.ContextFlyout)] = $"{nameof(DesktopTests)}.{nameof(DesktopTests.AMenu_IsBuiltFromTheLiveRecords_AtEachPresentation_AndNothingToShowIsNoMenu)}, {nameof(DesktopTests.ClearingTheFlyout_RetiresThatInstanceOnce_AndARedeclaration_InstallsANewOne)}",
        [nameof(ViewModifiers.ToolTip)] = $"{nameof(DesktopTests)}.{nameof(DesktopTests.AControlsToolTip_IsSetAndUpdated_AndNullOrEmpty_LeaveThePropertyUnset)}, {nameof(DesktopTests.ADirectToolTip_FollowsWithOneRemapPerChange_NoneOnAnEqualRender_AndTheViewStaysDirect)}",
        [nameof(ViewModifiers.TabIndex)] = $"{nameof(TabOrderTests)}.{nameof(TabOrderTests.TheOrder_IsWinUIs_SetBeforeUnsetAscending_TiesInTreeOrder_ExcludedHiddenAndDisabledLeftOut)}",
        [nameof(ViewModifiers.IsTabStop)] = $"{nameof(TabOrderTests)}.{nameof(TabOrderTests.EachCandidate_HasOneNextAndOnePredecessor_TheLastWraps_AndNoExcludedViewIsNamedOrGivenANext)}",
        // Spec 907 OM (4f-1).
        [nameof(ViewModifiers.OnMount)] = $"{nameof(XamlHostTests)}.{nameof(XamlHostTests.OM1_OnMountRunsOncePerNative_AcrossRendersAndARebind_AndOnUnmountOnceBeforeTheRelease)}",
        [nameof(ViewModifiers.OnUnmount)] = $"{nameof(XamlHostTests)}.{nameof(XamlHostTests.OM3_AThrowingUnmountAction_IsReported_AndTheReleaseStillRuns)}",
    };

    // The 45 keys before 4d-3, its three, 4e-1's nine, 4e-2's four and 4f-1's two.
    private const int KeyFloor = 63;

    private static IReadOnlyList<string> Keys() =>
        [.. typeof(ViewModifiers).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true })
            .Select(p => p.Name)];

    private static bool IsLook(string key) =>
        LookProperties.All.Any(p => p.OwnerType == typeof(ViewElement) && p.Name == key);

    [Fact]
    public void EveryModifier_HasExactlyOneClaim()
    {
        var keys = Keys();
        Assert.True(keys.Count >= KeyFloor, $"{keys.Count} modifier keys, fewer than the floor {KeyFloor}");
        var problems = new List<string>();
        foreach (var key in keys)
        {
            var claims = (IsLook(key) ? 1 : 0) + (FourD3.ContainsKey(key) ? 1 : 0) + (Events.ContainsKey(key) ? 1 : 0) + (Covered.ContainsKey(key) ? 1 : 0);
            if (claims != 1) problems.Add($"{key}: {claims} claims");
        }
        foreach (var key in FourD3.Keys.Concat(Events.Keys).Concat(Covered.Keys))
            if (!keys.Contains(key)) problems.Add($"{key}: claimed, but no such modifier");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void TheLookClaims_AreTheTwentyTwoLookModifiers()
    {
        Assert.Equal(22, Keys().Count(IsLook));
        Assert.True(IsLook(nameof(ViewModifiers.ZIndex)));
        Assert.False(IsLook(nameof(ViewModifiers.FlowDirection)));
    }
}
