// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Generators.Model;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Axiotypic.Values.Generators;

/// <summary>
/// Generates an EF Core <c>ValueConverter&lt;TValue, TStore&gt;</c> for each partial class marked with
/// <c>[EfCoreValueConverter&lt;TValue, TStore&gt;]</c>.
/// </summary>
[Generator]
public sealed class EfCoreValueConverterGenerator : IIncrementalGenerator
{
    private const string Invariant = $"{GlobalTypes.CultureInfoInvariantCulture}";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var specs = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                TypeNames.EfCoreValueConverterAttributeMetadataName,
                predicate: static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax,
                transform: static (ctx, ct) => GetSpec(ctx, ct))
            .Where(static spec => spec is not null);

        context.RegisterSourceOutput(
            specs.Where(static spec => spec!.Diagnostic is null),
            static (spc, spec) => spc.AddSource(spec!.SourceHintName, Emit(spec)));

        context.RegisterSourceOutput(
            specs.Where(static spec => spec!.Diagnostic is not null).Combine(context.CompilationProvider),
            static (spc, pair) => spc.ReportDiagnostic(pair.Left!.Diagnostic!.Value.ToDiagnostic(pair.Right)));
    }

    private static EfCoreValueConverterSpec? GetSpec(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (context.TargetNode is not TypeDeclarationSyntax syntax
            || context.TargetSymbol is not INamedTypeSymbol converter
            || context.Attributes.IsDefaultOrEmpty
            || context.Attributes[0].AttributeClass is not { TypeArguments.Length: 2 } attributeClass)
        {
            return null;
        }

        var valueType = attributeClass.TypeArguments[0];
        var storeType = attributeClass.TypeArguments[1];
        var compilation = (CSharpCompilation)context.SemanticModel.Compilation;

        var spec = new EfCoreValueConverterSpec
        {
            ClassName = syntax.Identifier.Text,
            SourceHintName = ValueTypesGenerator.GetSourceHintName(converter),
            Namespace = ValueTypesGenerator.GetNamespace(syntax),
            ParentClass = ValueTypesGenerator.GetParentClasses(syntax),
            ValueTypeName = valueType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            StoreTypeName = storeType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
        };

        var valueConverterType = compilation.GetTypeByMetadataName(TypeNames.EfCoreValueConverterMetadataName);
        var valueInterface = valueType.AllInterfaces.FirstOrDefault(i =>
            i is { Name: "IValue", TypeArguments.Length: 2 }
            && i.ContainingNamespace.ToDisplayString() == TypeNames.ValueTypesNamespace
            && SymbolEqualityComparer.Default.Equals(i.TypeArguments[0], valueType));

        string? problem = null;

        if (syntax is not ClassDeclarationSyntax)
        {
            // A record can derive only from another record, never from ValueConverter.
            problem = "the converter must be a class, not a record";
        }
        else if (!syntax.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            problem = "the class must be partial";
        }
        else if (GetNonPartialContainingType(syntax) is { } container)
        {
            problem = $"its containing type '{container.Identifier.Text}' must be partial";
        }
        else if (converter.IsStatic || converter.IsAbstract || converter.IsGenericType)
        {
            problem = "the class must not be static, abstract or generic";
        }
        else if (valueConverterType is null)
        {
            problem = "the project does not reference EF Core";
        }
        else if (converter.BaseType is { SpecialType: not SpecialType.System_Object } baseType
            && !SymbolEqualityComparer.Default.Equals(baseType, valueConverterType.Construct(valueType, storeType)))
        {
            problem = $"the class derives from '{baseType.ToDisplayString()}'";
        }
        else if (valueInterface is null)
        {
            problem = $"'{valueType.ToDisplayString()}' does not implement IValue<TSelf, T>";
        }
        else
        {
            var underlying = valueInterface.TypeArguments[1];
            spec.UnderlyingTypeName = underlying.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            spec.Unchecked = AreIntegersOfSameSize(underlying, storeType);

            if (SymbolEqualityComparer.Default.Equals(storeType, underlying))
            {
                spec.Mapping = StoreMapping.Underlying;
            }
            else if (storeType.SpecialType == SpecialType.System_String)
            {
                spec.Mapping = StoreMapping.String;
            }
            else if (compilation.ClassifyConversion(valueType, storeType).Exists
                && compilation.ClassifyConversion(storeType, valueType).Exists)
            {
                spec.Mapping = StoreMapping.Direct;
            }
            else if (compilation.ClassifyConversion(underlying, storeType).Exists
                && compilation.ClassifyConversion(storeType, underlying).Exists)
            {
                spec.Mapping = StoreMapping.ViaUnderlying;
            }
            else
            {
                problem = $"no conversions exist between '{storeType.ToDisplayString()}' and '{valueType.ToDisplayString()}' or its underlying type '{underlying.ToDisplayString()}'";
            }
        }

        if (problem is not null)
        {
            spec.Diagnostic = EquatableDiagnostic.Create(
                Diagnostics.UnsupportedEfCoreValueConverter, syntax.Identifier.GetLocation(), converter.Name, problem);
        }

        return spec;
    }

    // The generated source repeats each containing type as a partial declaration.
    private static TypeDeclarationSyntax? GetNonPartialContainingType(SyntaxNode syntax)
    {
        for (var parent = syntax.Parent as TypeDeclarationSyntax; parent is not null; parent = parent.Parent as TypeDeclarationSyntax)
        {
            if (!parent.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                return parent;
            }
        }

        return null;
    }

    private static bool AreIntegersOfSameSize(ITypeSymbol left, ITypeSymbol right)
    {
        var size = GetIntegerSize(left.SpecialType);
        return size > 0 && size == GetIntegerSize(right.SpecialType);
    }

    private static int GetIntegerSize(SpecialType specialType)
    {
        return specialType switch
        {
            SpecialType.System_SByte or SpecialType.System_Byte => 1,
            SpecialType.System_Int16 or SpecialType.System_UInt16 => 2,
            SpecialType.System_Int32 or SpecialType.System_UInt32 => 4,
            SpecialType.System_Int64 or SpecialType.System_UInt64 => 8,
            _ => 0,
        };
    }

    private static SourceText Emit(EfCoreValueConverterSpec spec)
    {
        var writer = new SourceWriter();

        writer.WriteBlock("""
                          // <auto-generated/>

                          #nullable enable annotations
                          #nullable disable warnings

                          """);

        if (!string.IsNullOrEmpty(spec.Namespace))
        {
            writer.WriteBlock($"namespace {spec.Namespace};");
        }

        var parentsCount = 0;
        for (var parent = spec.ParentClass; parent is not null; parent = parent.Child)
        {
            writer.WriteLine($"partial {parent.Keyword} {parent.Name}");
            writer.WriteLine("{");
            writer.Indentation++;
            parentsCount++;
        }

        var check = spec.Unchecked ? "unchecked" : "checked";
        var (toStore, fromStore) = spec.Mapping switch
        {
            StoreMapping.Underlying => ($"({spec.StoreTypeName})value", $"({spec.ValueTypeName})value"),
            StoreMapping.String => ("FormatInvariant(value)", $"ParseInvariant<{spec.ValueTypeName}>(value)"),
            StoreMapping.Direct => ($"{check}(({spec.StoreTypeName})value)", $"{check}(({spec.ValueTypeName})value)"),
            _ => ($"{check}(({spec.StoreTypeName})({spec.UnderlyingTypeName})value)",
                $"{check}(({spec.ValueTypeName})({spec.UnderlyingTypeName})value)"),
        };

        writer.WriteLine($"partial class {spec.ClassName} : {TypeNames.EfCoreValueConverter}<{spec.ValueTypeName}, {spec.StoreTypeName}>");
        writer.WriteLine("{");
        writer.Indentation++;

        writer.WriteBlock($$"""
                            /// <summary>
                            /// A shared instance of <see cref="{{spec.ClassName}}"/>.
                            /// </summary>
                            public static readonly {{spec.ClassName}} Default = new();

                            /// <summary>
                            /// Initializes a new instance of <see cref="{{spec.ClassName}}"/>.
                            /// </summary>
                            public {{spec.ClassName}}()
                                : base(value => ToStore(value), value => FromStore(value))
                            {
                            }

                            /// <summary>
                            /// Converts a <see cref="{{spec.ValueTypeName}}"/> to its store form.
                            /// </summary>
                            /// <param name="value">The value to convert.</param>
                            /// <returns>The store form of <paramref name="value"/>.</returns>
                            public static {{spec.StoreTypeName}} ToStore({{spec.ValueTypeName}} value)
                            {
                                return {{toStore}};
                            }

                            /// <summary>
                            /// Converts a store value back to a <see cref="{{spec.ValueTypeName}}"/>.
                            /// </summary>
                            /// <param name="value">The stored value.</param>
                            /// <returns>The value that <paramref name="value"/> stores.</returns>
                            public static {{spec.ValueTypeName}} FromStore({{spec.StoreTypeName}} value)
                            {
                                return {{fromStore}};
                            }
                            """);

        if (spec.Mapping == StoreMapping.String)
        {
            // Constrained calls reach members that a value type implements explicitly, without boxing.
            writer.WriteBlock($$"""
                                private static string FormatInvariant<TFormattable>(TFormattable value)
                                    where TFormattable : {{GlobalTypes.IFormattable}}
                                {
                                    return value.ToString(null, {{Invariant}});
                                }

                                private static TParsable ParseInvariant<TParsable>(string value)
                                    where TParsable : {{GlobalTypes.IParsable}}<TParsable>
                                {
                                    return TParsable.Parse(value, {{Invariant}});
                                }
                                """);
        }

        writer.Indentation--;
        writer.WriteBlock("}");

        for (var i = 0; i < parentsCount; i++)
        {
            writer.Indentation--;
            writer.WriteBlock("}");
        }

        return writer.ToSourceText();
    }
}
