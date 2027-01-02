using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>Where an id came from (spec 909 PI1) and, for a template item, its PI4 rule.</summary>
public enum IdOrigin { Existing, Added }

public enum ItemRule { None, BoundKey, ViewportSlot }

/// <summary>One manifest id: its page, origin, element type, file and, for template items, the PI4 rule (and key path).</summary>
public sealed record ManifestId(string Page, string Id, IdOrigin Origin, string ElementType, string File, ItemRule Rule = ItemRule.None, string? KeyPath = null)
{
    /// <summary>Rev 3.12 (PI4c): why a constructor id isn't where the rule allows it, when it isn't.</summary>
    public string? Problem { get; init; }

    /// <summary>Rev 3.12: a PI4c constructor id, whose key is <c>Type.Member</c> (either form may be allowlisted).</summary>
    public bool FromConstructor { get; init; }
}

/// <summary>Rev 3.12 (PA2b): a seed site — a file and the original's 1-based line of an argument-less <c>new Random()</c>.</summary>
public sealed record SeedSite(string File, int Line);

/// <summary>An app's patch rules from <c>app.json</c> (spec 909 PI2, PI4): the id prefix and the allowlisted stable item keys.</summary>
public sealed record PatchRules(string Prefix, IReadOnlySet<string> ItemKeys)
{
    /// <summary>Rev 3.12 (PA2b): <c>app.json</c>'s <c>seedSites</c>.</summary>
    public IReadOnlyList<SeedSite> SeedSites { get; init; } = [];
}

public sealed record PatchFileResult(string File, IReadOnlyList<ManifestId> Ids, IReadOnlyList<string> Violations)
{
    /// <summary>Rev 3.12 (PA2b): the seed sites this file's patch seeded (the original's line) and the literal.</summary>
    public IReadOnlyList<(int Line, int Seed)> Seeds { get; init; } = [];
}

/// <summary>`patch-check` (spec 909 PA2, PA3, PI1, PI2, PI4). A patched file must equal its original **line for line**
/// once the added AutomationIds are taken out: an attribute inserted into a XAML start tag, an initializer member, or a
/// <c>view.AutomationId = "…";</c> statement directly after the view's creation — each either inline (the rest of the
/// line unchanged, byte for byte) or on a line of its own. That textual check is at least as strict as PA3's tree
/// comparison with trivia (no whitespace change, reflow or reorder survives it); the XML and Roslyn parses then prove
/// each insertion sits where PA2 allows it, and the id rules are checked on the value.</summary>
public static partial class PatchCheck
{
    [GeneratedRegex("""^\{Binding\s+(?:Path=)?(?<path>[A-Za-z_][A-Za-z0-9_.]*)\s*,\s*StringFormat\s*=\s*'(?<fmt>[^'{}]*\{0\}[^'{}]*)'\s*\}$""")]
    private static partial Regex BoundKey();

    // An attribute inserted inline (with the space before it) or alone on its line.
    [GeneratedRegex("""\s+AutomationId\s*=\s*"(?<v>[^"]*)"|^\s*AutomationId\s*=\s*"(?<v>[^"]*)"\s*$""")]
    private static partial Regex XamlInsertion();

    // An initializer member inserted inline (", AutomationId = "x"" or "AutomationId = "x", "), alone on its line, or a
    // statement alone on its line.
    [GeneratedRegex("""(?:,\s*AutomationId\s*=\s*"(?<v>[a-z0-9_]*)")|(?:AutomationId\s*=\s*"(?<v>[a-z0-9_]*)"\s*,\s*)""")]
    private static partial Regex CsInlineInsertion();

    [GeneratedRegex("""^\s*(?:AutomationId\s*=\s*"(?<v>[^"]*)"\s*,?|(?<var>[A-Za-z_][A-Za-z0-9_]*)\.AutomationId\s*=\s*"(?<v>[^"]*)"\s*;|(?<var>[A-Za-z_][A-Za-z0-9_]*)\.SetBinding\((?:[A-Za-z_][A-Za-z0-9_.]*\.)?AutomationIdProperty\s*,\s*new Binding\((?<v>[^;]*)\)\);|(?:this\.)?(?:[A-Za-z_][A-Za-z0-9_]*\.)?AutomationId\s*=\s*string\.Format\(\s*"(?<v>[^"]*)"\s*,\s*(?:this\.)?[A-Za-z_][A-Za-z0-9_]*\s*\)\s*;)\s*$""")]
    private static partial Regex CsLineInsertion();

