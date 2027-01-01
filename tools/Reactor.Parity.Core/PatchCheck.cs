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
public sealed record ManifestId(string Page, string Id, IdOrigin Origin, string ElementType, string File, ItemRule Rule = ItemRule.None, string? KeyPath = null);

/// <summary>An app's patch rules from <c>app.json</c> (spec 909 PI2, PI4): the id prefix and the allowlisted stable item keys.</summary>
public sealed record PatchRules(string Prefix, IReadOnlySet<string> ItemKeys);

public sealed record PatchFileResult(string File, IReadOnlyList<ManifestId> Ids, IReadOnlyList<string> Violations);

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

    [GeneratedRegex("""^\s*(?:AutomationId\s*=\s*"(?<v>[^"]*)"\s*,?|(?<var>[A-Za-z_][A-Za-z0-9_]*)\.AutomationId\s*=\s*"(?<v>[^"]*)"\s*;|(?<var>[A-Za-z_][A-Za-z0-9_]*)\.SetBinding\((?:[A-Za-z_][A-Za-z0-9_.]*\.)?AutomationIdProperty\s*,\s*new Binding\((?<v>[^;]*)\)\);)\s*$""")]
    private static partial Regex CsLineInsertion();

    /// <summary>The ids a file already declares (PI1's <c>existing</c>), by the same parsers.</summary>
    public static IReadOnlyList<ManifestId> Existing(string file, string text) =>
        file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) ? XamlIds(file, text, IdOrigin.Existing, null) : CsIds(file, text, IdOrigin.Existing);

    public static PatchFileResult Check(string file, string original, string patched, PatchRules rules)
    {
        var xaml = file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase);
        var violations = new List<string>();
        var inserted = new List<string>();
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
                ids.AddRange(after);
            }
            catch (Exception ex) when (ex is System.Xml.XmlException or InvalidOperationException)
            {
                violations.Add($"{file}: does not parse: {ex.Message}");
            }
        }
        return new(file, ids, violations);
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
        if (m.Rule == ItemRule.BoundKey)
        {
            if (m.KeyPath is null || !rules.ItemKeys.Contains(m.KeyPath)) yield return $"{m.File}: bound id on '{m.KeyPath}', which is not an allowlisted item key (PI4.1)";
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
