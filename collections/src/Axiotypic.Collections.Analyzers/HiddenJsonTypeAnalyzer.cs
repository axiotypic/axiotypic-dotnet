// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Axiotypic.Collections.Analyzers;

/// <summary>
/// Warns when a JSON context includes a value collection but not the types that it holds.
/// </summary>
/// <remarks>
/// The collection's converter hides those types from the JSON source generator, so the context throws at run time.
/// The generator writes a <c>JsonTypeInfo&lt;T&gt;</c> property for each type that it finds. This analyzer runs after it
/// and reads those properties, so it does not repeat the generator's rules for finding types.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HiddenJsonTypeAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor s_rule = new(
        "AXCA0001", "List the types that a value collection holds in the JSON context",
        "'{0}' includes '{1}' but not '{2}', which the collection's converter hides from the JSON source generator. Add [JsonSerializable(typeof({2}))].",
        "Axiotypic.Collections", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [s_rule];

    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            if (JsonTypes.From(start.Compilation) is { } types)
            {
                start.RegisterSymbolAction(symbol => AnalyzeType(symbol, types), SymbolKind.NamedType);
            }
        });
    }

    private static void AnalyzeType(SymbolAnalysisContext context, JsonTypes types)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        var entry = type.GetAttributes().FirstOrDefault(types.IsEntry);
        if (entry?.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken)
            .FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } declaration)
        {
            return;
        }

        // A type in this set needs no entry, is in the context, or already has a warning.
        var known = new HashSet<ITypeSymbol>(types.Described, SymbolEqualityComparer.Default);
        var included = types.GetIncluded(type).ToArray();
        known.UnionWith(included);

        var pending = new Queue<ITypeSymbol>(included.OrderBy(static t => t.ToDisplayString(), StringComparer.Ordinal));
        while (pending.Count > 0)
        {
            var collection = pending.Dequeue();
            foreach (var held in types.GetHeld(collection))
            {
                if (!known.Contains(held) && !known.Any(t => IsSameAtRunTime(context.Compilation, t, held)))
                {
                    context.ReportDiagnostic(Diagnostic.Create(s_rule, declaration.Identifier.GetLocation(),
                        type.Name, Display(collection), Display(held)));

                    // The type can be another value collection, which hides its own types.
                    _ = known.Add(held);
                    pending.Enqueue(held);
                }
            }
        }
    }

    // A converter in an attribute can name (int Start, int End) or dynamic. The generator writes (int, int) and object.
    private static bool IsSameAtRunTime(Compilation compilation, ITypeSymbol left, ITypeSymbol right)
    {
        return compilation.ClassifyCommonConversion(left, right).IsIdentity;
    }

    private static string Display(ITypeSymbol type)
    {
        // C# does not allow typeof(Line?) for a class. The nullable form of a struct is a type of its own and stays.
        return type.WithNullableAnnotation(NullableAnnotation.None)
            .ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
    }
}
