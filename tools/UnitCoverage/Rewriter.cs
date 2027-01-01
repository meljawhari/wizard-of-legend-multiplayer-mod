using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace UnitCoverage
{
    internal enum SiteKind { Statement, Condition, Change }

    // One place in the source where something is measured or can be changed.
    internal sealed class Site
    {
        public SiteKind Kind;
        public int Number;       // counts per kind
        public string File = "";
        public int Line;
        public string Member = "", Text = "";
        public bool Off;         // the compiler does not take it here
    }

    // Puts the probe's calls into one source file.
    internal sealed class Rewriter : CSharpSyntaxRewriter
    {
        internal const string Mark = "site";
        private readonly Dictionary<string, Site> _sites;
        private readonly bool _changes;
        private readonly SyntaxTree _tree;
        private readonly string _file;

        internal Rewriter(SyntaxTree tree, Dictionary<string, Site> sites, bool changes)
        {
            _tree = tree;
            _file = Path.GetFileName(tree.FilePath);
            _sites = sites;
            _changes = changes;
        }

        // The same place gets the same site in every pass, so that one the compiler refused stays off.
        private Site At(SiteKind kind, SyntaxNode node, string text)
        {
            string key = $"{kind}|{_file}|{node.Span}|{text}";
            if (_sites.TryGetValue(key, out var site)) return site;
            return _sites[key] = new Site
            {
                Kind = kind, Number = _sites.Values.Count(s => s.Kind == kind), File = _file, Text = text,
                Line = _tree.GetLineSpan(node.Span).StartLinePosition.Line + 1, Member = MemberOf(node),
            };
        }

        private static string MemberOf(SyntaxNode node)
        {
            string type = node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? "";
            var member = node.AncestorsAndSelf().FirstOrDefault(n => n is MemberDeclarationSyntax && !(n is TypeDeclarationSyntax));
            string name = member switch
            {
                MethodDeclarationSyntax m => m.Identifier.Text,
                PropertyDeclarationSyntax p => p.Identifier.Text,
                ConstructorDeclarationSyntax _ => "constructor",
                IndexerDeclarationSyntax _ => "this[]",
                _ => "field",
            };
            return type + "." + name;
        }

        private static ExpressionSyntax Call(Site site, string method, params ExpressionSyntax[] more)
        {
            var args = new[] { Argument(LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(site.Number))) }
                .Concat(more.Select(Argument));
            return InvocationExpression(ParseExpression("global::WolMultiplayer.Tests.Probe." + method), ArgumentList(SeparatedList(args)))
                .WithAdditionalAnnotations(new SyntaxAnnotation(Mark, $"{site.Kind}|{site.Number}"));
        }

        // ---- statements ----

        private IEnumerable<StatementSyntax> Counted(IEnumerable<StatementSyntax> statements)
        {
            foreach (var statement in statements)
            {
                var visited = (StatementSyntax)Visit(statement)!;
                if (!_changes && !(statement is BlockSyntax || statement is LocalFunctionStatementSyntax || statement is EmptyStatementSyntax))
                {
                    var site = At(SiteKind.Statement, statement, "");
                    if (!site.Off) yield return ExpressionStatement(Call(site, "S"));
                }
                yield return visited;
            }
        }

        public override SyntaxNode? VisitBlock(BlockSyntax node) => node.WithStatements(List(Counted(node.Statements)));

        public override SyntaxNode? VisitSwitchSection(SwitchSectionSyntax node) =>
            node.WithLabels(List(node.Labels.Select(l => (SwitchLabelSyntax)Visit(l)!))).WithStatements(List(Counted(node.Statements)));

        // if (a) b;  has no block to count b in
        public override SyntaxNode? Visit(SyntaxNode? node)
        {
            if (node is StatementSyntax statement && !(node is BlockSyntax) && !(node is IfStatementSyntax && node.Parent is ElseClauseSyntax)
                && statement.Parent is IfStatementSyntax or ElseClauseSyntax or ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax
                && !_inside.Contains(statement))
            {
                _inside.Add(statement);
                return Block(Counted(new[] { statement }));
            }
            return base.Visit(node);
        }
        private readonly HashSet<SyntaxNode> _inside = new HashSet<SyntaxNode>();

        public override SyntaxNode? VisitMethodDeclaration(MethodDeclarationSyntax node)
        {
            var visited = (MethodDeclarationSyntax)base.VisitMethodDeclaration(node)!;
            if (node.ExpressionBody == null || _changes) return visited;
            var site = At(SiteKind.Statement, node.ExpressionBody, "");
            if (site.Off) return visited;
            var body = visited.ExpressionBody!.Expression;
            bool isVoid = node.ReturnType is PredefinedTypeSyntax p && p.Keyword.IsKind(SyntaxKind.VoidKeyword);
            return visited.WithExpressionBody(null).WithSemicolonToken(default)
                .WithBody(Block(ExpressionStatement(Call(site, "S")), isVoid ? ExpressionStatement(body) : Returning(body)));
        }

        public override SyntaxNode? VisitPropertyDeclaration(PropertyDeclarationSyntax node)
        {
            var visited = (PropertyDeclarationSyntax)base.VisitPropertyDeclaration(node)!;
            if (node.ExpressionBody == null || _changes) return visited;
            var site = At(SiteKind.Statement, node.ExpressionBody, "");
            if (site.Off) return visited;
            var getter = AccessorDeclaration(SyntaxKind.GetAccessorDeclaration,
                Block(ExpressionStatement(Call(site, "S")), Returning(visited.ExpressionBody!.Expression)));
            return visited.WithExpressionBody(null).WithSemicolonToken(default).WithAccessorList(AccessorList(SingletonList(getter)));
        }

        private static StatementSyntax Returning(ExpressionSyntax e) =>
            ReturnStatement(Token(SyntaxKind.ReturnKeyword).WithTrailingTrivia(Space), e, Token(SyntaxKind.SemicolonToken));

        // ---- conditions ----

        private ExpressionSyntax Condition(ExpressionSyntax original, ExpressionSyntax visited)
        {
            if (_changes || original.IsKind(SyntaxKind.TrueLiteralExpression)) return visited;
            var site = At(SiteKind.Condition, original, original.ToString());
            return site.Off ? visited : Call(site, "B", visited.WithoutTrivia());
        }

        public override SyntaxNode? VisitIfStatement(IfStatementSyntax node)
        {
            var v = (IfStatementSyntax)base.VisitIfStatement(node)!;
            return v.WithCondition(Condition(node.Condition, v.Condition));
        }

        public override SyntaxNode? VisitWhileStatement(WhileStatementSyntax node)
        {
            var v = (WhileStatementSyntax)base.VisitWhileStatement(node)!;
            return v.WithCondition(Condition(node.Condition, v.Condition));
        }

        public override SyntaxNode? VisitConditionalExpression(ConditionalExpressionSyntax node)
        {
            var v = (ConditionalExpressionSyntax)base.VisitConditionalExpression(node)!;
            return v.WithCondition(Condition(node.Condition, v.Condition));
        }

        // ---- changes ----

        private static readonly Dictionary<SyntaxKind, (SyntaxKind Kind, SyntaxKind Token)> Other =
            new Dictionary<SyntaxKind, (SyntaxKind, SyntaxKind)>
        {
            { SyntaxKind.LessThanExpression, (SyntaxKind.LessThanOrEqualExpression, SyntaxKind.LessThanEqualsToken) },
            { SyntaxKind.LessThanOrEqualExpression, (SyntaxKind.LessThanExpression, SyntaxKind.LessThanToken) },
            { SyntaxKind.GreaterThanExpression, (SyntaxKind.GreaterThanOrEqualExpression, SyntaxKind.GreaterThanEqualsToken) },
            { SyntaxKind.GreaterThanOrEqualExpression, (SyntaxKind.GreaterThanExpression, SyntaxKind.GreaterThanToken) },
            { SyntaxKind.EqualsExpression, (SyntaxKind.NotEqualsExpression, SyntaxKind.ExclamationEqualsToken) },
            { SyntaxKind.NotEqualsExpression, (SyntaxKind.EqualsExpression, SyntaxKind.EqualsEqualsToken) },
            { SyntaxKind.LogicalAndExpression, (SyntaxKind.LogicalOrExpression, SyntaxKind.BarBarToken) },
            { SyntaxKind.LogicalOrExpression, (SyntaxKind.LogicalAndExpression, SyntaxKind.AmpersandAmpersandToken) },
            { SyntaxKind.AddExpression, (SyntaxKind.SubtractExpression, SyntaxKind.MinusToken) },
            { SyntaxKind.SubtractExpression, (SyntaxKind.AddExpression, SyntaxKind.PlusToken) },
        };

        private ExpressionSyntax Change(ExpressionSyntax original, ExpressionSyntax visited, ExpressionSyntax changed, string text)
        {
            var site = At(SiteKind.Change, original, text);
            if (site.Off) return visited;
            return ParenthesizedExpression(ConditionalExpression(Call(site, "M"),
                    ParenthesizedExpression(changed.WithoutTrivia()), ParenthesizedExpression(visited.WithoutTrivia())))
                .WithAdditionalAnnotations(new SyntaxAnnotation(Mark, $"{site.Kind}|{site.Number}"));
        }

        public override SyntaxNode? VisitBinaryExpression(BinaryExpressionSyntax node)
        {
            var visited = (BinaryExpressionSyntax)base.VisitBinaryExpression(node)!;
            if (!_changes || !Other.TryGetValue(node.Kind(), out var other)) return visited;
            var token = Token(other.Token);
            return Change(node, visited, BinaryExpression(other.Kind, visited.Left, token, visited.Right),
                $"{node.OperatorToken.Text} to {token.Text} in: {OneLine(node)}");
        }

        public override SyntaxNode? VisitLiteralExpression(LiteralExpressionSyntax node)
        {
            if (!_changes || !node.IsKind(SyntaxKind.NumericLiteralExpression) || !(node.Token.Value is int value)) return node;
            var changed = LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(value + 1));
            return Change(node, node, changed, $"{value} to {value + 1} in: {OneLine(node.Parent!)}");
        }

        private static string OneLine(SyntaxNode node)
        {
            string text = string.Join(" ", node.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return text.Length > 100 ? text.Substring(0, 100) + "..." : text;
        }

        // A constant cannot ask the probe.
        public override SyntaxNode? VisitAttribute(AttributeSyntax node) => node;
        public override SyntaxNode? VisitEnumDeclaration(EnumDeclarationSyntax node) => node;
        public override SyntaxNode? VisitParameter(ParameterSyntax node) => node;
        public override SyntaxNode? VisitCaseSwitchLabel(CaseSwitchLabelSyntax node) => node;
        public override SyntaxNode? VisitConstantPattern(ConstantPatternSyntax node) => node;
        public override SyntaxNode? VisitRelationalPattern(RelationalPatternSyntax node) => node;

        public override SyntaxNode? VisitFieldDeclaration(FieldDeclarationSyntax node) =>
            node.Modifiers.Any(SyntaxKind.ConstKeyword) ? node : base.VisitFieldDeclaration(node);

        public override SyntaxNode? VisitLocalDeclarationStatement(LocalDeclarationStatementSyntax node) =>
            node.IsConst ? node : base.VisitLocalDeclarationStatement(node);
    }
}
