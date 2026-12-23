// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Text;
using Axiotypic.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Axiotypic.Outcomes.Generators;

/// <summary>
/// Generates the common outcome view of each partial C# union that opts into the Outcome contract.
/// </summary>
/// <remarks>
/// The contract defaults to <c>Axiotypic.Outcomes.IOutcomeUnion</c>. <see cref="OutcomeUnionTargets"/> names the MSBuild
/// properties that retarget it.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class OutcomeUnionGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor s_partialRequired = new(
        "AXOG0001", "Outcome unions require partial declarations",
        "'{0}' must be partial and visible from another file to generate AsOutcome",
        "Axiotypic.Outcomes", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor s_invalidCase = new(
        "AXOG0002", "Invalid outcome union case",
        "Case '{0}' in '{1}' must be a concrete sealed record inheriting {2} or {3}",
        "Axiotypic.Outcomes", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly SymbolDisplayFormat s_outcomeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var targets = context.AnalyzerConfigOptionsProvider.Select(
            static (options, _) => OutcomeUnionTargets.From(options.GlobalOptions));

        // Only the part that lists the cases emits a property. The interface may be on a different part.
        // The transform keeps names and locations rather than the semantic model, so the cache holds no compilation.
        var unions = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is UnionDeclarationSyntax { ParameterList: not null },
                static (syntax, token) => Describe(syntax, token))
            .Where(static union => union is not null)
            .Combine(targets)
            .Select(static (union, _) => Inspect(union.Left!, union.Right));

        context.RegisterSourceOutput(unions.SelectMany(static (union, _) => union.Diagnostics),
            static (output, diagnostic) => output.ReportDiagnostic(diagnostic));

        var sources = unions.Where(static union => union.Source is not null)
            .Select(static (union, _) => (union.HintName, union.Source));
        context.RegisterSourceOutput(sources, static (output, union) =>
            output.AddSource(union.HintName!, SourceText.From(union.Source!, Encoding.UTF8)));
    }

    private static UnionFacts? Describe(GeneratorSyntaxContext context, CancellationToken token)
    {
        var declaration = (UnionDeclarationSyntax)context.Node;
        var model = context.SemanticModel;
        if (model.GetDeclaredSymbol(declaration, token) is not INamedTypeSymbol symbol)
        {
            return null;
        }

        // Most unions implement only the runtime's IUnion, so look for a contract before anything else. Skip a contract
        // that the union implements explicitly.
        var contracts = symbol.AllInterfaces
            .Select(static type => (Type: type, Property: FindOutcome(type)))
            .Where(contract => contract.Property is not null && !Implements(symbol, contract.Property))
            .Select(static contract => new KeyValuePair<string, string>(
                TypeFormat.GetMetadataName(contract.Type), GetOutcomeType(contract.Property!)))
            .ToImmutableArray();

        // A union that declares the property itself needs no other.
        if (contracts.IsEmpty || !symbol.GetMembers("AsOutcome").IsEmpty)
        {
            return null;
        }

        // While a union is being edited, more than one part may list cases. Let the compiler
        // diagnose that error without submitting the same hint name twice and losing all output.
        if (symbol.DeclaringSyntaxReferences.Length > 1)
        {
            foreach (var part in symbol.DeclaringSyntaxReferences)
            {
                if (part.SyntaxTree == declaration.SyntaxTree && part.Span == declaration.Span)
                {
                    break;
                }

                if (part.GetSyntax(token) is UnionDeclarationSyntax { ParameterList: not null })
                {
                    return null;
                }
            }
        }

        var scope = declaration.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Reverse().ToArray();
        Diagnostic? partialRequired = null;
        foreach (var type in scope)
        {
            if (!type.Modifiers.Any(SyntaxKind.PartialKeyword) || type.Modifiers.Any(SyntaxKind.FileKeyword))
            {
                partialRequired = Diagnostic.Create(s_partialRequired, type.Identifier.GetLocation(), type.Identifier.ValueText);
                break;
            }
        }

        var cases = ImmutableArray.CreateBuilder<CaseFacts>();
        foreach (var parameter in declaration.ParameterList!.Parameters)
        {
            if (parameter.Type is not { } syntax
                || model.GetTypeInfo(syntax, token).Type is not { TypeKind: not TypeKind.Error } member)
            {
                continue;
            }

            var bases = ImmutableArray.CreateBuilder<string>();
            if (member is INamedTypeSymbol { TypeKind: TypeKind.Class, IsRecord: true, IsSealed: true, IsAbstract: false } record)
            {
                for (var parent = record.BaseType; parent is not null; parent = parent.BaseType)
                {
                    bases.Add(TypeFormat.GetMetadataName(parent));
                }
            }

            cases.Add(new CaseFacts(syntax.GetLocation(), member.ToDisplayString(), bases.ToImmutable()));
        }

        var digest = HintDigest.Compute(DocumentationCommentId.CreateDeclarationId(symbol)!);
        var (opening, indent) = Open(symbol.ContainingNamespace, scope);
        return new UnionFacts(symbol.Name, $"OutcomeUnion.{digest}.g.cs", opening, indent, partialRequired, contracts,
            cases.ToImmutable());
    }

    private static (string? HintName, string? Source, ImmutableArray<Diagnostic> Diagnostics) Inspect(
        UnionFacts union, OutcomeUnionTargets targets)
    {
        string? outcome = union.Contracts
            .FirstOrDefault(contract => string.Equals(contract.Key, targets.Contract, StringComparison.Ordinal)).Value;
        if (outcome is null)
        {
            return (null, null, []);
        }

        if (union.PartialRequired is { } partialRequired)
        {
            return (null, null, [partialRequired]);
        }

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        foreach (var member in union.Cases)
        {
            if (!member.Bases.Contains(targets.SuccessBase) && !member.Bases.Contains(targets.FailureBase))
            {
                diagnostics.Add(Diagnostic.Create(s_invalidCase, member.Location, member.Display, union.Name,
                    SimpleName(targets.SuccessBase), SimpleName(targets.FailureBase)));
            }
        }

        return (union.HintName, Close(union.Opening, union.Indent, outcome), diagnostics.ToImmutable());
    }

    // The contract's AsOutcome property, which the contract may inherit from another interface.
    private static IPropertySymbol? FindOutcome(INamedTypeSymbol contract)
    {
        return contract.AllInterfaces.Insert(0, contract)
            .SelectMany(static type => type.GetMembers("AsOutcome").OfType<IPropertySymbol>())
            .FirstOrDefault();
    }

    // Whether the union has its own implementation, rather than none or the default one of an interface.
    private static bool Implements(INamedTypeSymbol union, IPropertySymbol property)
    {
        return SymbolEqualityComparer.Default.Equals(
            union.FindImplementationForInterfaceMember(property)?.ContainingType, union);
    }

    // The type arguments keep their nullability, or the generated property would not match the contract. The type itself
    // does not, because a type pattern cannot be nullable.
    private static string GetOutcomeType(IPropertySymbol property)
    {
        return property.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(s_outcomeFormat);
    }

    private static string SimpleName(string metadataName)
    {
        var name = metadataName.Substring(metadataName.LastIndexOfAny(['.', '+']) + 1);
        var arity = name.IndexOf('`');
        return arity < 0 ? name : name.Substring(0, arity);
    }

    private static (string Opening, int Indent) Open(INamespaceSymbol ns, TypeDeclarationSyntax[] scope)
    {
        var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n");
        if (!ns.IsGlobalNamespace)
        {
            _ = source.Append("namespace ").Append(ns.ToDisplayString()).Append(";\n").Append('\n');
        }

        var indent = 0;
        foreach (var type in scope)
        {
            _ = source.Append(' ', indent).Append(TypeFormat.GetPartialDeclaration(type)).Append('\n')
                .Append(' ', indent).Append("{\n");
            indent += 4;
        }

        return (source.ToString(), indent);
    }

    private static string Close(string opening, int indent, string outcome)
    {
        var source = new StringBuilder(opening);
        _ = source.Append(' ', indent).Append("/// <inheritdoc/>\n")
            .Append(' ', indent).Append("public ").Append(outcome).Append(" AsOutcome => this switch\n")
            .Append(' ', indent).Append("{\n")
            .Append(' ', indent + 4).Append(outcome).Append(" value => value,\n")
            .Append(' ', indent + 4).Append("null => throw new global::System.InvalidOperationException(\"Empty outcome union.\")\n")
            .Append(' ', indent).Append("};\n");
        while (indent > 0)
        {
            indent -= 4;
            _ = source.Append(' ', indent).Append("}\n");
        }
        return source.ToString();
    }

    // What the generator needs from a union declaration, whatever the targets.
    private sealed class UnionFacts(string name, string hintName, string opening, int indent, Diagnostic? partialRequired,
        ImmutableArray<KeyValuePair<string, string>> contracts, ImmutableArray<CaseFacts> cases)
    {
        public string Name { get; } = name;

        public string HintName { get; } = hintName;

        public string Opening { get; } = opening;

        public int Indent { get; } = indent;

        public Diagnostic? PartialRequired { get; } = partialRequired;

        // The metadata name of each interface whose AsOutcome property the union still needs, with the property's type.
        public ImmutableArray<KeyValuePair<string, string>> Contracts { get; } = contracts;

        public ImmutableArray<CaseFacts> Cases { get; } = cases;
    }

    // A declared case. Bases is empty unless the case is a concrete sealed record class.
    private sealed class CaseFacts(Location location, string display, ImmutableArray<string> bases)
    {
        public Location Location { get; } = location;

        public string Display { get; } = display;

        public ImmutableArray<string> Bases { get; } = bases;
    }
}
