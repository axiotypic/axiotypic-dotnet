// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Generators;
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
            predicate: static (node, _) => node is StructDeclarationSyntax || node.IsKind(SyntaxKind.RecordStructDeclaration),
            transform: (ctx, ct) => Analyze(ctx, valueTypeKind, ct));

        context.RegisterSourceOutput(
            analyses.Where(static result => result.Diagnostic is not null).Combine(context.CompilationProvider),
            static (spc, pair) => spc.ReportDiagnostic(pair.Left.Diagnostic!.Value.ToDiagnostic(pair.Right)));

        context.RegisterSourceOutput(
            analyses.Where(static result => result.JsonDiagnostic is not null).Combine(context.CompilationProvider),
            static (spc, pair) => spc.ReportDiagnostic(pair.Left.JsonDiagnostic!.Value.ToDiagnostic(pair.Right)));

        context.RegisterSourceOutput(
            analyses.Where(static result => result.EqualityWarning is not null).Combine(context.CompilationProvider),
            static (spc, pair) => spc.ReportDiagnostic(pair.Left.EqualityWarning!.Value.ToDiagnostic(pair.Right)));

        // The spec holds no source positions, so an edit that only moves the type keeps its generated source.
        var specs = analyses.Where(static result => result.Spec is not null).Select(static (result, _) => result.Spec!);
        context.RegisterSourceOutput(specs, static (spc, spec) =>
        {
            spc.CancellationToken.ThrowIfCancellationRequested();
            spc.AddSource(spec.SourceHintName, Emitter.GenerateValueStruct(spec));
        });

        var jsonContextWarnings = analyses
            .Where(static result => result.JsonContextWarning is not null)
            .Combine(hasJsonSerializerContext)
            .Combine(context.CompilationProvider);

        context.RegisterSourceOutput(jsonContextWarnings, static (spc, pair) =>
        {
            var ((result, hasContext), compilation) = pair;

            if (hasContext)
            {
                spc.ReportDiagnostic(result.JsonContextWarning!.Value.ToDiagnostic(compilation));
            }
        });
    }

    /// <summary>
    /// Describes a marked type. <c>JsonDiagnostic</c> and <c>EqualityWarning</c> can accompany <c>Diagnostic</c>, so that a
    /// warning never hides an error. The last item is the warning to report if the project declares a
    /// <c>JsonSerializerContext</c>.
    /// </summary>
    private static (
        ValueTypeSpec? Spec,
        EquatableDiagnostic? Diagnostic,
        EquatableDiagnostic? JsonDiagnostic,
        EquatableDiagnostic? EqualityWarning,
        EquatableDiagnostic? JsonContextWarning) Analyze(
        GeneratorAttributeSyntaxContext context,
        ValueTypeKind valueTypeKind,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var syntax = (TypeDeclarationSyntax)context.TargetNode;
        var type = (INamedTypeSymbol)context.TargetSymbol;
        var marker = context.Attributes[0];
        var compilation = context.SemanticModel.Compilation;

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
                    return (null, EquatableDiagnostic.Create(
                        Diagnostics.MultipleMarkers, syntax.Identifier.GetLocation(), compilation, type.Name), null, null, null);
                }

                if (attribute.ApplicationSyntaxReference?.SyntaxTree != marker.ApplicationSyntaxReference?.SyntaxTree
                    || attribute.ApplicationSyntaxReference?.Span != marker.ApplicationSyntaxReference?.Span)
                {
                    return default;
                }

                foundMarker = true;
            }
        }

        var problem = syntax is not StructDeclarationSyntax ? "it must be a struct, not a record struct"
            : type.Arity > 0 ? "it must not be generic"
            : FindFileLocalType(type) is { } fileLocal ? $"'{fileLocal.Name}' must not be file-local"
            : GetPartialDeclarationProblem(syntax);

        if (problem is not null)
        {
            return (null, EquatableDiagnostic.Create(
                Diagnostics.UnsupportedValueType, syntax.Identifier.GetLocation(), compilation, type.Name, problem), null, null, null);
        }

        var interfaceName = valueTypeKind switch
        {
            ValueTypeKind.Equatable => TypeNames.IEquatableValueInterfaceName,
            ValueTypeKind.Comparable => TypeNames.IComparableValueInterfaceName,
            ValueTypeKind.Addable => TypeNames.AddableValueInterfaceName,
            ValueTypeKind.Divisible => TypeNames.IDivisibleValueInterfaceName,
            _ => throw new ArgumentOutOfRangeException(nameof(valueTypeKind)),
        };

        var contract = compilation.GetTypeByMetadataName($"{TypeNames.ValueTypesNamespace}.{interfaceName}`2");
        var valueInterface = FindSelfInterface(type, contract);
        if (valueInterface is null)
        {
            return (null, EquatableDiagnostic.Create(
                Diagnostics.MissingValueInterface, syntax.Identifier.GetLocation(), compilation, type.Name, interfaceName), null, null, null);
        }

        var utf8 = FindSelfInterface(type, compilation.GetTypeByMetadataName("Axiotypic.IUtf8SpanSerializable`1"));
        var spec = GetValueTypeSpec(
            syntax, type, compilation, marker, valueTypeKind, valueInterface.TypeArguments[1], utf8 is not null,
            out var jsonDiagnostic, out var equalityWarning, ct);
        var diagnostic = CheckDefaultText(spec, valueInterface.TypeArguments[1], syntax.Identifier.GetLocation(), compilation);
        if (spec is AddableValueTypeSpec && IsUnsigned(valueInterface.TypeArguments[1])
            && FindSelfInterface(type, compilation.GetTypeByMetadataName("Axiotypic.Values.INegatableValue`1")) is not null)
        {
            diagnostic ??= EquatableDiagnostic.Create(
                Diagnostics.UnsupportedNegation, syntax.Identifier.GetLocation(), compilation, type.Name);
        }

        var valueContract = compilation.GetTypeByMetadataName("Axiotypic.Values.IValue`2")?.Construct(type, valueInterface.TypeArguments[1]);
        spec.UseExplicitValidation = valueContract?.GetMembers("IsValidValue").FirstOrDefault() is { } validation
            && type.FindImplementationForInterfaceMember(validation) is IMethodSymbol { ExplicitInterfaceImplementations.IsEmpty: false };

        EquatableDiagnostic? jsonContextWarning = spec.JsonConverterTypeName is null ? null : EquatableDiagnostic.Create(
            Diagnostics.JsonSourceGenerationCannotSeeConverter, syntax.Identifier.GetLocation(), compilation, type.Name);

        return (spec, diagnostic, jsonDiagnostic, equalityWarning, jsonContextWarning);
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

    /// <summary>
    /// Gets the type or its outermost containing type if that is file-local. Generated source is in another file, so it
    /// would declare a second type instead of completing the first.
    /// </summary>
    internal static INamedTypeSymbol? FindFileLocalType(INamedTypeSymbol type)
    {
        while (type.ContainingType is { } outer)
        {
            type = outer;
        }

        return type.IsFileLocal ? type : null;
    }

    // Both generators reopen the marked type and every containing type in another file.
    internal static string? GetPartialDeclarationProblem(TypeDeclarationSyntax syntax)
    {
        if (!syntax.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            return $"the {syntax.Keyword.Text} must be partial";
        }

        for (var parent = syntax.Parent as TypeDeclarationSyntax; parent is not null; parent = parent.Parent as TypeDeclarationSyntax)
        {
            if (!parent.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                return $"its containing type '{parent.Identifier.Text}' must be partial";
            }
        }

        return null;
    }

    private static ValueTypeSpec GetValueTypeSpec(
        TypeDeclarationSyntax syntax,
        INamedTypeSymbol namedTypeSymbol,
        Compilation compilation,
        AttributeData primaryAttribute,
        ValueTypeKind valueTypeKind,
        ITypeSymbol containedTypeSymbol,
        bool implementsUtf8,
        out EquatableDiagnostic? jsonDiagnostic,
        out EquatableDiagnostic? equalityWarning,
        CancellationToken ct)
    {
        var emitConstructor = true;
        var maxSerializedCharLength = 0;
        var emitImplicitDowncast = true;
        var emitAsciiStringConversion = false;
        var rejectDefault = false;
        var tryFormatDefault = false;
        var jsonForm = JsonForm.None;

        foreach (var namedArg in primaryAttribute.NamedArguments)
        {
            switch (namedArg.Key)
            {
                case "MaxSerializedCharLength" when namedArg.Value.Value is int maxLen:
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
                case "TryFormatDefault" when namedArg.Value.Value is bool formatDefault:
                    tryFormatDefault = formatDefault;
                    break;
                case "Json" when namedArg.Value.Value is int json:
                    jsonForm = (JsonForm)json;
                    break;
            }
        }

        ct.ThrowIfCancellationRequested();

        var ns = GetNamespace(namedTypeSymbol);
        var parent = GetParentClasses(syntax);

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
        IMethodSymbol? selfEquality = null;
        IMethodSymbol? objectEquality = null;
        var overridesGetHashCode = false;
        var emitTryFormatMethod = true;
        var emitToStringOverrideMethod = true;
        var emitIFormattableToStringMethod = true;
        var declaredShortOverloads = ShortOverloads.None;

        // GetMembers covers all partial declarations of the struct.
        foreach (var method in namedTypeSymbol.GetMembers().OfType<IMethodSymbol>())
        {
            ct.ThrowIfCancellationRequested();

            declaredShortOverloads |= method.GetShortOverload();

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
                    selfEquality ??= method.TakesOnlySelf() ? method : null;
                    objectEquality ??= method.IsOverride && method.TakesOnlyObject() ? method : null;
                    break;

                case TargetNames.CompareToMethodName when !method.IsStatic:
                    compareToMethod = GetSelfMethodEmission(method, compareToMethod);
                    break;

                case TargetNames.GetHashCodeMethodName when !method.IsStatic:
                    emitGetHashCodeMethod &= !method.TakesNothing();
                    overridesGetHashCode |= method.IsOverride && method.TakesNothing();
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

        // Without an override, the hash code covers the whole underlying value, but declared equality may ignore part of it.
        // Collections never call an Equals(object) or a GetHashCode() that hides the inherited method.
        equalityWarning = !overridesGetHashCode && (selfEquality ?? objectEquality) is { } equality
            ? EquatableDiagnostic.Create(
                Diagnostics.EqualityWithoutHashCode, equality.Locations[0], compilation, namedTypeSymbol.Name)
            : null;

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
            },
            ValueTypeKind.Divisible => new DivisibleValueTypeSpec
            {
                CompareToMethod = compareToMethod,
                UseGenericMultiply = UseGenericOperator(containedTypeSymbol, "Multiply"),
                // sbyte and short have no checked division of their own, so generic math would wrap MinValue / -1.
                UseGenericDivision = containedTypeSymbol.SpecialType is not (SpecialType.System_SByte or SpecialType.System_Int16)
                    && UseGenericOperator(containedTypeSymbol, "Division"),
                UseGenericModulus = UseGenericOperator(containedTypeSymbol, "Modulus"),
            },
            _ => throw new NotImplementedException()
        };

        spec.ValueTypeName = syntax.Identifier.Text;
        spec.SourceHintName = GetSourceHintName(namedTypeSymbol, parent);
        spec.ContainedValueTypeName = containedTypeFullName;
        spec.ContainedTypeIsValueType = containedTypeSymbol.IsValueType;
        spec.UseIsoDateText = containedTypeFullName == GlobalTypes.DateOnly;
        spec.Namespace = ns;
        spec.Accessibility = namedTypeSymbol.DeclaredAccessibility;
        spec.ParentClass = parent;

        // An attribute argument cannot use a type parameter, and a type can have only one converter attribute.
        spec.EmitTypeConverter = !HasGenericParent(parent)
            && !HasAttribute(namedTypeSymbol, TypeNames.TypeConverterAttributeFullName);
        spec.EmitConstructor = emitConstructor;
        spec.EqualsMethod = equalsMethod;
        spec.EmitEqualsObjectMethod = emitEqualsObjectMethod;
        spec.EmitGetHashCodeMethod = emitGetHashCodeMethod;

        spec.DeclaredShortOverloads = declaredShortOverloads;

        // IFormattable
        spec.EmitToStringFormattableMethod = emitIFormattableToStringMethod;
        spec.EmitTryFormatMethod = emitTryFormatMethod;

        spec.EmitToStringOverrideMethod = emitToStringOverrideMethod;

        spec.UseGetString = useGetStringMethod;
        spec.UseGetStringSpan = useGetStringSpanMethod;

        spec.MaxSerializedCharLength = maxSerializedCharLength;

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
        spec.TryFormatDefault = tryFormatDefault;
        // C# cannot overload on ref versus out, return type or static versus instance.
        spec.EmitTryGetValue = rejectDefault && namedTypeSymbol.Name != "TryGetValue"
            && !namedTypeSymbol.GetMembers("TryGetValue").Any(member => member is not IMethodSymbol method
                || (method.Arity == 0 && method.Parameters.Length == 1 && method.Parameters[0].RefKind != RefKind.None
                    && SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, containedTypeSymbol)));

        jsonDiagnostic = jsonForm == JsonForm.None ? null : SetJsonConverter(
            spec, jsonForm, namedTypeSymbol, containedTypeSymbol, supportsUtf8, parent, syntax.Identifier.GetLocation(), compilation);

        return spec;
    }

    /// <summary>
    /// Reports a type whose generated text would lose part of the value, or depend on the culture.
    /// </summary>
    private static EquatableDiagnostic? CheckDefaultText(
        ValueTypeSpec spec, ITypeSymbol containedType, Location location, Compilation compilation)
    {
        var reason = spec.ContainedValueTypeName switch
        {
            "global::System.DateTime" => "the default text of 'DateTime' loses fractions of a second and the Kind",
            "global::System.DateTimeOffset" => "the default text of 'DateTimeOffset' loses fractions of a second",
            "global::System.TimeOnly" => "the default text of 'TimeOnly' loses seconds and fractions of a second",
            _ when containedType is ITypeParameterSymbol parameter => GetTypeParameterReason(parameter, compilation),
            _ => null,
        };

        if (reason is null)
        {
            return null;
        }

        // The other generated members for text call these, or call members that the type declares itself.
        var missing = new List<string>();
        AddIf(spec.EmitTryFormatMethod, "TryFormat(Span<char>, out int, ReadOnlySpan<char>, IFormatProvider)");
        AddIf(spec.EmitTryParseSpanMethod, $"TryParse(ReadOnlySpan<char>, IFormatProvider, out {spec.ValueTypeName})");
        AddIf(spec.EmitTryFormatUtf8Method, "TryFormat(Span<byte>, out int, ReadOnlySpan<char>, IFormatProvider)");
        AddIf(spec.EmitTryParseUtf8Method, $"TryParse(ReadOnlySpan<byte>, IFormatProvider, out {spec.ValueTypeName})");

        return missing.Count == 0 ? null : EquatableDiagnostic.Create(
            Diagnostics.DefaultTextLosesData, location, compilation, spec.ValueTypeName,
            $"declare {string.Join(" and ", missing)}, because {reason}");

        void AddIf(bool generated, string member)
        {
            if (generated)
            {
                missing.Add(member);
            }
        }
    }

    // A containing type can supply the underlying type. The generator sees only the type parameter, so it cannot choose
    // text that suits each type argument.
    private static string? GetTypeParameterReason(ITypeParameterSymbol parameter, Compilation compilation)
    {
        var allowed = new List<string>();
        foreach (var name in new[] { "DateOnly", "DateTime", "DateTimeOffset", "TimeOnly" })
        {
            if (compilation.GetTypeByMetadataName("System." + name) is { } candidate && Allows(parameter, candidate, compilation))
            {
                allowed.Add($"'{name}'");
            }
        }

        return allowed.Count == 0 ? null
            : $"'{parameter.Name}' can be {string.Join(" or ", allowed)}, whose default text loses data or depends on the culture";
    }

    /// <summary>
    /// Determines whether a struct can be the type argument. A constraint that this method cannot check counts as met.
    /// </summary>
    private static bool Allows(ITypeParameterSymbol parameter, INamedTypeSymbol candidate, Compilation compilation)
    {
        return !parameter.HasReferenceTypeConstraint && parameter.ConstraintTypes.All(constraint =>
            Substitute(constraint) is not { } required || compilation.HasImplicitConversion(candidate, required));

        // Returns null if the constraint depends on another type parameter.
        ITypeSymbol? Substitute(ITypeSymbol type)
        {
            if (SymbolEqualityComparer.Default.Equals(type, parameter))
            {
                return candidate;
            }

            if (type is not INamedTypeSymbol named)
            {
                return null;
            }

            if (!named.IsGenericType)
            {
                return named;
            }

            if (named.ContainingType is { IsGenericType: true })
            {
                return null;
            }

            var arguments = new ITypeSymbol[named.TypeArguments.Length];
            for (var i = 0; i < arguments.Length; i++)
            {
                if (Substitute(named.TypeArguments[i]) is not { } argument)
                {
                    return null;
                }

                arguments[i] = argument;
            }

            return named.OriginalDefinition.Construct(arguments);
        }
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

    /// <summary>
    /// Names the JSON converter to attach, or returns the reason for attaching none.
    /// </summary>
    private static EquatableDiagnostic? SetJsonConverter(
        ValueTypeSpec spec,
        JsonForm jsonForm,
        INamedTypeSymbol valueType,
        ITypeSymbol containedType,
        bool supportsUtf8,
        ParentClass? parent,
        Location location,
        Compilation compilation)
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
            return EquatableDiagnostic.Create(Diagnostics.UnsupportedJsonForm, location, compilation, valueType.Name, problem);
        }

        // System.Text.Json allows one JsonConverterAttribute per type, counting derived attributes.
        if (HasAttribute(valueType, TypeNames.JsonConverterAttributeFullName))
        {
            var displayName = jsonForm == JsonForm.Number
                ? $"{converter}<{valueType.Name}>"
                : $"{converter}<{valueType.Name}, {containedName}>";
            return EquatableDiagnostic.Create(Diagnostics.DeclaredJsonConverter, location, compilation, valueType.Name, displayName);
        }

        spec.JsonConverterTypeName = $"{Namespaces.ValuesJson}.{converter}<{typeArguments}>";
        return null;
    }

    // Includes attributes that derive from the named one.
    private static bool HasAttribute(INamedTypeSymbol type, string attributeFullName)
    {
        foreach (var attribute in type.GetAttributes())
        {
            for (var attributeClass = attribute.AttributeClass; attributeClass is not null; attributeClass = attributeClass.BaseType)
            {
                if (attributeClass.ToDisplayString() == attributeFullName)
                {
                    return true;
                }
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
            if (parent.Declaration.IndexOf('<') >= 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Names the generated file of a type: its metadata name, to read, then a digest, to make the name unique.
    /// </summary>
    internal static string GetSourceHintName(INamedTypeSymbol symbol, ParentClass? parent)
    {
        var name = TypeFormat.GetMetadataName(symbol);

        // While code is being edited, a class and a struct can share a name, and each can contain a type of the same
        // name. The declarations tell them apart. If two files had one name, the generator would fail and lose them all.
        var identity = new StringBuilder(name);
        for (; parent is not null; parent = parent.Child)
        {
            _ = identity.Append('\n').Append(parent.Declaration);
        }

        var hint = new StringBuilder(name.Length + 70);

        foreach (var character in name)
        {
            _ = hint.Append(character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9'
                or '.' or '+' or '`' or '_' ? character : '_');
        }

        return hint.Append('_').Append(HintDigest.Compute(identity.ToString())).Append(".g.cs").ToString();
    }

    private static bool IsUnsigned(ITypeSymbol type)
    {
        return type.SpecialType is SpecialType.System_Byte or SpecialType.System_UInt16 or SpecialType.System_UInt32
            or SpecialType.System_UInt64 or SpecialType.System_UIntPtr or SpecialType.System_Char
            || type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) is "global::System.UInt128";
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

    /// <summary>
    /// Writes a documentation reference to a type. A <c>cref</c> cannot name a constructed generic type.
    /// </summary>
    internal static string GetTypeReference(string typeName)
    {
        return typeName.IndexOf('<') < 0
            ? $"<see cref=\"{typeName}\"/>"
            : $"<c>{typeName.Replace("global::", string.Empty).Replace("<", "&lt;").Replace(">", "&gt;")}</c>";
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
            child = new ParentClass(TypeFormat.GetPartialDeclaration(parent), child);
        }

        return child;
    }
}
