// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Generators.Extensions;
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

        // While code is being edited, more than one part may have the attribute. Only the first part acts, and the compiler
        // reports the others. Two files of one name would make the generator fail and lose every converter.
        var marker = context.Attributes[0].ApplicationSyntaxReference;
        var first = converter.GetAttributes()
            .First(attribute => SymbolEqualityComparer.Default.Equals(
                attribute.AttributeClass?.OriginalDefinition, attributeClass.OriginalDefinition))
            .ApplicationSyntaxReference;
        if (first?.SyntaxTree != marker?.SyntaxTree || first?.Span != marker?.Span)
        {
            return null;
        }

        var valueType = attributeClass.TypeArguments[0];
        var storeType = attributeClass.TypeArguments[1];
        var compilation = (CSharpCompilation)context.SemanticModel.Compilation;
        var parent = ValueTypesGenerator.GetParentClasses(syntax);

        var spec = new EfCoreValueConverterSpec
        {
            ClassName = syntax.Identifier.Text,
            SourceHintName = ValueTypesGenerator.GetSourceHintName(converter, parent),
            Namespace = ValueTypesGenerator.GetNamespace(converter),
            ParentClass = parent,
            ValueTypeName = valueType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            ValueTypeShortName = valueType.Name,
            StoreTypeName = storeType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
        };

        var valueConverterType = compilation.GetTypeByMetadataName(TypeNames.EfCoreValueConverterMetadataName);
        var valueInterface = ValueTypesGenerator.FindSelfInterface(
            valueType, compilation.GetTypeByMetadataName("Axiotypic.Values.IValue`2"));

        string? problem = null;

        if (syntax is not ClassDeclarationSyntax)
        {
            // A record can derive only from another record, never from ValueConverter.
            problem = "the converter must be a class, not a record";
        }
        else if (ValueTypesGenerator.GetPartialDeclarationProblem(syntax) is { } partialProblem)
        {
            problem = partialProblem;
        }
        else if (converter.IsStatic || converter.IsAbstract || converter.IsGenericType)
        {
            problem = "the class must not be static, abstract or generic";
        }
        else if (converter.InstanceConstructors.Any(constructor => !constructor.IsImplicitlyDeclared
            && (constructor.Parameters.IsEmpty || constructor.DeclaringSyntaxReferences.Any(
                reference => reference.GetSyntax(ct) is ClassDeclarationSyntax))))
        {
            // A primary constructor on any part would require this(...) instead of the generated base(...) call.
            problem = "the generator supplies the constructor. Remove the primary or parameterless constructor";
        }
        else if (ValueTypesGenerator.FindFileLocalType(converter) is { } fileLocal)
        {
            problem = $"'{fileLocal.Name}' must not be file-local";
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

        if (problem is null && IsGeneratedMember(converter.Name, spec.Mapping))
        {
            problem = "the class name matches a generated member. Rename the converter";
        }

        if (problem is not null)
        {
            spec.Diagnostic = EquatableDiagnostic.Create(
                Diagnostics.UnsupportedEfCoreValueConverter, syntax.Identifier.GetLocation(), compilation, converter.Name, problem);
        }

        return spec;
    }

    private static bool IsGeneratedMember(string name, StoreMapping mapping) => name switch
    {
        "Default" or "ToStore" or "FromStore" or "EnsureReadable" => true,
        "GetUnderlying" or "FromUnderlying" => mapping is StoreMapping.Underlying or StoreMapping.ViaUnderlying,
        "FormatInvariant" or "ParseInvariant" => mapping == StoreMapping.String,
        _ => false,
    };

    private static bool AreIntegersOfSameSize(ITypeSymbol left, ITypeSymbol right)
    {
        // A native integer's width depends on the target process, so only another native integer always matches.
        if (left.SpecialType is SpecialType.System_IntPtr or SpecialType.System_UIntPtr)
        {
            return right.SpecialType is SpecialType.System_IntPtr or SpecialType.System_UIntPtr;
        }

        var size = GetIntegerSize(left);
        return size > 0 && size == GetIntegerSize(right);
    }

    private static int GetIntegerSize(ITypeSymbol type)
    {
        return type.SpecialType switch
        {
            SpecialType.System_SByte or SpecialType.System_Byte => 1,
            SpecialType.System_Int16 or SpecialType.System_UInt16 => 2,
            SpecialType.System_Int32 or SpecialType.System_UInt32 => 4,
            SpecialType.System_Int64 or SpecialType.System_UInt64 => 8,
            SpecialType.None when type is INamedTypeSymbol { MetadataName: "Int128" or "UInt128" } integer
                && integer.IsInSystemNamespace() => 16,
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

        writer.OpenContainingTypes(spec.Namespace, spec.ParentClass);

        var check = spec.Unchecked ? "unchecked" : "checked";
        var (toStore, fromStore) = spec.Mapping switch
        {
            StoreMapping.Underlying => ("GetUnderlying(value)", $"FromUnderlying<{spec.ValueTypeName}>(value)"),
            StoreMapping.String => ("FormatInvariant(value)", $"ParseInvariant<{spec.ValueTypeName}>(value)"),
            StoreMapping.Direct => ($"{check}(({spec.StoreTypeName})value)", $"{check}(({spec.ValueTypeName})value)"),
            _ => ($"{check}(({spec.StoreTypeName})GetUnderlying(value))",
                $"FromUnderlying<{spec.ValueTypeName}>({check}(({spec.UnderlyingTypeName})value))"),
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
                            /// Converts a {{ValueTypesGenerator.GetTypeReference(spec.ValueTypeName)}} to its store form.
                            /// </summary>
                            /// <param name="value">The value to convert.</param>
                            /// <returns>The store form of <paramref name="value"/>.</returns>
                            /// <exception cref="{{GlobalTypes.InvalidOperationException}}"><see cref="FromStore"/> could not read the store
                            /// form of <paramref name="value"/>, for example because the value is uninitialized.</exception>
                            public static {{spec.StoreTypeName}} ToStore({{spec.ValueTypeName}} value)
                            {
                                var store = {{toStore}};
                                EnsureReadable(store);
                                return store;
                            }

                            /// <summary>
                            /// Converts a store value back to a {{ValueTypesGenerator.GetTypeReference(spec.ValueTypeName)}}.
                            /// </summary>
                            /// <param name="value">The stored value.</param>
                            /// <returns>The value that <paramref name="value"/> stores.</returns>
                            public static {{spec.ValueTypeName}} FromStore({{spec.StoreTypeName}} value)
                            {
                                return {{fromStore}};
                            }
                            """);

        // Check every value, not only the default. A conversion can lose a fraction and leave a zero that the type rejects.
        writer.WriteBlock($$"""
                            private static void EnsureReadable({{spec.StoreTypeName}} store)
                            {
                                try
                                {
                                    _ = FromStore(store);
                                }
                                catch ({{GlobalTypes.Exception}} exception)
                                {
                                    throw new {{GlobalTypes.InvalidOperationException}}(
                                        "Cannot store this {{spec.ValueTypeShortName}}, because it could not be read back. Use a nullable property for a missing value.",
                                        exception);
                                }
                            }
                            """);

        if (spec.Mapping is StoreMapping.Underlying or StoreMapping.ViaUnderlying)
        {
            // IValue permits explicit interface implementations and does not require public casts.
            writer.WriteBlock($$"""
                                private static {{spec.UnderlyingTypeName}} GetUnderlying<TSelf>(TSelf value)
                                    where TSelf : struct, {{Namespaces.Values}}.IValue<TSelf, {{spec.UnderlyingTypeName}}>
                                    => TSelf.ConvertTo(value);

                                private static TSelf FromUnderlying<TSelf>({{spec.UnderlyingTypeName}} value)
                                    where TSelf : struct, {{Namespaces.Values}}.IValue<TSelf, {{spec.UnderlyingTypeName}}>
                                    => (TSelf)value;
                                """);
        }
        else if (spec.Mapping == StoreMapping.String)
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

        writer.CloseContainingTypes();

        return writer.ToSourceText();
    }
}
