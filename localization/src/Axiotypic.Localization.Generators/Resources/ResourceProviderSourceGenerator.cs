// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Generators;
using Axiotypic.Localization.Generators.Resources.Parsing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Axiotypic.Localization.Generators.Resources;

/// <summary>
/// Completes each partial class marked with the resource provider attribute with typed accessors for the keys in its
/// resource type's <c>.restext</c> file.
/// </summary>
/// <remarks>
/// Providers use the types in <c>Axiotypic.Localization.Resources</c> and diagnostics start with <c>AXRG</c>.
/// <see cref="ResourceProviderOptions"/> lists the MSBuild properties that change those defaults.
/// </remarks>
[Generator]
public sealed class ResourceProviderSourceGenerator : IIncrementalGenerator
{
    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var options = context.AnalyzerConfigOptionsProvider.Select(
            static (provider, _) => ResourceProviderOptions.From(provider.GlobalOptions));

        // ForAttributeWithMetadataName needs the attribute's name before the options are read, so the syntax filter
        // keeps declarations that pass typeof to an attribute, the only way to write a Type argument. The configured
        // name then picks the providers among them.
        var provider = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => PassesTypeOfToAttribute(node),
                SyntaxProviderTransform)
            .Combine(options)
            .Select(static (pair, _) => SelectProviders(pair.Left, pair.Right))
            .Where(static models => models.Length != 0);

        var textsProvider = context.AdditionalTextsProvider.Where(x => x.Path.EndsWith(".restext", StringComparison.OrdinalIgnoreCase));

        var combined = provider.Collect()
            .Combine(textsProvider.Collect())
            .Combine(options);

        context.RegisterSourceOutput(combined, Execute);
    }

    private static bool PassesTypeOfToAttribute(SyntaxNode node)
    {
        if (node is not TypeDeclarationSyntax { AttributeLists.Count: > 0 } declaration)
        {
            return false;
        }

        foreach (var list in declaration.AttributeLists)
        {
            foreach (var attribute in list.Attributes)
            {
                if (attribute.ArgumentList is null)
                {
                    continue;
                }

                foreach (var argument in attribute.ArgumentList.Arguments)
                {
                    if (IsTypeOf(argument.Expression))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool IsTypeOf(ExpressionSyntax expression)
    {
        while (true)
        {
            switch (expression)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    expression = parenthesized.Expression;
                    break;
                case CheckedExpressionSyntax wrapper:
                    expression = wrapper.Expression;
                    break;
                case PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression):
                    expression = postfix.Operand;
                    break;
                default:
                    return expression is TypeOfExpressionSyntax;
            }
        }
    }

    private static EquatableArray<ResourceProviderInformation> SyntaxProviderTransform(
        GeneratorSyntaxContext context,
        CancellationToken cancellationToken)
    {
        var declaration = (TypeDeclarationSyntax)context.Node;

        if (context.SemanticModel.GetDeclaredSymbol(declaration, cancellationToken) is not INamedTypeSymbol provider)
        {
            return EquatableArray<ResourceProviderInformation>.Empty;
        }

        ImmutableArray<ResourceProviderInformation>.Builder? models = null;
        ResourceProviderInformation? shared = null;

        foreach (var attr in provider.GetAttributes())
        {
            cancellationToken.ThrowIfCancellationRequested();

            // A partial class has the attributes of every part. Each part reports only those applied to it.
            if (attr.ApplicationSyntaxReference is not { } reference
                || reference.SyntaxTree != declaration.SyntaxTree
                || !declaration.Span.Contains(reference.Span))
            {
                continue;
            }

            // An unrelated attribute may take a params array. Reading Value on an array throws.
            if (attr.AttributeClass is not { TypeKind: not TypeKind.Error } attributeClass
                || attr.ConstructorArguments.Length == 0
                || attr.ConstructorArguments[0].Kind != TypedConstantKind.Type
                || attr.ConstructorArguments[0].Value is not INamedTypeSymbol typeSymbol)
            {
                continue;
            }

            models ??= ImmutableArray.CreateBuilder<ResourceProviderInformation>();
            shared ??= DescribeProvider(provider, declaration);

            var stringsType = typeSymbol.OriginalDefinition;

            // Resource files must share the folder containing the strings type's source file.
            var path = stringsType.Locations
                .FirstOrDefault(static location => location.SourceTree is not null && !string.IsNullOrEmpty(location.SourceTree.FilePath))
                ?.SourceTree?.FilePath ?? string.Empty;

            models.Add(shared with
            {
                AttributeName = TypeFormat.GetMetadataName(attributeClass),
                ResourcesName = stringsType.Name,
                UnsupportedResource = stringsType.IsGenericType || IsFileLocal(stringsType)
                    ? Location.Create(reference.SyntaxTree.FilePath, reference.Span,
                        reference.SyntaxTree.GetLineSpan(reference.Span, cancellationToken).Span)
                    : null,
                ResourcesFullyQualifiedName = stringsType.ToDisplayString(DisplayFormats.FullyQualifiedNonGenericWithGlobalPrefix),
                ResourcesPath = path,
            });
        }

        return models is null
            ? EquatableArray<ResourceProviderInformation>.Empty
            : new EquatableArray<ResourceProviderInformation>(models.ToImmutable());
    }

    private static ResourceProviderInformation DescribeProvider(INamedTypeSymbol provider, TypeDeclarationSyntax declaration)
    {
        var accessibility = provider.DeclaredAccessibility switch
        {
            Accessibility.Public => "public",
            Accessibility.Internal => "internal",
            Accessibility.Private => "private",
            Accessibility.Protected => "protected",
            Accessibility.ProtectedAndInternal => "private protected",
            Accessibility.ProtectedOrInternal => "protected internal",
            Accessibility.NotApplicable => throw new InvalidOperationException("Invalid accessibility."),
            _ => throw new InvalidOperationException("Invalid accessibility.")
        };

        var containers = declaration.Ancestors().OfType<TypeDeclarationSyntax>().ToArray();
        Location? unsupported = null;
        if (declaration is not ClassDeclarationSyntax || !declaration.Modifiers.Any(SyntaxKind.PartialKeyword)
            || provider.Arity != 0 || provider.IsAbstract || provider.IsStatic || IsFileLocal(provider)
            || Identifiers.IsGeneratedMember(provider.Name)
            || containers.Any(static type => !type.Modifiers.Any(SyntaxKind.PartialKeyword)))
        {
            // Keep the position without retaining the syntax tree in the incremental model.
            var identifier = declaration.Identifier;
            unsupported = Location.Create(
                declaration.SyntaxTree.FilePath, identifier.Span, identifier.GetLocation().GetLineSpan().Span);
        }

        return new ResourceProviderInformation
        {
            ProviderName = provider.Name,
            ProviderNamespace = provider.ContainingNamespace.IsGlobalNamespace
                ? string.Empty
                : provider.ContainingNamespace.ToDisplayString(),
            ProviderMetadataName = TypeFormat.GetMetadataName(provider),
            UnsupportedDeclaration = unsupported,
            ContainingTypeDeclarations = new EquatableArray<string>([.. containers.Select(TypeFormat.GetPartialDeclaration).Reverse()]),
            ProviderAccessibility = accessibility,
            MemberNames = new EquatableArray<string>(
                provider.GetMembers()
                    .Select(static member => member.Name)
                    .Where(static name => name.StartsWith("__AxiotypicResource", StringComparison.Ordinal))
                    .ToImmutableArray()),
        };
    }

    // A separate generated file cannot name a file-local type or any type inside it.
    private static bool IsFileLocal(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.IsFileLocal)
            {
                return true;
            }
        }

        return false;
    }

    private static EquatableArray<ResourceProviderInformation> SelectProviders(
        EquatableArray<ResourceProviderInformation> candidates,
        ResourceProviderOptions options)
    {
        if (candidates.Length == 0)
        {
            return candidates;
        }

        var models = ImmutableArray.CreateBuilder<ResourceProviderInformation>(candidates.Length);

        foreach (var candidate in candidates)
        {
            if (string.Equals(candidate.AttributeName, options.Attribute, StringComparison.Ordinal))
            {
                models.Add(candidate with { BaseType = options.BaseType });
            }
        }

        return new EquatableArray<ResourceProviderInformation>(models.ToImmutable());
    }

    private static string SanitizeHintName(string name)
    {
        return name.Replace('<', '_').Replace('>', '_').Replace(',', '_').Replace(' ', '_');
    }

    private static void Execute(
        SourceProductionContext context,
        ((ImmutableArray<EquatableArray<ResourceProviderInformation>> Left,
            ImmutableArray<AdditionalText> Right) Left,
            ResourceProviderOptions Right) tuple)
    {
        var ((modelsList, additionalTexts), options) = tuple;
        var diagnostics = new Diagnostics(options.DiagnosticPrefix);

        if (options.RejectedDiagnosticPrefix is { } rejected)
        {
            context.ReportDiagnostic(diagnostics.InvalidDiagnosticPrefix(rejected));
        }

        if (options.InvalidBaseType)
        {
            context.ReportDiagnostic(diagnostics.InvalidBaseType());
            return;
        }

        var models = modelsList.SelectMany(static x => x);

        Execute(context, models, additionalTexts, diagnostics, context.CancellationToken);
    }

    private static void Execute(
        SourceProductionContext context,
        IEnumerable<ResourceProviderInformation> models,
        ImmutableArray<AdditionalText> additionalTexts,
        Diagnostics diagnostics,
        CancellationToken cancellationToken = default)
    {
        // C# distinguishes names by case. Roslyn requires unique filenames even on case-insensitive systems.
        var providers = new HashSet<string>(StringComparer.Ordinal);
        var hintNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = additionalTexts.ToLookup(FileStem, StringComparer.OrdinalIgnoreCase);

        foreach (var model in models)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!providers.Add(model.ProviderMetadataName))
            {
                continue;
            }

            if (model.UnsupportedDeclaration is { } location)
            {
                context.ReportDiagnostic(diagnostics.UnsupportedProvider(location, model.ProviderName));
                continue;
            }

            if (model.UnsupportedResource is { } resourceLocation)
            {
                context.ReportDiagnostic(diagnostics.UnsupportedResource(resourceLocation, model.ResourcesName));
                continue;
            }

            var stem = SanitizeHintName(model.ProviderMetadataName);
            var hintName = stem;
            for (var suffix = 2; !hintNames.Add(hintName); suffix++)
            {
                hintName = $"{stem}.{suffix}";
            }

            var resourceItems = GetResourceItems(model, files, diagnostics, context.ReportDiagnostic,
                cancellationToken);
            var source = ResourceProviderEmitter.Emit(model, resourceItems);
            context.AddSource($"{hintName}.g.cs", source);
        }
    }

    private static List<ResourceItem> GetResourceItems(
        ResourceProviderInformation model,
        ILookup<string, AdditionalText> files,
        Diagnostics diagnostics,
        Action<Diagnostic> reportDiagnostic,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(model.ResourcesPath))
        {
            reportDiagnostic(diagnostics.ResourceFileNotFound(model.ResourcesFullyQualifiedName));
            return [];
        }

        // On a case-sensitive file system a second marker can differ only in case.
        var stem = Path.Combine(Path.GetDirectoryName(model.ResourcesPath) ?? string.Empty, model.ResourcesName);
        var candidates = files[stem];
        var file = candidates.FirstOrDefault(text => string.Equals(FileStem(text), stem, StringComparison.Ordinal))
            ?? candidates.FirstOrDefault();
        if (file is null)
        {
            reportDiagnostic(diagnostics.ResourceFileNotFound(stem + ".restext"));
            return [];
        }

        var content = file.GetText(cancellationToken);

        if (content is null)
        {
            reportDiagnostic(diagnostics.FailedToReadFile(file.Path));
            return [];
        }

        List<ResourceItem> items = [];

        // The build ignores case and embeds only the first of two such keys.
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var methods = new HashSet<string>(StringComparer.Ordinal);

        foreach (var line in GetLines(content))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!ResourceValueParser.TryParseLine(
                line, file.Path, model.ProviderName, diagnostics, reportDiagnostic, out var resourceItem))
            {
                continue;
            }

            if (keys.Add(resourceItem!.Key) && methods.Add(resourceItem.MethodName))
            {
                items.Add(resourceItem);
            }
            else
            {
                reportDiagnostic(diagnostics.DuplicateKey(file.Path, line, resourceItem.Key));
            }
        }

        return items;
    }

    private static string FileStem(AdditionalText file)
    {
        return Path.Combine(Path.GetDirectoryName(file.Path) ?? string.Empty, Path.GetFileNameWithoutExtension(file.Path));
    }

    /// <summary>
    /// Splits the text where the build does. <see cref="SourceText.Lines"/> also ends a line at a lone CR, U+0085,
    /// U+2028 and U+2029, which the build reads as part of the value.
    /// </summary>
    private static IEnumerable<TextLine> GetLines(SourceText text)
    {
        var start = 0;

        foreach (var line in text.Lines)
        {
            var end = line.EndIncludingLineBreak;

            if (end == text.Length || text[end - 1] == '\n')
            {
                yield return TextLine.FromSpan(text, TextSpan.FromBounds(start, end));
                start = end;
            }
        }
    }
}