    // PA2b: an argument-less `new Random()` given one integer literal
    [GeneratedRegex("""new\s+(?:System\.)?Random\((?<seed>[0-9]+)\)""")]
    private static partial Regex SeededRandom();

    /// <summary>The ids a file already declares (PI1's <c>existing</c>), by the same parsers.</summary>
    public static IReadOnlyList<ManifestId> Existing(string file, string text) =>
        file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) ? XamlIds(file, text, IdOrigin.Existing, null) : CsIds(file, text, IdOrigin.Existing);

    public static PatchFileResult Check(string file, string original, string patched, PatchRules rules)
    {
        var xaml = file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase);
        var violations = new List<string>();
        var inserted = new List<string>();
        var seeds = new List<(int Line, int PatchedLine, int Seed)>();
        var a = SplitLines(original);
        var b = SplitLines(patched);
        int i = 0, j = 0;
        while (j < b.Length)
        {
            if (i < a.Length && a[i] == b[j]) { i++; j++; continue; }
            var whole = xaml ? XamlInsertion().Match(b[j]) : CsLineInsertion().Match(b[j]);
            if (whole.Success && whole.Index == 0 && whole.Length == b[j].Length)
            {
                inserted.Add(whole.Groups["v"].Value); j++; continue;
            }
            if (i < a.Length && TryInline(xaml, a[i], b[j], out var v)) { inserted.Add(v); i++; j++; continue; }
            // PA2b (rev 3.12): at a listed seed site, `new Random()` given one integer literal and nothing else
            if (!xaml && i < a.Length && rules.SeedSites.Contains(new SeedSite(file, i + 1)) && TrySeed(a[i], b[j], out var seed))
            {
                seeds.Add((i + 1, j + 1, seed)); i++; j++; continue;
            }
            violations.Add($"{file}:{j + 1}: line changed beyond an added AutomationId: \"{b[j].Trim()}\"");
            if (i < a.Length) i++;
            j++;
        }
        if (i < a.Length) violations.Add($"{file}:{i + 1}: original line removed: \"{a[i].Trim()}\"");

        var ids = new List<ManifestId>();
        if (violations.Count == 0)
        {
            try
            {
                var before = xaml ? XamlIds(file, original, IdOrigin.Existing, null) : CsIds(file, original, IdOrigin.Existing);
                var after = xaml ? XamlIds(file, patched, IdOrigin.Added, before) : CsIds(file, patched, IdOrigin.Added, before);
                var addedNow = after.Where(m => m.Origin == IdOrigin.Added).ToList();
                if (addedNow.Count != inserted.Count)
                    violations.Add($"{file}: {inserted.Count} insertion(s) in the text but {addedNow.Count} AutomationId(s) where PA2 allows one (an insertion outside a start tag, an initializer or a statement after a creation)");
                if (xaml && !XamlTreesEqualWithoutAdded(original, patched))
                    violations.Add($"{file}: the element trees differ beyond the added AutomationId attributes");
                foreach (var m in addedNow) violations.AddRange(IdRuleViolations(m, rules));
                if (!xaml) violations.AddRange(SeedViolations(file, original, patched, seeds));
                ids.AddRange(after);
            }
            catch (Exception ex) when (ex is System.Xml.XmlException or InvalidOperationException)
            {
                violations.Add($"{file}: does not parse: {ex.Message}");
            }
        }
        return new(file, ids, violations) { Seeds = seeds.Select(x => (x.Line, x.Seed)).ToList() };
    }

    /// <summary>PA2b's text: the patched line is the original with one <c>new Random()</c>'s empty argument list given an
    /// integer literal — nothing else on the line changed.</summary>
    static bool TrySeed(string original, string patched, out int seed)
    {
        seed = 0;
        foreach (Match m in SeededRandom().Matches(patched))
        {
            var g = m.Groups["seed"];
            if (patched.Remove(g.Index, g.Length) == original && int.TryParse(g.Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out seed))
                return true;
        }
        return false;
    }

    /// <summary>PA2b's tree: at each seeded line the original has a <c>Random</c> creation with an empty argument list and
    /// the patched one, at its line, the same creation with exactly one integer literal (a string or comment that merely
    /// reads <c>new Random()</c> is no site).</summary>
    static IEnumerable<string> SeedViolations(string file, string original, string patched, IReadOnlyList<(int Line, int PatchedLine, int Seed)> seeds)
    {
        static List<ObjectCreationExpressionSyntax> RandomsAt(string text, int line) =>
            CSharpSyntaxTree.ParseText(text).GetRoot().DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
                .Where(c => c.Type.ToString() is "Random" or "System.Random" && c.GetLocation().GetLineSpan().StartLinePosition.Line + 1 == line).ToList();
        foreach (var (line, patchedLine, _) in seeds)
        {
            if (!RandomsAt(original, line).Any(c => c.ArgumentList is { Arguments.Count: 0 }))
                yield return $"{file}:{line}: the seed site has no argument-less `new Random()` (PA2b)";
            if (!RandomsAt(patched, patchedLine).Any(c => c.ArgumentList is { Arguments: [{ Expression: LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NumericLiteralExpression } }] }))
                yield return $"{file}:{line}: the seeded `new Random(…)` doesn't take one integer literal (PA2b)";
        }
    }

    static string[] SplitLines(string s) => s.Replace("\r\n", "\n").Split('\n');

    static bool TryInline(bool xaml, string original, string patched, out string value)
    {
        value = "";
        var rx = xaml ? XamlInsertion() : CsInlineInsertion();
        foreach (Match m in rx.Matches(patched))
        {
            if (patched.Remove(m.Index, m.Length) == original) { value = m.Groups["v"].Value; return true; }
        }
        return false;
    }

    static IEnumerable<string> IdRuleViolations(ManifestId m, PatchRules rules)
    {
        if (m.Problem is not null) { yield return $"{m.File}: {m.Problem}"; yield break; }
        if (m.Rule == ItemRule.BoundKey)
        {
            // a constructor id's key is `Type.Member` (PI4c): either form may be allowlisted
            if (m.KeyPath is null || !(rules.ItemKeys.Contains(m.KeyPath) || m.FromConstructor && rules.ItemKeys.Contains(m.KeyPath.Split('.')[^1]))) yield return $"{m.File}: bound id on '{m.KeyPath}', which is not an allowlisted item key (PI4.1)";
            if (!m.Id.StartsWith(rules.Prefix + "_", StringComparison.Ordinal)) yield return $"{m.File}: bound id format '{m.Id}' lacks the prefix '{rules.Prefix}_' (PI4.1)";
            yield break;
        }
        if (!Ids.IsValidAddedId(m.Id) || !m.Id.StartsWith(rules.Prefix + "_", StringComparison.Ordinal))
            yield return $"{m.File}: added id '{m.Id}' is not a literal in the alphabet with the prefix '{rules.Prefix}_' (PA2, PI2)";
    }

    // ---- XAML ----

    static XDocument ParseXaml(string text) => XDocument.Parse(text, LoadOptions.PreserveWhitespace);

    static string PageOf(XDocument doc, string file) =>
        doc.Root?.Attributes().FirstOrDefault(x => x.Name.LocalName == "AutomationId")?.Value is { Length: > 0 } id && !id.StartsWith('{')
            ? id : Path.GetFileNameWithoutExtension(file);

    static IReadOnlyList<ManifestId> XamlIds(string file, string text, IdOrigin origin, IReadOnlyList<ManifestId>? before)
    {
        var doc = ParseXaml(text);
        var page = PageOf(doc, file);
        var existing = before?.Select(m => (m.Id, m.ElementType)).ToList() ?? [];
        var list = new List<ManifestId>();
        foreach (var e in doc.Descendants())
        {
            var attr = e.Attributes().FirstOrDefault(x => x.Name.LocalName == "AutomationId");
            if (attr is null) continue;
            var inTemplate = e.Ancestors().Any(x => x.Name.LocalName == "DataTemplate");
            var (rule, key, id) = (ItemRule.None, (string?)null, attr.Value);
            if (BoundKey().Match(attr.Value) is { Success: true } bm)
            {
                rule = ItemRule.BoundKey; key = bm.Groups["path"].Value; id = bm.Groups["fmt"].Value;
            }
            else if (inTemplate) rule = ItemRule.ViewportSlot;
            var o = origin;
            if (origin == IdOrigin.Added)
            {
                var k = existing.FindIndex(x => x.Id == id && x.ElementType == e.Name.LocalName);
                if (k >= 0) { o = IdOrigin.Existing; existing.RemoveAt(k); }
            }
            list.Add(new(page, id, o, e.Name.LocalName, file, rule, key));
        }
        return list;
    }

    static bool XamlTreesEqualWithoutAdded(string original, string patched)
    {
        var a = ParseXaml(original);
        var b = ParseXaml(patched);
        var ea = a.Descendants().ToList();
        var eb = b.Descendants().ToList();
        if (ea.Count != eb.Count) return false;
        for (int k = 0; k < ea.Count; k++)
        {
            if (ea[k].Name != eb[k].Name) return false;
            var hadId = ea[k].Attributes().Any(x => x.Name.LocalName == "AutomationId");
            foreach (var x in eb[k].Attributes().Where(x => x.Name.LocalName == "AutomationId" && !hadId).ToList()) x.Remove();
        }
        return XNode.DeepEquals(a, b);
    }

    // ---- C# ----

    static IReadOnlyList<ManifestId> CsIds(string file, string text, IdOrigin origin, IReadOnlyList<ManifestId>? before = null)
    {
        var root = CSharpSyntaxTree.ParseText(text).GetRoot();
        if (root.ContainsDiagnostics && root.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new InvalidOperationException("C# syntax errors");
        var filePage = Path.GetFileNameWithoutExtension(file);
        // A C# id belongs to the page created in the same method with a literal AutomationId (the page's own id), else to
        // the file's page.
        string PageFor(SyntaxNode node)
        {
            var method = node.Ancestors().FirstOrDefault(n => n is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax);
            if (method is null) return filePage;
            foreach (var c in method.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                var type = c is ObjectCreationExpressionSyntax o ? o.Type.ToString()
                    : (method as MethodDeclarationSyntax)?.ReturnType.ToString() ?? "";
                if (!type.EndsWith("Page", StringComparison.Ordinal)) continue;
                var id = c.Initializer?.Expressions.OfType<AssignmentExpressionSyntax>()
                    .FirstOrDefault(x => x.Left is IdentifierNameSyntax { Identifier.Text: "AutomationId" } && x.Right is LiteralExpressionSyntax)?.Right as LiteralExpressionSyntax;
                if (id is not null) return id.Token.ValueText;
            }
            return filePage;
        }
        var existing = before?.Select(m => (m.Id, m.ElementType)).ToList() ?? [];
        var list = new List<ManifestId>();
        void Add(SyntaxNode at, string id, string type)
        {
            var o = origin;
            if (origin == IdOrigin.Added)
            {
                var k = existing.FindIndex(x => x.Id == id && x.ElementType == type);
                if (k >= 0) { o = IdOrigin.Existing; existing.RemoveAt(k); }
            }
            // PI4.2: a literal id set inside a DataTemplate's factory is a template id, named per viewport slot.
            var inTemplate = at.Ancestors().OfType<ObjectCreationExpressionSyntax>().Any(c => c.Type.ToString() == "DataTemplate");
            list.Add(new(PageFor(at), id, o, type, file, inTemplate ? ItemRule.ViewportSlot : ItemRule.None));
        }
        // PI4.1's C# form: view.SetBinding(<…>.AutomationIdProperty, new Binding(<key>, stringFormat: "<prefix>_{0}")),
        // the key a string literal or nameof(…).
        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.Text: "SetBinding" } || call.ArgumentList.Arguments.Count != 2) continue;
            var property = call.ArgumentList.Arguments[0].Expression;
            if ((property as MemberAccessExpressionSyntax)?.Name.Identifier.Text != "AutomationIdProperty" && (property as IdentifierNameSyntax)?.Identifier.Text != "AutomationIdProperty") continue;
            string? key = null, format = null;
            if (call.ArgumentList.Arguments[1].Expression is ObjectCreationExpressionSyntax { Type: IdentifierNameSyntax { Identifier.Text: "Binding" }, ArgumentList: { } args })
                foreach (var arg in args.Arguments)
                {
                    var name = arg.NameColon?.Name.Identifier.Text;
                    if (name == "path" || (name is null && args.Arguments.IndexOf(arg) == 0))
                        key = arg.Expression switch
                        {
                            LiteralExpressionSyntax l when l.IsKind(SyntaxKind.StringLiteralExpression) => l.Token.ValueText,
                            InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "nameof" } } n => n.ArgumentList.Arguments[0].Expression.ToString().Split('.')[^1],
                            _ => "<computed>",
                        };
                    else if (name == "stringFormat" && arg.Expression is LiteralExpressionSyntax f && f.IsKind(SyntaxKind.StringLiteralExpression))
                        format = f.Token.ValueText;
                }
            var type = call.Parent is ExpressionStatementSyntax st && call.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax v }
                ? CreatedJustBefore(st, v.Identifier.Text) ?? "view" : "view";
            var id = format is not null && format.Split("{0}").Length == 2 ? format : "<computed>";
            var o = origin;
            if (origin == IdOrigin.Added)
            {
                var k = existing.FindIndex(x => x.Id == id && x.ElementType == type);
                if (k >= 0) { o = IdOrigin.Existing; existing.RemoveAt(k); }
            }
            list.Add(new(PageFor(call), id, o, type, file, ItemRule.BoundKey, key));
        }
        foreach (var asg in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            // PI4c (rev 3.12): `<target>.AutomationId = string.Format("<prefix>_…{0}…", <key>);` in a repeated view's constructor
            if (CtorId(asg) is { } ctorId)
            {
                var o = origin;
                if (origin == IdOrigin.Added)
                {
                    var k = existing.FindIndex(x => x.Id == ctorId.Id && x.ElementType == ctorId.ElementType);
                    if (k >= 0) { o = IdOrigin.Existing; existing.RemoveAt(k); }
                }
                list.Add(ctorId with { Origin = o, File = file, Page = PageFor(asg) });
                continue;
            }
            if (asg.Right is not LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } lit) continue;
            switch (asg.Left)
            {
                case IdentifierNameSyntax { Identifier.Text: "AutomationId" }
                    when asg.Parent is InitializerExpressionSyntax { Parent: BaseObjectCreationExpressionSyntax creation }:
                    Add(asg, lit.Token.ValueText, TypeName(creation));
                    break;
                case MemberAccessExpressionSyntax { Name.Identifier.Text: "AutomationId", Expression: IdentifierNameSyntax target }
                    when asg.Parent is ExpressionStatementSyntax statement && CreatedJustBefore(statement, target.Identifier.Text) is { } type:
                    Add(asg, lit.Token.ValueText, type);
                    break;
            }
        }
        return list;
    }

    /// <summary>PI4c (rev 3.12): an id assigned in a view type's constructor from an allowlisted stable key — the id of each
    /// instance the app creates in a loop. The statement is one of the constructor's own; its target is the view
    /// (<c>this</c> or a bare <c>AutomationId</c>) or a member the constructor creates (<c>x = new T(…)</c> before it);
    /// the format is a literal with one placeholder; the key is a member the constructor assigns from one of its
    /// parameters **before** the statement and that nothing in the type assigns again. Null for any other assignment;
    /// otherwise the id, with its <see cref="ManifestId.Problem"/> when a condition fails.</summary>
    static ManifestId? CtorId(AssignmentExpressionSyntax asg)
    {
        if (asg.Right is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: PredefinedTypeSyntax { Keyword.Text: "string" } or IdentifierNameSyntax { Identifier.Text: "String" }, Name.Identifier.Text: "Format" } } call)
            return null;
        string? target;
        switch (asg.Left)
        {
            case IdentifierNameSyntax { Identifier.Text: "AutomationId" }: target = null; break;
            case MemberAccessExpressionSyntax { Name.Identifier.Text: "AutomationId", Expression: ThisExpressionSyntax }: target = null; break;
            case MemberAccessExpressionSyntax { Name.Identifier.Text: "AutomationId", Expression: IdentifierNameSyntax t }: target = t.Identifier.Text; break;
            case MemberAccessExpressionSyntax { Name.Identifier.Text: "AutomationId", Expression: MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: var tn } }: target = tn.Identifier.Text; break;
            default: return null;
        }
        static string? Member(ExpressionSyntax e) => e switch
        {
            IdentifierNameSyntax i => i.Identifier.Text,
            MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: var n } => n.Identifier.Text,
            _ => null,
        };
        var args = call.ArgumentList.Arguments;
        var format = args.Count > 0 && args[0].Expression is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } f ? f.Token.ValueText : null;
        var key = args.Count == 2 ? Member(args[1].Expression) : null;
        var ctor = asg.Ancestors().OfType<ConstructorDeclarationSyntax>().FirstOrDefault();
        var type = asg.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        var id = format is not null && format.Split("{0}").Length == 2 && !format.Replace("{0}", "").Contains('{') ? format : "<computed>";
        var className = type?.Identifier.Text ?? "view";
        ManifestId Make(string elementType, string? problem) =>
            new("", id, IdOrigin.Added, elementType, "", ItemRule.BoundKey, key is null ? "<computed>" : $"{className}.{key}") { Problem = problem, FromConstructor = true };
        if (ctor?.Body is not { } body || asg.Parent is not ExpressionStatementSyntax statement || statement.Parent != body)
            return Make(className, "a string.Format id outside a constructor's own statements (PI4c)");
        if (key is null || format is null || args.Count != 2) return Make(className, "the id isn't string.Format(<literal>, <member>) (PI4c)");
        var at = body.Statements.IndexOf(statement);
        // the target: the view, or a member the constructor created before the statement
        var elementType = className;
        if (target is not null)
        {
            var created = body.Statements.Take(at).OfType<ExpressionStatementSyntax>().Select(s => s.Expression).OfType<AssignmentExpressionSyntax>()
                .FirstOrDefault(x => Member(x.Left) == target && x.Right is ObjectCreationExpressionSyntax);
            if (created is null) return Make(className, $"'{target}' isn't a member the constructor creates before the id (PI4c)");
            elementType = ((ObjectCreationExpressionSyntax)created.Right).Type.ToString();
        }
        // the key: assigned once in the type, in this constructor, from one of its parameters, before the statement
        var parameters = ctor.ParameterList.Parameters.Select(p => p.Identifier.Text).ToHashSet(StringComparer.Ordinal);
        var writes = type!.DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(x => Member(x.Left) == key).ToList();
        var bumps = type.DescendantNodes().Where(n => n is PrefixUnaryExpressionSyntax { Operand: var o1 } && Member(o1) == key
            || n is PostfixUnaryExpressionSyntax { Operand: var o2 } && Member(o2) == key).ToList();
        var assigned = body.Statements.Take(at).OfType<ExpressionStatementSyntax>().Select(s => s.Expression).OfType<AssignmentExpressionSyntax>()
            .FirstOrDefault(x => Member(x.Left) == key && x.Right is IdentifierNameSyntax p && parameters.Contains(p.Identifier.Text));
        if (assigned is null) return Make(elementType, $"the key '{key}' isn't assigned from a constructor parameter before the id (PI4c)");
        if (writes.Count != 1 || bumps.Count > 0) return Make(elementType, $"the key '{key}' is assigned again in '{className}' (PI4c: a stable key)");
        return Make(elementType, null);
    }

    static string TypeName(BaseObjectCreationExpressionSyntax c) => c switch
    {
        ObjectCreationExpressionSyntax o => o.Type.ToString(),
        ImplicitObjectCreationExpressionSyntax i when i.Parent?.Parent?.Parent is VariableDeclarationSyntax v => v.Type.ToString(),
        ImplicitObjectCreationExpressionSyntax i when i.Parent is ReturnStatementSyntax or ArrowExpressionClauseSyntax
            && i.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault() is { } m => m.ReturnType.ToString(),
        _ => "new()",
    };

    /// <summary>PA2's statement form: the previous statement (or a run of earlier added id statements) creates the variable.</summary>
    static string? CreatedJustBefore(ExpressionStatementSyntax statement, string variable)
    {
        if (statement.Parent is not BlockSyntax block) return null;
        var k = block.Statements.IndexOf(statement) - 1;
        while (k >= 0 && block.Statements[k] is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax { Name.Identifier.Text: "AutomationId" } } }) k--;
        if (k < 0) return null;
        return block.Statements[k] switch
        {
            LocalDeclarationStatementSyntax d when d.Declaration.Variables.FirstOrDefault(v => v.Identifier.Text == variable)?.Initializer?.Value is BaseObjectCreationExpressionSyntax c
                => c is ObjectCreationExpressionSyntax o ? o.Type.ToString() : d.Declaration.Type.ToString(),
            ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { Left: IdentifierNameSyntax n, Right: ObjectCreationExpressionSyntax o } } when n.Identifier.Text == variable
                => o.Type.ToString(),
            _ => null,
        };
    }
}
