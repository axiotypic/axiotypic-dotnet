// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Axiotypic.Values.Generators.Extensions;
using Axiotypic.Values.Generators.Model;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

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
        var diagnostics = context.SyntaxProvider.ForAttributeWithMetadataName(
            attributeMetadataName,
            predicate: static (node, _) => node is StructDeclarationSyntax,
            transform: static (ctx, ct) => GetUsageDiagnostic(ctx, ct))
            .Where(static diagnostic => diagnostic is not null);
        context.RegisterSourceOutput(
            diagnostics.Combine(context.CompilationProvider),
            static (spc, pair) => spc.ReportDiagnostic(pair.Left!.Value.ToDiagnostic(pair.Right)));

        var specs = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                attributeMetadataName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: (ctx, ct) => GetValueTypeSpec(ctx, valueTypeKind, ct))
            .Where(static spec => spec is not null);

        context.RegisterSourceOutput(specs, static (spc, spec) => EmitSpec(spc, spec!));

        var jsonDiagnostics = specs
            .Where(static spec => spec!.JsonDiagnostic is not null || spec.JsonSourceGenerationDiagnostic is not null)
            .Combine(hasJsonSerializerContext)
            .Combine(context.CompilationProvider);

        context.RegisterSourceOutput(jsonDiagnostics, static (spc, pair) =>
        {
            var ((spec, hasContext), compilation) = pair;

            if (spec!.JsonDiagnostic is { } diagnostic)
            {
                spc.ReportDiagnostic(diagnostic.ToDiagnostic(compilation));
            }

            if (hasContext && spec.JsonSourceGenerationDiagnostic is { } warning)
            {
                spc.ReportDiagnostic(warning.ToDiagnostic(compilation));
            }
        });
    }

    private static EquatableDiagnostic? GetUsageDiagnostic(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var type = (INamedTypeSymbol)context.TargetSymbol;
        var markers = type.GetAttributes().Where(static attribute => attribute.AttributeClass?.ToDisplayString()
            is TypeNames.EquatableValueAttributeFullName or TypeNames.ComparableValueAttributeFullName
            or TypeNames.AddableValueAttributeFullName or TypeNames.DivisibleValueAttributeFullName).ToArray();
        if (markers.Length == 0
            || !ReferenceEquals(context.Attributes[0].ApplicationSyntaxReference?.GetSyntax(ct),
                markers[0].ApplicationSyntaxReference?.GetSyntax(ct)))
        {
            return null;
        }

        var descriptor = markers.Length > 1 ? Diagnostics.MultipleMarkers
            : !type.AllInterfaces.Any(IsValueTypeInterface) ? Diagnostics.MissingValueInterface : null;
        if (descriptor is null)
        {
            return null;
        }

        var location = context.TargetNode.GetLocation();
        return EquatableDiagnostic.Create(descriptor, location, type.Name);
    }

    private static void EmitSpec(SourceProductionContext context, ValueTypeSpec value)
    {
        context.CancellationToken.ThrowIfCancellationRequested();

        var diagnostics = new List<Diagnostic>();
        var result = Emitter.GenerateValueStruct(value, diagnostics.Add);

        context.AddSource(value.SourceHintName, result);

        foreach (var d in diagnostics)
        {
            context.ReportDiagnostic(d);
        }
    }

    private static ValueTypeSpec? GetValueTypeSpec(
        GeneratorAttributeSyntaxContext context,
        ValueTypeKind valueTypeKind,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (context.TargetNode is not StructDeclarationSyntax structDeclarationSyntax
            || context.TargetSymbol is not INamedTypeSymbol namedTypeSymbol
            || context.Attributes.IsDefaultOrEmpty)
        {
            return null;
        }

        // Ensure exactly one value-type marker attribute is applied across all partial declarations,
        // and emit once for the primary attribute application.
        AttributeData? primaryAttribute = null;
        var markerAttributeCount = 0;

        foreach (var attr in namedTypeSymbol.GetAttributes())
        {
            var attrFullName = attr.AttributeClass?.ToDisplayString();
            if (attrFullName is TypeNames.EquatableValueAttributeFullName
                or TypeNames.ComparableValueAttributeFullName
                or TypeNames.AddableValueAttributeFullName
                or TypeNames.DivisibleValueAttributeFullName)
            {
                primaryAttribute ??= attr;
                markerAttributeCount++;
            }
        }

        if (markerAttributeCount != 1 || primaryAttribute is null)
        {
            return null;
        }

        var currentAttrSyntax = context.Attributes[0].ApplicationSyntaxReference?.GetSyntax(ct);
        var primaryAttrSyntax = primaryAttribute.ApplicationSyntaxReference?.GetSyntax(ct);
        if (!ReferenceEquals(currentAttrSyntax, primaryAttrSyntax))
        {
            return null;
        }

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

        var ns = GetNamespace(structDeclarationSyntax);
        var parent = GetParentClasses(structDeclarationSyntax);

        var implementedInterfaces = namedTypeSymbol.AllInterfaces;
        var valueTypeInterface = implementedInterfaces
            .Where(static i => IsValueTypeInterface(i) && i.TypeArguments.Length == 2)
            .OrderByDescending(GetValueTypeInterfaceRank)
            .FirstOrDefault();
        var utf8SerializableInterface = namedTypeSymbol.Interfaces.FirstOrDefault(static i => i.Name == TargetNames.IUtf8SpanSerializableInterfaceName);

        ct.ThrowIfCancellationRequested();

        if (valueTypeInterface is null)
        {
            return null;
        }

        var containedTypeSymbol = valueTypeInterface.TypeArguments[1];
        var containedTypeFullName = containedTypeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var containedTypeInterfaces = containedTypeSymbol.AllInterfaces;

        var emitTryParseUtf8SpanMethod = false;
        var emitParseUtf8Method = false;
        var emitTryFormatUtf8Method = false;
        var emitUtf8SpanSerializableInterface = false;

        // Only attempt to find UTF8 interfaces on contained type if `IUtf8SpanSerializable` interface is present
        if (utf8SerializableInterface is not null)
        {
            foreach (var i in containedTypeInterfaces)
            {
                if (i.Name == TargetNames.IUtf8SpanSerializableInterfaceName)
                {
                    emitTryFormatUtf8Method = true;
                    emitTryParseUtf8SpanMethod = true;
                    emitParseUtf8Method = true;
                    emitUtf8SpanSerializableInterface = true;
                    break;
                }

                if (i.Name == TargetNames.IUtf8SpanFormattableInterfaceName)
                {
                    emitTryFormatUtf8Method = true;
                    continue;
                }

                if (i.Name == TargetNames.IUtf8SpanParsableInterfaceName)
                {
                    emitTryParseUtf8SpanMethod = true;
                    emitParseUtf8Method = true;
                    continue;
                }
            }

            if (!emitUtf8SpanSerializableInterface)
            {
                emitUtf8SpanSerializableInterface = emitTryFormatUtf8Method && emitTryParseUtf8SpanMethod && emitParseUtf8Method;
            }
        }

        // Check declared constructors across all partial declarations of the struct.
        foreach (var constructor in namedTypeSymbol.InstanceConstructors)
        {
            if (!constructor.IsImplicitlyDeclared
                && constructor.Parameters.Length == 2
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
        spec.EmitUtf8SpanSerializableInterface = emitUtf8SpanSerializableInterface;
        spec.EmitTryFormatUtf8Method = emitTryFormatUtf8Method;
        spec.EmitParseUtf8Method = emitParseUtf8Method;
        spec.EmitTryParseUtf8Method = emitTryParseUtf8SpanMethod;

        spec.EmitImplicitConversionToContainedTypeMethod = emitImplicitDowncast;
        spec.EmitAsciiStringConversion = emitAsciiStringConversion;
        spec.RejectDefault = rejectDefault;

        if (jsonForm != JsonForm.None)
        {
            SetJsonConverter(spec, jsonForm, namedTypeSymbol, containedTypeSymbol, utf8SerializableInterface is not null,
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
        bool declaresUtf8SpanSerializable,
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
                var containedInterfaces = containedType.AllInterfaces;
                var utf8 = declaresUtf8SpanSerializable
                    && containedInterfaces.Any(static i => i.Name == TargetNames.IUtf8SpanFormattableInterfaceName)
                    && containedInterfaces.Any(static i => i.Name == TargetNames.IUtf8SpanParsableInterfaceName);
                var span = containedInterfaces.Any(static i => i.Name == TargetNames.ISpanFormattableInterfaceName)
                    && containedInterfaces.Any(static i => i.Name == TargetNames.ISpanParsableInterfaceName);

                converter = utf8 ? "JsonUtf8SpanSerializableValueConverter"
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

    private static bool IsValueTypeInterface(INamedTypeSymbol? interfaceSymbol)
    {
        return interfaceSymbol?.Name is "IEquatableValue" or "IComparableValue" or "IAddableValue" or "IDivisibleValue";
    }

    private static int GetValueTypeInterfaceRank(INamedTypeSymbol interfaceSymbol)
    {
        return interfaceSymbol.Name switch
        {
            "IDivisibleValue" => 4,
            "IAddableValue" => 3,
            "IComparableValue" => 2,
            "IEquatableValue" => 1,
            _ => 0,
        };
    }

    internal static string GetNamespace(BaseTypeDeclarationSyntax syntax)
    {
        var nameSpace = string.Empty;

        // Get the containing syntax node for the type declaration (could be a nested type, for example)
        var potentialNamespaceParent = syntax.Parent;

        // Keep moving "out" of nested classes etc until we get to a namespace or until we run out of parents
        while (potentialNamespaceParent is not null and
               not NamespaceDeclarationSyntax
               and not FileScopedNamespaceDeclarationSyntax)
        {
            potentialNamespaceParent = potentialNamespaceParent.Parent;
        }

        // Build up the final namespace by looping until we no longer have a namespace declaration
        if (potentialNamespaceParent is not BaseNamespaceDeclarationSyntax namespaceParent)
        {
            return nameSpace;
        }

        // We have a namespace. Use that as the type
        nameSpace = namespaceParent.Name.ToString();

        // Keep moving "out" of the namespace declarations until we run out of nested namespace declarations
        while (true)
        {
            if (namespaceParent.Parent is not NamespaceDeclarationSyntax parent)
            {
                break;
            }

            // Add the outer namespace as a prefix to the final namespace
            nameSpace = $"{parent.Name}.{nameSpace}";
            namespaceParent = parent;
        }

        return nameSpace;
    }

    internal static ParentClass? GetParentClasses(BaseTypeDeclarationSyntax typeSyntax)
    {
        // Try and get the parent syntax. If it isn't a type like class/struct, this will be null
        var parentSyntax = typeSyntax.Parent as TypeDeclarationSyntax;
        ParentClass? parentClassInfo = null;

        // Keep looping while we're in a supported nested type
        while (parentSyntax != null && IsAllowedKind(parentSyntax.Kind()))
        {
            // Record the parent type keyword (class/struct etc) and name
            parentClassInfo = new(
                keyword: parentSyntax.IsKind(SyntaxKind.RecordStructDeclaration)
                    ? "record struct"
                    : parentSyntax.Keyword.ValueText,
                name: parentSyntax.Identifier.ToString() + parentSyntax.TypeParameterList,
                child: parentClassInfo); // set the child link (null initially)

            // Move to the next outer type
            parentSyntax = parentSyntax.Parent as TypeDeclarationSyntax;
        }

        // return a link to the outermost parent type
        return parentClassInfo;
    }

    // We can only be nested in class/struct/record/record struct
    private static bool IsAllowedKind(SyntaxKind kind)
    {
        return kind is SyntaxKind.ClassDeclaration or
            SyntaxKind.StructDeclaration or
            SyntaxKind.RecordDeclaration or
            SyntaxKind.RecordStructDeclaration;
    }
}
