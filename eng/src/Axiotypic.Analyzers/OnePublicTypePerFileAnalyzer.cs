// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Axiotypic.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OnePublicTypePerFileAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor s_rule = new(
        "AX0001", "Declare at most one public top-level type per file",
        "Move '{0}' to its own file. This file already declares a public top-level type.",
        "Axiotypic.Style", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [s_rule];

    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSemanticModelAction(AnalyzeFile);
    }

    private static void AnalyzeFile(SemanticModelAnalysisContext context)
    {
        var model = context.SemanticModel;
        var root = model.SyntaxTree.GetRoot(context.CancellationToken);
        var nodes = root.DescendantNodes(static parent => parent is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax);

        // A partial declaration can omit 'public'. Count the type once, even if two parts share a file.
        var types = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        foreach (var node in nodes)
        {
            var identifier = node switch
            {
                BaseTypeDeclarationSyntax type => type.Identifier,
                DelegateDeclarationSyntax declaration => declaration.Identifier,
                _ => default,
            };
            if (identifier == default || identifier.IsMissing)
            {
                continue;
            }

            var symbol = model.GetDeclaredSymbol(node, context.CancellationToken);
            if (symbol?.DeclaredAccessibility == Accessibility.Public && types.Add(symbol) && types.Count > 1)
            {
                context.ReportDiagnostic(Diagnostic.Create(s_rule, identifier.GetLocation(), symbol.Name));
            }
        }
    }
}
