using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Microsoft.UI.Reactor.Wrappers.Generator;

/// <summary>
/// Spec 907 §5: the generator's .NET MAUI mode. Chosen per target: a <c>[GenerateReactorWrapper]</c> whose control
/// derives from <c>Microsoft.Maui.Controls.BindableObject</c>, or a <c>[GenerateReactorObject]</c>. The attribute
/// vocabulary is the WinUI mode's (spec 058); only the emission differs: a visual target (a <c>View</c>) becomes a
/// <c>ViewElement</c> with a <c>ControlDescriptor</c>, a non-visual one an <c>ObjectElement</c> with an
/// <c>ObjectDescriptor</c>, each registered process-wide (WG4) from the element's static constructor. The WinUI
/// emitter is untouched: a WinUI compilation never reaches this file.
/// </summary>
public sealed partial class WrapperGenerator
{
    private const string ObjectAttributeFqn = "Microsoft.UI.Reactor.Wrappers.GenerateReactorObjectAttribute";
    private const string MauiBindableObject = "Microsoft.Maui.Controls.BindableObject";
    private const string MauiView = "Microsoft.Maui.Controls.View";

    private static readonly DiagnosticDescriptor MauiUnsupportedTarget = new(
        id: "REACTORGEN001",
        title: "Unsupported wrapper target",
        messageFormat: "'{0}' can't be wrapped for .NET MAUI: a [GenerateReactorWrapper] target is a non-abstract class with a public parameterless constructor deriving from Microsoft.Maui.Controls.View; a [GenerateReactorObject] target one deriving from Microsoft.Maui.Controls.BindableObject but not from View",
        category: "Reactor.Wrappers",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MauiTwoWayDefault = new(
        id: "REACTORGEN030",
        title: "Two-way bindable property without [WrapControlled]",
        messageFormat: "'{0}.{1}' binds two-way by default; it is surfaced as a one-way value. Add [WrapControlled(\"{1}\", ChangedEvent = …)] to report the user's changes.",
        category: "Reactor.Wrappers",
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MauiAfterParentDependency = new(
        id: "REACTORGEN031",
        title: "WrapAfterParent dependency isn't deferred",
        messageFormat: "[WrapAfterParent(\"{0}\", After = \"{1}\")]: '{1}' isn't a [WrapAfterParent] member, so the order can't hold; the dependency is ignored",
        category: "Reactor.Wrappers",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MauiAnnotationIgnored = new(
        id: "REACTORGEN032",
        title: "MAUI wrapper annotation has no effect",
        messageFormat: "{0}",
        category: "Reactor.Wrappers",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MauiUnknownName = new(
        id: "REACTORGEN033",
        title: "MAUI wrapper annotation names something that doesn't exist",
        messageFormat: "{0}",
        category: "Reactor.Wrappers",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MauiOnlyOnWinUI = new(
        id: "REACTORGEN034",
        title: ".NET MAUI wrapper annotation on a WinUI target",
        messageFormat: "{0} applies to .NET MAUI targets; '{1}' is a WinUI target, so it has no effect (spec 907 §5)",
        category: "Reactor.Wrappers",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly SymbolDisplayFormat MauiFqn = SymbolDisplayFormat.FullyQualifiedFormat;

    /// <summary>Whether <paramref name="type"/> derives from MAUI's <c>BindableObject</c> (the mode is chosen per target).</summary>
    internal static bool IsMauiTarget(ITypeSymbol type) => DerivesFromName(type, MauiBindableObject);

    // The WinUI mode's name-based test (DerivesFrom), given a name without its global:: prefix.
    private static bool DerivesFromName(ITypeSymbol type, string fqn) => DerivesFrom(type, "global::" + fqn);

    // A type's name without its nullable annotation (a `View?` property is a View slot).
    private static string NameOf(ITypeSymbol type) => type.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString();

    private static bool IsMauiCompilation(Compilation compilation) =>
        compilation.GetTypeByMetadataName(MauiView) is not null &&
        compilation.GetTypeByMetadataName("Microsoft.UI.Xaml.FrameworkElement") is null;

    private static WrapperModel? BuildMauiObjectModel(GeneratorAttributeSyntaxContext ctx, CancellationToken _)
    {
        if (ctx.TargetSymbol is not INamedTypeSymbol element) return null;
        var attr = ctx.Attributes.FirstOrDefault();
        if (attr is null || attr.ConstructorArguments.Length != 1) return null;
        if (attr.ConstructorArguments[0].Value is not INamedTypeSymbol target) return null;
        return BuildMauiModel(element, attr, target, ctx.SemanticModel.Compilation, visual: false);
    }

    /// <summary>The MAUI model and source for <paramref name="element"/> wrapping <paramref name="target"/> (spec 907 §5).</summary>
    private static WrapperModel BuildMauiModel(INamedTypeSymbol element, AttributeData attr, INamedTypeSymbol target, Compilation compilation, bool visual)
    {
        var location = element.Locations.FirstOrDefault();
        var targetName = target.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        var isView = DerivesFromName(target, MauiView);
        // WG1: a visual target is a View, a non-visual one a BindableObject that isn't.
        if (target.TypeKind != TypeKind.Class || target.IsStatic || target.IsAbstract || !IsMauiTarget(target) || isView != visual
            || !target.InstanceConstructors.Any(c => c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Length == 0))
            return WrapperModel.Error(Diagnostic.Create(MauiUnsupportedTarget, location, targetName));

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        Location? AttrLocation(AttributeData a) => a.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? location;
        void Ignored(AttributeData a, string message) => diagnostics.Add(Diagnostic.Create(MauiAnnotationIgnored, AttrLocation(a), message));

        // ── Options and annotations (the WinUI mode's vocabulary, spec 058) ─────────────────────────
        var (autoDiscover, include, exclude) = CommonOptions(attr);
        INamedTypeSymbol? cutoff = null;
        foreach (var na in attr.NamedArguments)
        {
            switch (na.Key)
            {
                case "InheritanceCutoff" when na.Value.Value is INamedTypeSymbol c: cutoff = c; break;
                // Review M4: the WinUI mode's options, explicitly set on a MAUI target, do nothing.
                case "GenerateModifiers":
                case "ObjectProperties":
                case "RegisterAssembly":
                    Ignored(attr, $"{na.Key} applies to WinUI targets; '{targetName}' is a .NET MAUI target (spec 907 §5)");
                    break;
            }
        }

        var controlled = new Dictionary<string, (string? Event, string? Value, AttributeData Attr)>();
        var oneWay = new Dictionary<string, AttributeData>();
        var initial = new Dictionary<string, AttributeData>();
        var collections = new Dictionary<string, AttributeData>();
        var templates = new Dictionary<string, AttributeData>();
        var afterParent = new Dictionary<string, (string? After, AttributeData Attr)>();
        var eventArgs = new Dictionary<string, string[]?>();
        var noMove = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var a in element.GetAttributes())
        {
            var name = a.AttributeClass?.ToDisplayString();
            if (name is null || !name.StartsWith("Microsoft.UI.Reactor.Wrappers.", System.StringComparison.Ordinal)) continue;
            var first = a.ConstructorArguments.Length >= 1 ? a.ConstructorArguments[0].Value as string : null;
            switch (name.Substring("Microsoft.UI.Reactor.Wrappers.".Length))
            {
                case "WrapControlledAttribute" when first is not null:
                {
                    var parsed = ParseControlled(a);
                    if (parsed.Events is not null || parsed.DeferredSet)
                        Ignored(a, $"[WrapControlled(\"{first}\")]: {(parsed.Events is not null ? "Events" : "Deferred")} applies to WinUI targets; '{targetName}' is a .NET MAUI target: name one ChangedEvent (spec 907 WG5)");
                    controlled[first] = (parsed.ChangedEvent, parsed.Arg, a);
                    break;
                }
                case "WrapOneWayAttribute" when first is not null: oneWay[first] = a; break;
                case "WrapInitialAttribute" when first is not null: initial[first] = a; break;
                case "WrapCollectionAttribute" when first is not null:
                    collections[first] = a;
                    if (a.NamedArguments.Any(na => na.Key == "Move" && na.Value.Value is false)) noMove.Add(first);
                    break;
                case "WrapTemplateAttribute" when first is not null: templates[first] = a; break;
                case "WrapAfterParentAttribute" when first is not null:
                    string? after = null;
                    foreach (var na in a.NamedArguments)
                        if (na.Key == "After" && na.Value.Value is string af) after = af;
                    afterParent[first] = (after, a);
                    break;
                case "WrapEventAttribute" when first is not null:
                    string? single = null;
                    string[]? multi = null;
                    foreach (var na in a.NamedArguments)
                    {
                        if (na.Key == "Arg" && na.Value.Value is string s) single = s;
                        else if (na.Key == "Args" && !na.Value.Values.IsDefaultOrEmpty)
                            multi = na.Value.Values.Select(x => x.Value as string).Where(x => x is not null).Select(x => x!).ToArray();
                    }
                    eventArgs[first] = multi ?? (single is null ? null : new[] { single });
                    if (a.NamedArguments.Any(na => na.Key == "Enables"))
                        Ignored(a, $"[WrapEvent(\"{first}\")]: Enables applies to WinUI targets; '{targetName}' is a .NET MAUI target (spec 907 §5)");
                    break;
                case "WrapContentAttribute":
                case "WrapElementSlotAttribute":
                case "WrapConvertAttribute":
                case "WrapAliasAttribute":
                case "WrapManualAttribute":
                case "WrapCommandAttribute":
                case "WrapPanelChildrenAttribute":
                case "WrapPolymorphicAttribute":
                case "WrapDecoratorAttribute":
                case "WrapLifecycleAttribute":
                    Ignored(a, $"[{name.Substring("Microsoft.UI.Reactor.Wrappers.".Length).Replace("Attribute", "")}] applies to WinUI targets; '{targetName}' is a .NET MAUI target (spec 907 §5)");
                    break;
            }
        }

        // Names the element's base record and the author already use.
        var authorDeclared = element.GetMembers().Select(m => m.Name).ToImmutableHashSet();
        var baseRecord = compilation.GetTypeByMetadataName(visual ? "Microsoft.UI.Reactor.Maui.ViewElement" : "Microsoft.UI.Reactor.Maui.ObjectElement");
        var reserved = new HashSet<string>(System.StringComparer.Ordinal) { "EqualityContract", "Descriptor" };
        for (var t = baseRecord; t is not null; t = t.BaseType)
            foreach (var m in t.GetMembers()) reserved.Add(m.Name);

        bool Wanted(string member) => (autoDiscover || include.Contains(member)) && !exclude.Contains(member) && !authorDeclared.Contains(member);

        // ── WG2: the chain below the cutoff ─────────────────────────────────────────────────────────
        var stops = visual
            ? new[] { "Microsoft.Maui.Controls.View", "Microsoft.Maui.Controls.Layout", "Microsoft.Maui.Controls.ContentView", "Microsoft.Maui.Controls.TemplatedView", "Microsoft.Maui.Controls.Compatibility.Layout" }
            : new[] { "Microsoft.Maui.Controls.Element" };
        var chain = new List<INamedTypeSymbol>();
        var cutoffFound = cutoff is null;
        for (var t = target; t is not null; t = t.BaseType)
        {
            var fqn = t.ToDisplayString();
            if (stops.Contains(fqn) || fqn == MauiBindableObject) break;
            if (cutoff is not null && SymbolEqualityComparer.Default.Equals(t, cutoff)) { cutoffFound = true; break; }
            chain.Add(t);
        }
        if (!cutoffFound)
            diagnostics.Add(Diagnostic.Create(MauiAnnotationIgnored, location,
                $"InheritanceCutoff '{cutoff!.Name}' isn't a base of '{targetName}' below MAUI's own types; every property declared below them is surfaced"));

        var members = new List<MauiMember>();
        var events = new List<MauiEvent>();
        var controlErrors = new Dictionary<string, string>(System.StringComparer.Ordinal);
        var seen = new HashSet<string>(System.StringComparer.Ordinal);
        var seenEvents = new HashSet<string>(System.StringComparer.Ordinal);

        foreach (var type in chain)
        {
            foreach (var p in type.GetMembers().OfType<IPropertySymbol>())
            {
                if (p.IsStatic || p.IsIndexer || p.DeclaredAccessibility != Accessibility.Public || IsObsolete(p)) continue;
                if (!seen.Add(p.Name)) continue; // the nearest declaration wins (a `new` re-declaration)
                if (!Wanted(p.Name)) continue;
                if (reserved.Contains(p.Name)) continue;
                var member = ClassifyMauiMember(p, target, compilation, collections, templates, oneWay, initial, controlled, controlErrors);
                if (member is not null) members.Add(member);
            }
            foreach (var e in type.GetMembers().OfType<IEventSymbol>())
            {
                if (e.IsStatic || e.DeclaredAccessibility != Accessibility.Public || IsObsolete(e)) continue;
                if (!seenEvents.Add(e.Name)) continue;
                if (!Wanted(e.Name) || reserved.Contains("On" + e.Name) || authorDeclared.Contains("On" + e.Name)) continue;
                if (ClassifyMauiEvent(e, eventArgs, Ignored, element) is { } info) events.Add(info);
            }
        }

        // A controlled value's event reports through On{P}Changed: it is a callback of its own only when [WrapEvent] asks
        // and the name doesn't collide.
        events.RemoveAll(e => members.Any(m => m.Kind == MauiKind.Controlled && m.EventName == e.Name)
            && (!eventArgs.ContainsKey(e.Name) || members.Any(m => m.Kind == MauiKind.Controlled && m.Name + "Changed" == e.Name)));
        // Review M5: another event named {P}Changed for a controlled P (its event is ChangedEvent) would take the controlled
        // value's callback name.
        foreach (var e in events.Where(e => members.Any(m => m.Kind == MauiKind.Controlled && m.Name + "Changed" == e.Name)).ToList())
        {
            events.Remove(e);
            diagnostics.Add(Diagnostic.Create(MauiAnnotationIgnored, controlled.TryGetValue(e.Name.Substring(0, e.Name.Length - "Changed".Length), out var c) ? AttrLocation(c.Attr) : location,
                $"'{targetName}.{e.Name}' isn't surfaced: its callback On{e.Name} is the controlled value's; use [WrapEvent] on another name or Exclude it"));
        }

        // Review M3: an annotation naming something that doesn't exist is an error naming the part that failed; one that
        // names a property the mode can't surface as asked is too.
        void Unknown(AttributeData a, string message) => diagnostics.Add(Diagnostic.Create(MauiUnknownName, AttrLocation(a), message));
        string NotSurfaced(string kind, string name) => FindProperty(target, name) is null
            ? $"{kind}: '{targetName}' has no public property '{name}'"
            : $"{kind}: '{targetName}.{name}' isn't surfaced (declared at or above the InheritanceCutoff, excluded, or the record declares it)";
        foreach (var kv in controlled)
            if (!members.Any(m => m.Name == kv.Key && m.Kind == MauiKind.Controlled))
                Unknown(kv.Value.Attr, controlErrors.TryGetValue(kv.Key, out var why) ? $"[WrapControlled(\"{kv.Key}\")]: {why}" : NotSurfaced($"[WrapControlled(\"{kv.Key}\")]", kv.Key));
        foreach (var kv in collections)
            if (!members.Any(m => m.Name == kv.Key && m.Kind == MauiKind.Collection))
                Unknown(kv.Value, FindProperty(target, kv.Key) is { } found && members.All(m => m.Name != kv.Key) && Wanted(kv.Key)
                    ? $"[WrapCollection(\"{kv.Key}\")]: '{targetName}.{kv.Key}' isn't a readable collection (IList<T> of a class)"
                    : NotSurfaced($"[WrapCollection(\"{kv.Key}\")]", kv.Key));
        foreach (var kv in templates)
            if (!members.Any(m => m.Name == kv.Key && m.Kind == MauiKind.Template))
                Unknown(kv.Value, FindProperty(target, kv.Key) is not null && Wanted(kv.Key)
                    ? $"[WrapTemplate(\"{kv.Key}\")]: '{targetName}.{kv.Key}' isn't a settable DataTemplate"
                    : NotSurfaced($"[WrapTemplate(\"{kv.Key}\")]", kv.Key));
        foreach (var kv in initial)
            if (!members.Any(m => m.Name == kv.Key))
                Unknown(kv.Value, FindProperty(target, kv.Key) is { SetMethod: null } || FindProperty(target, kv.Key) is { SetMethod.DeclaredAccessibility: not Accessibility.Public }
                    ? $"[WrapInitial(\"{kv.Key}\")]: '{targetName}.{kv.Key}' has no public setter"
                    : NotSurfaced($"[WrapInitial(\"{kv.Key}\")]", kv.Key));
        // [WrapOneWay] naming no public settable property is REACTORGEN006's (WrapOneWayAnalyzer): one diagnostic per mistake.
        foreach (var kv in oneWay)
            if (!members.Any(m => m.Name == kv.Key) && FindProperty(target, kv.Key) is { SetMethod.DeclaredAccessibility: Accessibility.Public })
                Unknown(kv.Value, NotSurfaced($"[WrapOneWay(\"{kv.Key}\")]", kv.Key));

        // WG11 with WG10's check: a dependency must itself be deferred.
        foreach (var kv in afterParent)
        {
            var member = members.FirstOrDefault(m => m.Name == kv.Key && m.Kind is MauiKind.Value or MauiKind.Controlled or MauiKind.OneWay or MauiKind.Initial or MauiKind.Template);
            if (member is null)
            {
                Unknown(kv.Value.Attr, NotSurfaced($"[WrapAfterParent(\"{kv.Key}\")]", kv.Key));
                continue;
            }
            var after = kv.Value.After;
            if (after is not null && !members.Any(m => m.Name == after))
            {
                // Review L1: After names a member of the element, never an arbitrary string.
                Unknown(kv.Value.Attr, $"[WrapAfterParent(\"{kv.Key}\", After = \"{after}\")]: '{after}' isn't a surfaced member of '{targetName}'");
                after = null;
            }
            else if (after is not null && !afterParent.ContainsKey(after))
            {
                diagnostics.Add(Diagnostic.Create(MauiAfterParentDependency, AttrLocation(kv.Value.Attr), kv.Key, after));
                after = null;
            }
            member.AfterParent = true;
            member.After = after;
        }
        foreach (var m in members.Where(m => m.Kind == MauiKind.Collection && noMove.Contains(m.Name))) m.NoMove = true;

        // WG5/WG10: a two-way default without an annotation is reported, never inferred.
        foreach (var m in members.Where(m => m.Kind == MauiKind.Value && m.TwoWayDefault))
            diagnostics.Add(Diagnostic.Create(MauiTwoWayDefault, location, targetName, m.Name));

        var ns = element.ContainingNamespace.IsGlobalNamespace ? null : element.ContainingNamespace.ToDisplayString();
        var source = EmitMaui(ns, element.Name, target.Name, target.ToDisplayString(MauiFqn), visual, members, events);
        return WrapperModel.Ok($"{element.Name}.Maui.g.cs", source) with { PairingDiagnostics = diagnostics.ToImmutable() };
    }

    /// <summary>REACTORGEN034: the .NET MAUI mode's attributes and arguments on a WinUI target (review M2).</summary>
    private static ImmutableArray<Diagnostic> MauiOnlyAnnotations(INamedTypeSymbol element, AttributeData attr, INamedTypeSymbol control)
    {
        var found = ImmutableArray.CreateBuilder<Diagnostic>();
        var name = control.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        Location? At(AttributeData a) => a.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? element.Locations.FirstOrDefault();
        if (attr.NamedArguments.Any(na => na.Key == "InheritanceCutoff"))
            found.Add(Diagnostic.Create(MauiOnlyOnWinUI, At(attr), "InheritanceCutoff", name));
        foreach (var a in element.GetAttributes())
        {
            var fqn = a.AttributeClass?.ToDisplayString();
            switch (fqn)
            {
                case "Microsoft.UI.Reactor.Wrappers.WrapCollectionAttribute":
                case "Microsoft.UI.Reactor.Wrappers.WrapTemplateAttribute":
                case "Microsoft.UI.Reactor.Wrappers.WrapInitialAttribute":
                case "Microsoft.UI.Reactor.Wrappers.WrapAfterParentAttribute":
                    found.Add(Diagnostic.Create(MauiOnlyOnWinUI, At(a), $"[{a.AttributeClass!.Name.Replace("Attribute", "")}]", name));
                    break;
                case "Microsoft.UI.Reactor.Wrappers.WrapControlledAttribute" when a.NamedArguments.Any(na => na.Key == "Arg"):
                    found.Add(Diagnostic.Create(MauiOnlyOnWinUI, At(a), "[WrapControlled(Arg = …)]", name));
                    break;
            }
        }
        return found.ToImmutable();
    }

    private static string Literal(string value) => SymbolDisplay.FormatLiteral(value, quote: true);

    private static bool IsObsolete(ISymbol symbol) =>
        symbol.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.ObsoleteAttribute");

    private enum MauiKind { Value, Controlled, OneWay, Initial, ControlsSlot, ViewSlot, Collection, Template }

    private sealed class MauiMember
    {
        public string Name = "";
        public MauiKind Kind;
        public string TypeFqn = "";          // the control's property type
        public string ElementType = "";      // the element's property type
        public bool IsValueType;
        public bool IsNullableValue;
        public string? Bindable;             // the BindableProperty field, FQN-qualified
        public string? ItemFqn;              // a collection slot's item type
        public string? EventName;            // a controlled value's event
        public string? EventDelegateFqn;     // its delegate type
        public string? EventValue;           // the event args' property holding the new value
        public bool EventHasArgs;
        public bool TwoWayDefault;
        public bool AfterParent;
        public string? After;
        public bool NoMove;                  // a collection slot reordered by RemoveAt + Insert
    }

    private sealed class MauiEvent
    {
        public string Name = "";
        public string DelegateFqn = "";
        public string? ArgsFqn;              // null for a plain EventHandler
        public ImmutableArray<string> Projected = ImmutableArray<string>.Empty;
        public ImmutableArray<string> ProjectedTypes = ImmutableArray<string>.Empty;
    }

    private static MauiMember? ClassifyMauiMember(
        IPropertySymbol p,
        INamedTypeSymbol target,
        Compilation compilation,
        Dictionary<string, AttributeData> collections,
        Dictionary<string, AttributeData> templates,
        Dictionary<string, AttributeData> oneWay,
        Dictionary<string, AttributeData> initial,
        Dictionary<string, (string? Event, string? Value, AttributeData Attr)> controlled,
        Dictionary<string, string> controlErrors)
    {
        var type = p.Type;
        var typeFqn = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(MauiFqn);
        var settable = p.SetMethod is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false };
        var readable = p.GetMethod is { DeclaredAccessibility: Accessibility.Public };
        var member = new MauiMember { Name = p.Name, TypeFqn = typeFqn, IsValueType = type.IsValueType };

        // WG7c: an annotated collection of the control, never replaced.
        if (collections.ContainsKey(p.Name))
        {
            if (!readable || CollectionItem(type) is not { } item) return null;
            member.Kind = MauiKind.Collection;
            member.ItemFqn = item.ToDisplayString(MauiFqn);
            member.ElementType = "global::System.Collections.Generic.IReadOnlyList<global::Microsoft.UI.Reactor.Core.Element?>";
            return member;
        }

        var isTemplate = DerivesFromName(type, "Microsoft.Maui.Controls.DataTemplate");
        if (templates.ContainsKey(p.Name))
        {
            if (!settable || !isTemplate || NameOf(type) != "Microsoft.Maui.Controls.DataTemplate") return null;
            member.Kind = MauiKind.Template;
            member.ElementType = "global::System.Func<object?, global::Microsoft.UI.Reactor.Core.Element?>?";
            return member;
        }
        // WG7d: templates (and their selectors) only when annotated.
        if (isTemplate) return null;
        if (!settable) return null;

        var bindable = BindableField(target, p);
        // WG7a/WG7b: view slots, by declared type.
        if (DerivesFromName(type, MauiView))
        {
            member.Kind = MauiKind.ControlsSlot;
            member.ElementType = "global::Microsoft.UI.Reactor.Core.Element?";
            return member;
        }
        if (NameOf(type) == "Microsoft.Maui.IView")
        {
            member.Kind = MauiKind.ViewSlot;
            member.ElementType = "global::Microsoft.UI.Reactor.Core.Element?";
            return member;
        }

        member.IsNullableValue = type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        member.ElementType = type.IsValueType
            ? member.IsNullableValue ? typeFqn : typeFqn + "?"
            : typeFqn + "?";

        if (controlled.TryGetValue(p.Name, out var c))
        {
            if (!readable)
            {
                controlErrors[p.Name] = $"'{target.Name}.{p.Name}' has no public getter to read back";
                return null;
            }
            if (ResolveControlledEvent(target, p, c.Event, c.Value, compilation, member) is { } error)
            {
                controlErrors[p.Name] = error;
                return null;
            }
            member.Kind = MauiKind.Controlled;
            member.Bindable = bindable;
            return member;
        }
        // Review M1: an explicit one-way or mount-only annotation wins over the {P}Changed pairing.
        if (bindable is not null && initial.ContainsKey(p.Name)) { member.Kind = MauiKind.Initial; member.Bindable = bindable; return member; }
        if (bindable is not null && oneWay.ContainsKey(p.Name)) { member.Kind = MauiKind.Value; member.Bindable = bindable; return member; }
        if (bindable is not null)
        {
            // WinUI's {P}/{P}Changed pairing stays as a fallback (WG5): read back from the control.
            if (FindMauiEvent(target, p.Name + "Changed") is { } changed && readable && IsEventHandler(changed.Type, out _))
            {
                member.Kind = MauiKind.Controlled;
                member.Bindable = bindable;
                member.EventName = changed.Name;
                member.EventDelegateFqn = changed.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(MauiFqn);
                member.EventHasArgs = true;
                return member;
            }
            member.Kind = MauiKind.Value;
            member.Bindable = bindable;
            member.TwoWayDefault = IsTwoWayDefault(target, p.Name + "Property");
            return member;
        }
        // WG3: CLR-only members are surfaced only when annotated.
        if (oneWay.ContainsKey(p.Name)) { member.Kind = MauiKind.OneWay; return member; }
        if (initial.ContainsKey(p.Name)) { member.Kind = MauiKind.Initial; return member; }
        return null;
    }

    /// <summary>The <c>{P}Property</c> bindable field for <paramref name="p"/>, declared on its type or a base.</summary>
    private static string? BindableField(INamedTypeSymbol target, IPropertySymbol p)
    {
        for (var t = p.ContainingType; t is not null; t = t.BaseType)
            foreach (var f in t.GetMembers(p.Name + "Property").OfType<IFieldSymbol>())
                if (f.IsStatic && f.DeclaredAccessibility == Accessibility.Public && NameOf(f.Type) == "Microsoft.Maui.Controls.BindableProperty")
                    return $"{t.ToDisplayString(MauiFqn)}.{f.Name}";
        return null;
    }

    private static ITypeSymbol? CollectionItem(ITypeSymbol type)
    {
        var candidates = new List<INamedTypeSymbol>();
        if (type is INamedTypeSymbol named) candidates.Add(named);
        candidates.AddRange(type.AllInterfaces);
        foreach (var i in candidates)
            if (i.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.IList<T>" && i.TypeArguments[0].IsReferenceType)
                return i.TypeArguments[0];
        return null;
    }

    private static IEventSymbol? FindMauiEvent(INamedTypeSymbol target, string name)
    {
        for (ITypeSymbol? t = target; t is not null; t = t.BaseType)
            foreach (var e in t.GetMembers(name).OfType<IEventSymbol>())
                if (!e.IsStatic && e.DeclaredAccessibility == Accessibility.Public) return e;
        return null;
    }

    /// <summary>Whether <paramref name="delegateType"/> is <c>EventHandler</c> or <c>EventHandler&lt;T&gt;</c>; <paramref name="args"/> is T.</summary>
    private static bool IsEventHandler(ITypeSymbol delegateType, out ITypeSymbol? args)
    {
        args = null;
        if (delegateType is not INamedTypeSymbol d) return false;
        if (NameOf(d) == "System.EventHandler") return true;
        if (d.OriginalDefinition.ToDisplayString() == "System.EventHandler<TEventArgs>")
        {
            args = d.TypeArguments[0];
            return true;
        }
        return false;
    }

    /// <summary>Resolves a controlled value's event and argument; the error naming what failed, or <see langword="null"/>.</summary>
    private static string? ResolveControlledEvent(INamedTypeSymbol target, IPropertySymbol p, string? eventName, string? arg, Compilation compilation, MauiMember member)
    {
        var name = eventName ?? p.Name + "Changed";
        var ev = FindMauiEvent(target, name);
        if (ev is null) return $"'{target.Name}' has no public event '{name}'{(eventName is null ? " (name one with ChangedEvent)" : "")}";
        if (!IsEventHandler(ev.Type, out var args)) return $"'{target.Name}.{name}' isn't an EventHandler or EventHandler<T>";
        member.EventName = ev.Name;
        member.EventDelegateFqn = ev.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(MauiFqn);
        member.EventHasArgs = args is not null;
        if (arg is null) return null;
        if (args is null) return $"Arg = \"{arg}\": '{target.Name}.{name}' is a plain EventHandler, whose arguments carry no value";
        var argProperty = AllProperties(args).FirstOrDefault(a => a.Name == arg && a.GetMethod is { DeclaredAccessibility: Accessibility.Public });
        if (argProperty is null) return $"Arg = \"{arg}\": '{args.Name}' has no public property '{arg}'";
        if (!compilation.ClassifyConversion(argProperty.Type, p.Type).IsImplicit)
            return $"Arg = \"{arg}\": '{args.Name}.{arg}' ({argProperty.Type.ToDisplayString()}) doesn't convert to '{p.Name}' ({p.Type.ToDisplayString()})";
        member.EventValue = arg;
        return null;
    }

    /// <summary>A public instance property of <paramref name="type"/> or a base, by name.</summary>
    private static IPropertySymbol? FindProperty(INamedTypeSymbol type, string name)
    {
        for (var t = type; t is not null; t = t.BaseType)
            foreach (var p in t.GetMembers(name).OfType<IPropertySymbol>())
                if (!p.IsStatic && !p.IsIndexer && p.DeclaredAccessibility == Accessibility.Public) return p;
        return null;
    }

    private static IEnumerable<IPropertySymbol> AllProperties(ITypeSymbol type)
    {
        for (var t = type; t is not null; t = t.BaseType)
            foreach (var p in t.GetMembers().OfType<IPropertySymbol>())
                if (!p.IsStatic && p.DeclaredAccessibility == Accessibility.Public && !p.IsIndexer) yield return p;
    }

    private static MauiEvent? ClassifyMauiEvent(IEventSymbol e, Dictionary<string, string[]?> eventArgs, System.Action<AttributeData, string> ignored, INamedTypeSymbol element)
    {
        // WG8: EventHandler and EventHandler<T> only.
        if (!IsEventHandler(e.Type, out var args)) return null;
        var info = new MauiEvent { Name = e.Name, DelegateFqn = e.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(MauiFqn) };
        if (args is not null && !IsUninterestingMauiArgs(args)) info.ArgsFqn = args.ToDisplayString(NullableFqnFormat);
        if (eventArgs.TryGetValue(e.Name, out var projected) && projected is { Length: > 0 } && args is not null)
        {
            var names = ImmutableArray.CreateBuilder<string>();
            var types = ImmutableArray.CreateBuilder<string>();
            foreach (var name in projected)
            {
                var prop = AllProperties(args).FirstOrDefault(a => a.Name == name);
                if (prop is null) return info; // WrapEventAnalyzer reports the unknown argument
                names.Add(name);
                types.Add(prop.Type.ToDisplayString(NullableFqnFormat));
            }
            info.Projected = names.ToImmutable();
            info.ProjectedTypes = types.ToImmutable();
            info.ArgsFqn = args.ToDisplayString(NullableFqnFormat);
        }
        return info;
    }

    private static bool IsUninterestingMauiArgs(ITypeSymbol args) => NameOf(args) == "System.EventArgs";

    /// <summary>
    /// WG5's two-way default, readable only for a target compiled from source: <c>BindableProperty.Create</c> given
    /// <c>BindingMode.TwoWay</c>. A referenced assembly's field initializer isn't visible to a generator (spec 907 §5.5).
    /// </summary>
    private static bool IsTwoWayDefault(INamedTypeSymbol target, string field)
    {
        for (var t = target; t is not null; t = t.BaseType)
            foreach (var f in t.GetMembers(field).OfType<IFieldSymbol>())
                foreach (var reference in f.DeclaringSyntaxReferences)
                    if (reference.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: { } init }
                        && init.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Any(m => m.Name.Identifier.Text == "TwoWay"
                            && m.Expression.ToString().EndsWith("BindingMode", System.StringComparison.Ordinal)))
                        return true;
        return false;
    }

    private static string EmitMaui(string? ns, string elementName, string controlName, string controlFqn, bool visual,
        List<MauiMember> members, List<MauiEvent> events)
    {
        const string Element = "global::Microsoft.UI.Reactor.Core.Element";
        const string Action = "global::System.Action";
        const string Held = "global::Microsoft.UI.Reactor.Maui.Handlers.HeldHandlers.Hold";
        var baseRecord = visual ? "global::Microsoft.UI.Reactor.Maui.ViewElement" : "global::Microsoft.UI.Reactor.Maui.ObjectElement";
        var descType = visual
            ? $"global::Microsoft.UI.Reactor.Maui.Handlers.ControlDescriptor<{elementName}, {controlFqn}>"
            : $"global::Microsoft.UI.Reactor.Maui.Handlers.ObjectDescriptor<{elementName}, {controlFqn}>";
        var slotsType = $"global::Microsoft.UI.Reactor.Hosting.Slots<{elementName}, {controlFqn}>";

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("#nullable enable");
        sb.AppendLine();
        if (ns is not null) { sb.AppendLine($"namespace {ns};"); sb.AppendLine(); }
        sb.AppendLine(visual
            ? $"/// <summary>Generated Reactor .NET MAUI wrapper for <see cref=\"{controlFqn}\"/> (spec 907 §5).</summary>"
            : $"/// <summary>Generated Reactor .NET MAUI wrapper for the non-visual <see cref=\"{controlFqn}\"/> (spec 907 §5): a child of a collection slot.</summary>");
        sb.AppendLine($"partial record {elementName} : {baseRecord}");
        sb.AppendLine("{");

        // ── Members ───────────────────────────────────────────────────────────────
        foreach (var m in members)
        {
            switch (m.Kind)
            {
                case MauiKind.Controlled:
                    sb.AppendLine($"    /// <summary>Controlled <c>{controlName}.{m.Name}</c>: when set, the control shows it; <see langword=\"null\"/> leaves it to the control.</summary>");
                    sb.AppendLine($"    public {m.ElementType} {m.Name} {{ get; init; }}");
                    sb.AppendLine($"    /// <summary>Invoked when the user changes <c>{controlName}.{m.Name}</c>.</summary>");
                    sb.AppendLine($"    public {Action}<{m.TypeFqn}{(m.IsValueType ? "" : "?")}>? On{m.Name}Changed {{ get; init; }}");
                    break;
                case MauiKind.Collection:
                    sb.AppendLine($"    /// <summary>The items of <c>{controlName}.{m.Name}</c> (an existing collection, updated in place).</summary>");
                    sb.AppendLine($"    public {m.ElementType} {m.Name} {{ get; init; }} = global::System.Array.Empty<{Element}?>();");
                    break;
                case MauiKind.ControlsSlot:
                    sb.AppendLine($"    /// <summary>The view in <c>{controlName}.{m.Name}</c>, mounted as a Controls view.</summary>");
                    sb.AppendLine($"    public {m.ElementType} {m.Name} {{ get; init; }}");
                    break;
                case MauiKind.ViewSlot:
                    sb.AppendLine($"    /// <summary>The view in <c>{controlName}.{m.Name}</c>.</summary>");
                    sb.AppendLine($"    public {m.ElementType} {m.Name} {{ get; init; }}");
                    break;
                case MauiKind.Template:
                    sb.AppendLine($"    /// <summary>Renders each item of <c>{controlName}.{m.Name}</c>. Pass a cached (static) function: a new one replaces the template.</summary>");
                    sb.AppendLine($"    public {m.ElementType} {m.Name} {{ get; init; }}");
                    break;
                default:
                    sb.AppendLine(m.Kind == MauiKind.Initial
                        ? $"    /// <summary>Maps <c>{controlName}.{m.Name}</c>, written at mount only.</summary>"
                        : $"    /// <summary>Maps <c>{controlName}.{m.Name}</c>{(m.Bindable is null ? "" : "; <see langword=\"null\"/> leaves the control's default")}.</summary>");
                    sb.AppendLine($"    public {m.ElementType} {m.Name} {{ get; init; }}");
                    break;
            }
        }
        foreach (var e in events)
        {
            sb.AppendLine($"    /// <summary>Invoked on <c>{controlName}.{e.Name}</c>.</summary>");
            sb.AppendLine($"    public {Action}{CallbackTypeArgs(e)}? On{e.Name} {{ get; init; }}");
        }
        sb.AppendLine();

        // ── Descriptor ────────────────────────────────────────────────────────────
        sb.AppendLine("    /// <summary>The handler, registered process-wide by the static constructor (spec 907 WG4).</summary>");
        sb.AppendLine($"    public static readonly {descType} Descriptor = new {descType}(static _ => new {controlFqn}())");
        foreach (var m in members)
        {
            var get = $"static e => e.{m.Name}";
            switch (m.Kind)
            {
                case MauiKind.Value:
                    sb.AppendLine(m.Bindable is not null
                        ? $"        .Property({m.Bindable}, {get})"
                        : $"        .OneWay({get}, static (c, v) => {{ if (v is {{ }} x) c.{m.Name} = x; }})");
                    break;
                case MauiKind.OneWay:
                    sb.AppendLine($"        .OneWay({get}, static (c, v) => {{ if (v is {{ }} x) c.{m.Name} = x; }})");
                    break;
                case MauiKind.Initial:
                    sb.AppendLine($"        .Initial({get}, static (c, v) => {{ if (v is {{ }} x) c.{m.Name} = x; }})");
                    break;
                case MauiKind.Template:
                    sb.AppendLine($"        .Template({get}, static (c, v) => c.{m.Name} = v)");
                    break;
                case MauiKind.Controlled:
                {
                    var valueType = m.TypeFqn + (m.IsValueType ? "" : "?");
                    var declaredValue = m.IsValueType && !m.IsNullableValue ? $"e.{m.Name}.GetValueOrDefault()" : $"e.{m.Name}";
                    var report = m.EventValue is not null ? $"__a.{m.EventValue}" : $"__c.{m.Name}";
                    // WG8: held for the control's lifetime (a WeakEventManager event, the toolkit's, holds a handler weakly).
                    var subscribe = $"static (__c, __report) => __c.{m.EventName} += {Held}(__c, new {m.EventDelegateFqn}((_, {(m.EventValue is not null ? "__a" : "_")}) => __report({report})))";
                    sb.AppendLine($"        .ControlledArmed<{valueType}>(");
                    sb.AppendLine($"            static e => e.{m.Name} is not null,");
                    sb.AppendLine($"            static e => {declaredValue},");
                    sb.AppendLine($"            static (c, v) => c.{m.Name} = v{(m.IsValueType ? "" : "!")},");
                    sb.AppendLine($"            {subscribe},");
                    sb.AppendLine($"            static e => e.On{m.Name}Changed,");
                    sb.AppendLine($"            static c => c.{m.Name})");
                    break;
                }
                default:
                    continue; // slots: below
            }
            if (m.AfterParent)
                sb.AppendLine(m.After is null
                    ? $"        .AfterParent({Literal(m.Name)})"
                    : $"        .AfterParent({Literal(m.Name)}, after: {Literal(m.After)})");
        }
        foreach (var e in events)
        {
            string invoke;
            if (e.ArgsFqn is null) invoke = "";
            else if (e.Projected.IsDefaultOrEmpty) invoke = "__a";
            else invoke = string.Join(", ", e.Projected.Select(p => $"__a.{p}"));
            var argsName = e.ArgsFqn is null ? "_" : "__a";
            sb.AppendLine($"        .Event(static (context, c) => c.{e.Name} += {Held}(c, new {e.DelegateFqn}((_, {argsName}) =>");
            sb.AppendLine("        {");
            sb.AppendLine($"            if (context.Live?.On{e.Name} is null) return;");
            sb.AppendLine($"            context.Report(e => e.On{e.Name}?.Invoke({invoke}));");
            sb.AppendLine("        })))");
        }
        var slots = members.Where(m => m.Kind is MauiKind.ControlsSlot or MauiKind.ViewSlot or MauiKind.Collection).ToList();
        if (slots.Count > 0)
        {
            sb.AppendLine($"        .WithChildren(new {slotsType}()");
            foreach (var s in slots)
            {
                switch (s.Kind)
                {
                    case MauiKind.ControlsSlot:
                        var cast = s.TypeFqn == "global::Microsoft.Maui.Controls.View" ? "v!" : $"({s.TypeFqn})v!";
                        sb.AppendLine($"            .ControlsView(\"{s.Name}\", static e => e.{s.Name}, static (c, v) => c.{s.Name} = {cast})");
                        break;
                    case MauiKind.ViewSlot:
                        sb.AppendLine($"            .View(\"{s.Name}\", static e => e.{s.Name}, static (c, v) => c.{s.Name} = v!)");
                        break;
                    default:
                        sb.AppendLine($"            .Collection<{s.ItemFqn}>(\"{s.Name}\", static e => e.{s.Name}, static c => c.{s.Name}{(s.NoMove ? ", move: false" : "")})");
                        break;
                }
            }
            sb.AppendLine("        )");
        }
        sb.AppendLine("        ;");
        sb.AppendLine();

        // ── WG4: process-wide registration ────────────────────────────────────────
        sb.AppendLine($"    static {elementName}() => global::Microsoft.UI.Reactor.Hosting.ElementHandlerRegistry.RegisterShared(Descriptor);");
        sb.AppendLine();

        // ── The factory, named after the control ──────────────────────────────────
        var parameters = new List<string>();
        var assigns = new List<string>();
        foreach (var m in members.Where(m => m.Kind is not (MauiKind.Collection or MauiKind.ControlsSlot or MauiKind.ViewSlot)))
        {
            var arg = CamelEscaped(m.Name);
            parameters.Add($"{m.ElementType} {arg} = default");
            assigns.Add($"{m.Name} = {arg}");
            if (m.Kind == MauiKind.Controlled)
            {
                var cb = CamelEscaped("on" + m.Name + "Changed");
                parameters.Add($"{Action}<{m.TypeFqn}{(m.IsValueType ? "" : "?")}>? {cb} = null");
                assigns.Add($"On{m.Name}Changed = {cb}");
            }
        }
        foreach (var s in members.Where(m => m.Kind is MauiKind.ControlsSlot or MauiKind.ViewSlot))
        {
            var arg = CamelEscaped(s.Name);
            parameters.Add($"{Element}? {arg} = null");
            assigns.Add($"{s.Name} = {arg}");
        }
        foreach (var e in events)
        {
            var arg = CamelEscaped("on" + e.Name);
            parameters.Add($"{Action}{CallbackTypeArgs(e)}? {arg} = null");
            assigns.Add($"On{e.Name} = {arg}");
        }
        var collectionSlots = members.Where(m => m.Kind == MauiKind.Collection).ToList();
        for (var i = 0; i < collectionSlots.Count; i++)
        {
            var s = collectionSlots[i];
            var arg = CamelEscaped(s.Name);
            // The last collection is the params array, as a layout's children are.
            parameters.Add(i == collectionSlots.Count - 1 ? $"params {Element}?[] {arg}" : $"{Element}?[]? {arg} = null");
            assigns.Add(i == collectionSlots.Count - 1 ? $"{s.Name} = {arg}" : $"{s.Name} = {arg} ?? global::System.Array.Empty<{Element}?>()");
        }
        sb.AppendLine($"    /// <summary>Creates a <see cref=\"{elementName}\"/> for a <see cref=\"{controlFqn}\"/>.</summary>");
        if (parameters.Count == 0)
            sb.AppendLine($"    public static {elementName} {controlName}() => new();");
        else
        {
            sb.AppendLine($"    public static {elementName} {controlName}(");
            sb.AppendLine("        " + string.Join(",\n        ", parameters));
            sb.AppendLine($"    ) => new() {{ {string.Join(", ", assigns)} }};");
        }
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string CallbackTypeArgs(MauiEvent e) =>
        e.ArgsFqn is null ? ""
        : e.Projected.IsDefaultOrEmpty ? $"<{e.ArgsFqn}>"
        : $"<{string.Join(", ", e.ProjectedTypes)}>";
}
