// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using System.Text;
using Axiotypic.Values.Generators.Extensions;
using Axiotypic.Values.Generators.Model;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axiotypic.Values.Generators;

[Generator]
public sealed partial class ValueTypesGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
#if LAUNCH_DEBUGGER
        System.Diagnostics.Debugger.Launch();
#endif

        // System.Text.Json source generation reads the compilation before any generator runs, so it
        // cannot see a [JsonConverter] attached here. Warn when this project declares a context.
        var hasJsonSerializerContext = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                TypeNames.JsonSerializableAttributeFullName,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: static (_, _) => true)
            .Collect()
            .Select(static (contexts, _) => !contexts.IsEmpty);

        RegisterAttributePipeline(context, TypeNames.EquatableValueAttributeFullName, ValueTypeKind.Equatable, hasJsonSerializerContext);
        RegisterAttributePipeline(context, TypeNames.ComparableValueAttributeFullName, ValueTypeKind.Comparable, hasJsonSerializerContext);
        RegisterAttributePipeline(context, TypeNames.AddableValueAttributeFullName, ValueTypeKind.Addable, hasJsonSerializerContext);
        RegisterAttributePipeline(context, TypeNames.DivisibleValueAttributeFullName, ValueTypeKind.Divisible, hasJsonSerializerContext);
    }

    private static void RegisterAttributePipeline(
        IncrementalGeneratorInitializationContext context,
        string attributeMetadataName,
        ValueTypeKind valueTypeKind,
        IncrementalValueProvider<bool> hasJsonSerializerContext)
    {
        var analyses = context.SyntaxProvider.ForAttributeWithMetadataName(
            attributeMetadataName,
            predicate: static (node, _) => node is StructDeclarationSyntax,
            transform: (ctx, ct) => Analyse(ctx, valueTypeKind, ct));

        context.RegisterSourceOutput(
            analyses.Where(static result => result.Diagnostic is not null).Combine(context.CompilationProvider),
            static (spc, pair) => spc.ReportDiagnostic(pair.Left.Diagnostic!.Value.ToDiagnostic(pair.Right)));

        var specs = analyses.Where(static result => result.Spec is not null).Select(static (result, _) => result.Spec!);
        context.RegisterSourceOutput(specs, static (spc, spec) =>
        {
            spc.CancellationToken.ThrowIfCancellationRequested();
            spc.AddSource(spec.SourceHintName, Emitter.GenerateValueStruct(spec));
        });

        var jsonDiagnostics = specs
            .Where(static spec => spec.JsonDiagnostic is not null || spec.JsonSourceGenerationDiagnostic is not null)
            .Combine(hasJsonSerializerContext)
            .Combine(context.CompilationProvider);

        context.RegisterSourceOutput(jsonDiagnostics, static (spc, pair) =>
        {
            var ((spec, hasContext), compilation) = pair;

            if (spec.JsonDiagnostic is { } diagnostic)
            {
                spc.ReportDiagnostic(diagnostic.ToDiagnostic(compilation));
            }

            if (hasContext && spec.JsonSourceGenerationDiagnostic is { } warning)
            {
                spc.ReportDiagnostic(warning.ToDiagnostic(compilation));
            }
        });
    }

    private static (ValueTypeSpec? Spec, EquatableDiagnostic? Diagnostic) Analyse(
        GeneratorAttributeSyntaxContext context,
        ValueTypeKind valueTypeKind,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var syntax = (StructDeclarationSyntax)context.TargetNode;
        var type = (INamedTypeSymbol)context.TargetSymbol;
        var marker = context.Attributes[0];

        // Each marker has its own pipeline. Only the first reports conflicts across partial declarations.
        var foundMarker = false;
        foreach (var attribute in type.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() is TypeNames.EquatableValueAttributeFullName
                or TypeNames.ComparableValueAttributeFullName
                or TypeNames.AddableValueAttributeFullName
                or TypeNames.DivisibleValueAttributeFullName)
            {
                if (foundMarker)
                {
                    return (null, EquatableDiagnostic.Create(Diagnostics.MultipleMarkers, syntax.Identifier.GetLocation(), type.Name));
                }

                if (attribute.ApplicationSyntaxReference?.SyntaxTree != marker.ApplicationSyntaxReference?.SyntaxTree
                    || attribute.ApplicationSyntaxReference?.Span != marker.ApplicationSyntaxReference?.Span)
                {
                    return default;
                }

                foundMarker = true;
            }
        }

        var interfaceName = valueTypeKind switch
        {
            ValueTypeKind.Equatable => TypeNames.IEquatableValueInterfaceName,
            ValueTypeKind.Comparable => TypeNames.IComparableValueInterfaceName,
            ValueTypeKind.Addable => TypeNames.AddableValueInterfaceName,
            ValueTypeKind.Divisible => TypeNames.IDivisibleValueInterfaceName,
            _ => throw new ArgumentOutOfRangeException(nameof(valueTypeKind)),
        };

        var compilation = context.SemanticModel.Compilation;
        var contract = compilation.GetTypeByMetadataName($"{TypeNames.ValueTypesNamespace}.{interfaceName}`2");
        var valueInterface = FindSelfInterface(type, contract);
        if (valueInterface is null)
        {
            return (null, EquatableDiagnostic.Create(
                Diagnostics.MissingValueInterface, syntax.Identifier.GetLocation(), type.Name, interfaceName));
        }

        var utf8 = FindSelfInterface(type, compilation.GetTypeByMetadataName("Axiotypic.Values.Primitives.IUtf8SpanSerializable`1"));
        return (GetValueTypeSpec(syntax, type, marker, valueTypeKind, valueInterface.TypeArguments[1], utf8 is not null, ct), null);
    }

    internal static INamedTypeSymbol? FindSelfInterface(ITypeSymbol type, INamedTypeSymbol? definition)
    {
        foreach (var contract in type.AllInterfaces)
        {
            if (SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, definition)
                && SymbolEqualityComparer.Default.Equals(contract.TypeArguments[0], type))
            {
                return contract;
            }
        }

        return null;
    }

    private static ValueTypeSpec GetValueTypeSpec(
        StructDeclarationSyntax structDeclarationSyntax,
        INamedTypeSymbol namedTypeSymbol,
        AttributeData primaryAttribute,
        ValueTypeKind valueTypeKind,
        ITypeSymbol containedTypeSymbol,
        bool implementsUtf8,
        CancellationToken ct)
    {
        var emitConstructor = true;
        var maxSerializedCharLength = 0;
        var emitImplicitDowncast = true;
        var emitAsciiStringConversion = false;
        var rejectDefault = false;
        var jsonForm = JsonForm.None;

        foreach (var namedArg in primaryAttribute.NamedArguments)
        {
            switch (namedArg.Key)
            {
                case "MaxSerializedCharLength" when namedArg.Value.Value is int maxLen && maxLen > 0:
                    maxSerializedCharLength = maxLen;
                    break;
                case "ImplicitDowncast" when namedArg.Value.Value is bool implicitDowncast:
                    emitImplicitDowncast = implicitDowncast;
                    break;
                case "AsciiStringConversion" when namedArg.Value.Value is bool asciiConversion:
                    emitAsciiStringConversion = asciiConversion;
                    break;
                case "RejectDefault" when namedArg.Value.Value is bool reject:
                    rejectDefault = reject;
                    break;
                case "Json" when namedArg.Value.Value is int json:
                    jsonForm = (JsonForm)json;
                    break;
            }
        }

        ct.ThrowIfCancellationRequested();

        var ns = GetNamespace(namedTypeSymbol);
        var parent = GetParentClasses(structDeclarationSyntax);

        var containedTypeFullName = containedTypeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var emitTryFormatUtf8Method = implementsUtf8
            && ImplementsSystemInterface(containedTypeSymbol, TargetNames.IUtf8SpanFormattableInterfaceName);
        var emitParseUtf8Method = implementsUtf8
            && ImplementsSystemInterface(containedTypeSymbol, TargetNames.IUtf8SpanParsableInterfaceName, selfTyped: true);
        var emitTryParseUtf8SpanMethod = emitParseUtf8Method;
        var supportsUtf8 = emitTryFormatUtf8Method && emitParseUtf8Method;

        // Check declared constructors across all partial declarations of the struct.
        foreach (var constructor in namedTypeSymbol.InstanceConstructors)
        {
            if (!constructor.IsImplicitlyDeclared
                && constructor.Parameters.Length == 2
                && constructor.Parameters[0].RefKind == RefKind.None
                && constructor.Parameters[1].RefKind == RefKind.None
                && SymbolEqualityComparer.Default.Equals(constructor.Parameters[0].Type, containedTypeSymbol)
                && constructor.Parameters[1].Type.SpecialType == SpecialType.System_Boolean)
            {
                emitConstructor = false;
                break;
            }
        }

        // IValue<TSelf, T> requires IParsable<TSelf> and ISpanParsable<TSelf>.
        // Generate these members unless the struct already defines them.
        var emitParseStringMethod = true;
        var emitTryParseStringMethod = true;
        var emitParseSpanMethod = true;
        var emitTryParseSpanMethod = true;

        var useGetStringMethod = false;
        var useGetStringSpanMethod = false;

        var equalsMethod = MemberEmission.Default;
        var compareToMethod = MemberEmission.Default;
        var emitEqualsObjectMethod = true;
        var emitGetHashCodeMethod = true;
        var emitTryFormatMethod = true;
        var emitToStringOverrideMethod = true;
        var emitIFormattableToStringMethod = true;

        // GetMembers covers all partial declarations of the struct.
        foreach (var method in namedTypeSymbol.GetMembers().OfType<IMethodSymbol>())
        {
            ct.ThrowIfCancellationRequested();

            switch (method.GetMemberName())
            {
                case TargetNames.GetStringMethodName when method.IsStatic:
                    useGetStringMethod |= method.IsGetStringMethod();
                    useGetStringSpanMethod |= method.IsGetStringSpanMethod();
                    break;

                case TargetNames.ParseMethodName when method.IsStatic:
                    emitParseStringMethod &= !method.TakesStringAndProvider();
                    emitParseSpanMethod &= !method.IsSpanParseMethod(SpecialType.System_Char);
                    emitParseUtf8Method &= !method.IsSpanParseMethod(SpecialType.System_Byte);
                    break;

                case TargetNames.TryParseMethodName when method.IsStatic:
                    emitTryParseStringMethod &= !method.IsStringTryParseMethod();
                    emitTryParseSpanMethod &= !method.IsSpanTryParseMethod(SpecialType.System_Char);
                    emitTryParseUtf8SpanMethod &= !method.IsSpanTryParseMethod(SpecialType.System_Byte);
                    break;

                case TargetNames.EqualsMethodName when !method.IsStatic:
                    equalsMethod = GetSelfMethodEmission(method, equalsMethod);
                    emitEqualsObjectMethod &= !method.TakesOnlyObject();
                    break;

                case TargetNames.CompareToMethodName when !method.IsStatic:
                    compareToMethod = GetSelfMethodEmission(method, compareToMethod);
                    break;

                case TargetNames.GetHashCodeMethodName when !method.IsStatic:
                    emitGetHashCodeMethod &= !method.TakesNothing();
                    break;

                case TargetNames.TryFormatMethodName when !method.IsStatic:
                    emitTryFormatMethod &= !method.IsTryFormatMethod(SpecialType.System_Char);
                    emitTryFormatUtf8Method &= !method.IsTryFormatMethod(SpecialType.System_Byte);
                    break;

                case TargetNames.ToStringMethodName when !method.IsStatic:
                    emitToStringOverrideMethod &= !method.TakesNothing();
                    emitIFormattableToStringMethod &= !method.TakesStringAndProvider();
                    break;
            }
        }

        ct.ThrowIfCancellationRequested();

        // The unsigned types implement negation, but its result is not a negative number.
        var supportsUnaryNegation = containedTypeSymbol.SpecialType is not (SpecialType.System_Byte
            or SpecialType.System_UInt16 or SpecialType.System_UInt32 or SpecialType.System_UInt64
            or SpecialType.System_UIntPtr or SpecialType.System_Char)
            && containedTypeFullName is not "global::System.UInt128";

        ValueTypeSpec spec = valueTypeKind switch
        {
            ValueTypeKind.Equatable => new EquatableValueTypeSpec(),
            ValueTypeKind.Comparable => new ComparableValueTypeSpec
            {
                CompareToMethod = compareToMethod
            },
            ValueTypeKind.Addable => new AddableValueTypeSpec
            {
                CompareToMethod = compareToMethod,
                SupportsUnaryNegation = supportsUnaryNegation,
            },
            ValueTypeKind.Divisible => new DivisibleValueTypeGenerationSpec
            {
                CompareToMethod = compareToMethod,
                SupportsUnaryNegation = supportsUnaryNegation,
                UseGenericMultiply = UseGenericOperator(containedTypeSymbol, "Multiply"),
                UseGenericDivision = UseGenericOperator(containedTypeSymbol, "Division"),
                UseGenericModulus = UseGenericOperator(containedTypeSymbol, "Modulus"),
            },
            _ => throw new NotImplementedException()
        };

        spec.ValueTypeName = structDeclarationSyntax.Identifier.Text;
        spec.SourceHintName = GetSourceHintName(namedTypeSymbol);
        spec.ContainedValueTypeName = containedTypeFullName;
        spec.ContainedTypeIsValueType = containedTypeSymbol.IsValueType;
        spec.Namespace = ns;
        spec.Accessibility = namedTypeSymbol.DeclaredAccessibility;
        spec.ParentClass = parent;
        spec.EmitConstructor = emitConstructor;
        spec.EqualsMethod = equalsMethod;
        spec.EmitEqualsObjectMethod = emitEqualsObjectMethod;
        spec.EmitGetHashCodeMethod = emitGetHashCodeMethod;

        // IFormattable
        spec.EmitToStringFormattableMethod = emitIFormattableToStringMethod;
        spec.EmitTryFormatMethod = emitTryFormatMethod;

        spec.EmitToStringOverrideMethod = emitToStringOverrideMethod;

        spec.UseGetString = useGetStringMethod;
        spec.UseGetStringSpan = useGetStringSpanMethod;

        if (maxSerializedCharLength > 0)
        {
            spec.MaxSerializedCharLength = maxSerializedCharLength;
        }

        // IParsable<TSelf>
        spec.EmitParseStringMethod = emitParseStringMethod;
        spec.EmitTryParseStringMethod = emitTryParseStringMethod;

        // ISpanParsable<TSelf>
        spec.EmitParseSpanMethod = emitParseSpanMethod;
        spec.EmitTryParseSpanMethod = emitTryParseSpanMethod;

        // IUtf8SpanSerializable
        spec.EmitTryFormatUtf8Method = emitTryFormatUtf8Method;
        spec.EmitParseUtf8Method = emitParseUtf8Method;
        spec.EmitTryParseUtf8Method = emitTryParseUtf8SpanMethod;

        spec.EmitImplicitConversionToContainedTypeMethod = emitImplicitDowncast;
        spec.EmitAsciiStringConversion = emitAsciiStringConversion;
        spec.RejectDefault = rejectDefault;

        if (jsonForm != JsonForm.None)
        {
            SetJsonConverter(spec, jsonForm, namedTypeSymbol, containedTypeSymbol, supportsUtf8,
                parent, structDeclarationSyntax.Identifier.GetLocation());
        }

        return spec;
    }

    /// <summary>
    /// Decides how to emit a public <c>Equals(TSelf)</c> or <c>CompareTo(TSelf)</c>, given a declared overload.
    /// </summary>
    private static MemberEmission GetSelfMethodEmission(IMethodSymbol method, MemberEmission current)
    {
        if (!method.TakesOnlySelf())
        {
            return current;
        }

        if (method.ExplicitInterfaceImplementations.IsEmpty)
        {
            return MemberEmission.None;
        }

        // The generated operators call the public overload, which an explicit implementation does not provide.
        return current == MemberEmission.None ? current : MemberEmission.ForwardToInterface;
    }

    private static void SetJsonConverter(
        ValueTypeSpec spec,
        JsonForm jsonForm,
        INamedTypeSymbol valueType,
        ITypeSymbol containedType,
        bool supportsUtf8,
        ParentClass? parent,
        Location location)
    {
        var containedName = containedType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        string? converter = null;
        string? typeArguments = null;
        string? problem = null;

        switch (jsonForm)
        {
            case JsonForm.Number:
                converter = GetNumberConverterName(containedType.SpecialType);
                typeArguments = spec.ValueTypeName;
                problem = converter is null
                    ? $"Json = Number needs a numeric underlying type, and '{containedName}' is not one"
                    : null;
                break;

            case JsonForm.String:
                var span = ImplementsSystemInterface(containedType, TargetNames.ISpanFormattableInterfaceName)
                    && ImplementsSystemInterface(containedType, TargetNames.ISpanParsableInterfaceName, selfTyped: true);

                converter = supportsUtf8 ? "JsonUtf8SpanSerializableValueConverter"
                    : span ? "JsonSpanSerializableValueConverter"
                    : null;
                typeArguments = $"{spec.ValueTypeName}, {spec.ContainedValueTypeName}";
                problem = converter is null
                    ? $"Json = String needs an underlying type that formats and parses spans, and '{containedName}' does not"
                    : null;
                break;

            default:
                problem = $"Json = {(int)jsonForm} is not a ValueJson member";
                break;
        }

        if (problem is null && HasGenericParent(parent))
        {
            problem = "it is nested in a generic type";
        }

        if (problem is not null)
        {
            spec.JsonDiagnostic = EquatableDiagnostic.Create(Diagnostics.UnsupportedJsonForm, location, valueType.Name, problem);
            return;
        }

        // System.Text.Json allows one JsonConverterAttribute per type, counting derived attributes.
        if (valueType.GetAttributes().Any(static attribute => IsJsonConverterAttribute(attribute.AttributeClass)))
        {
            var displayName = jsonForm == JsonForm.Number
                ? $"{converter}<{valueType.Name}>"
                : $"{converter}<{valueType.Name}, {containedName}>";
            spec.JsonDiagnostic = EquatableDiagnostic.Create(Diagnostics.DeclaredJsonConverter, location, valueType.Name, displayName);
            return;
        }

        spec.JsonConverterTypeName = $"{Namespaces.ValuesJson}.{converter}<{typeArguments}>";
        spec.JsonSourceGenerationDiagnostic = EquatableDiagnostic.Create(
            Diagnostics.JsonSourceGenerationCannotSeeConverter, location, valueType.Name);
    }

    private static bool IsJsonConverterAttribute(INamedTypeSymbol? attributeClass)
    {
        for (var type = attributeClass; type is not null; type = type.BaseType)
        {
            if (type.ToDisplayString() == TypeNames.JsonConverterAttributeFullName)
            {
                return true;
            }
        }

        return false;
    }

    private static string? GetNumberConverterName(SpecialType specialType)
    {
        return specialType switch
        {
            SpecialType.System_SByte => "JsonSByteValueConverter",
            SpecialType.System_Byte => "JsonByteValueConverter",
            SpecialType.System_Int16 => "JsonInt16ValueConverter",
            SpecialType.System_UInt16 => "JsonUInt16ValueConverter",
            SpecialType.System_Int32 => "JsonInt32ValueConverter",
            SpecialType.System_UInt32 => "JsonUInt32ValueConverter",
            SpecialType.System_Int64 => "JsonInt64ValueConverter",
            SpecialType.System_UInt64 => "JsonUInt64ValueConverter",
            SpecialType.System_Single => "JsonSingleValueConverter",
            SpecialType.System_Double => "JsonDoubleValueConverter",
            SpecialType.System_Decimal => "JsonDecimalValueConverter",
            _ => null,
        };
    }

    private static bool HasGenericParent(ParentClass? parent)
    {
        for (; parent is not null; parent = parent.Child)
        {
            if (parent.Name.IndexOf('<') >= 0)
            {
                return true;
            }
        }

        return false;
    }

    internal static string GetSourceHintName(INamedTypeSymbol symbol)
    {
        var name = symbol.MetadataName;

        for (var containingType = symbol.ContainingType; containingType is not null; containingType = containingType.ContainingType)
        {
            name = containingType.MetadataName + "+" + name;
        }

        for (var containingNamespace = symbol.ContainingNamespace;
             containingNamespace is { IsGlobalNamespace: false };
             containingNamespace = containingNamespace.ContainingNamespace)
        {
            name = containingNamespace.MetadataName + "." + name;
        }

        var hint = new StringBuilder(name.Length + 70);

        foreach (var character in name)
        {
            _ = hint.Append(character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9'
                or '.' or '+' or '`' or '_' ? character : '_');
        }

        // Roslyn compares hints without case sensitivity. A fixed digest of the original metadata
        // identity keeps these non-security fingerprints distinct and stable across processes.
        using var algorithm = SHA256.Create();
        var digest = algorithm.ComputeHash(Encoding.UTF8.GetBytes(name));
        _ = hint.Append('_').Append(BitConverter.ToString(digest).Replace("-", string.Empty)).Append(".g.cs");
        return hint.ToString();
    }

    private static bool UseGenericOperator(ITypeSymbol type, string name)
    {
        // Keep the operator a direct expression would invoke. An explicit implementation of the
        // same operation may use different rounding or overflow rules.
        if (type.GetMembers("op_" + name).OfType<IMethodSymbol>().Any(method =>
            method.MethodKind == MethodKind.UserDefinedOperator && method.DeclaredAccessibility == Accessibility.Public
            && method.Parameters.Length == 2 && method.Parameters.All(p => SymbolEqualityComparer.Default.Equals(p.Type, type))
            && SymbolEqualityComparer.Default.Equals(method.ReturnType, type)))
        {
            return false;
        }

        var interfaceName = "I" + name + "Operators";
        return type.AllInterfaces.Any(contract => contract.Name == interfaceName && contract.Arity == 3
            && contract.ContainingType is null && contract.ContainingNamespace.ToDisplayString() == "System.Numerics"
            && contract.TypeArguments.All(argument => SymbolEqualityComparer.Default.Equals(argument, type)));
    }

    private static bool ImplementsSystemInterface(ITypeSymbol type, string name, bool selfTyped = false)
    {
        foreach (var contract in type.AllInterfaces)
        {
            if (contract.Name == name && contract.IsInSystemNamespace()
                && contract.Arity == (selfTyped ? 1 : 0)
                && (!selfTyped || SymbolEqualityComparer.Default.Equals(contract.TypeArguments[0], type)))
            {
                return true;
            }
        }

        return false;
    }

    internal static string GetNamespace(INamedTypeSymbol type)
    {
        return type.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : type.ContainingNamespace.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
    }

    internal static ParentClass? GetParentClasses(BaseTypeDeclarationSyntax syntax)
    {
        ParentClass? child = null;
        for (var parent = syntax.Parent as TypeDeclarationSyntax; parent is not null; parent = parent.Parent as TypeDeclarationSyntax)
        {
            var keyword = parent.IsKind(SyntaxKind.RecordStructDeclaration) ? "record struct" : parent.Keyword.ValueText;
            var name = parent.Identifier.Text;
            if (parent.TypeParameterList is { } parameters)
            {
                // Repeat names and variance, without duplicating attributes on type parameters.
                name += "<" + string.Join(", ", parameters.Parameters.Select(static parameter =>
                    parameter.VarianceKeyword.IsKind(SyntaxKind.None)
                        ? parameter.Identifier.Text
                        : $"{parameter.VarianceKeyword.Text} {parameter.Identifier.Text}")) + ">";
            }

            child = new ParentClass(keyword, name, child);
        }

        return child;
    }
}
