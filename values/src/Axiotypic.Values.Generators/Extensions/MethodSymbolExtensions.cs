// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Generators.Model;
using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators.Extensions;

/// <summary>
/// Recognizes the members a value type can declare for itself. Matching uses resolved types, so aliases,
/// qualified names and nullable annotations make no difference, as they make none to a C# signature.
/// </summary>
internal static class MethodSymbolExtensions
{
    /// <summary>
    /// Gets the member name, ignoring explicit implementations outside the value's own contracts.
    /// </summary>
    public static string? GetMemberName(this IMethodSymbol method)
    {
        if (method.ExplicitInterfaceImplementations.IsEmpty)
        {
            return method.Name;
        }

        var implemented = method.ExplicitInterfaceImplementations[0];
        var contract = implemented.ContainingType;
        if (!contract.IsInSystemNamespace())
        {
            return null;
        }

        // For example, IEquatable<object>.Equals does not override object.Equals, and
        // IParsable<int>.Parse has the same parameters as the value's own parser.
        return contract.MetadataName switch
        {
            "IFormattable" or "ISpanFormattable" or "IUtf8SpanFormattable" => implemented.Name,
            "IEquatable`1" or "IComparable`1" or "IParsable`1" or "ISpanParsable`1" or "IUtf8SpanParsable`1"
                when SymbolEqualityComparer.Default.Equals(contract.TypeArguments[0], method.ContainingType) => implemented.Name,
            _ => null,
        };
    }

    // string GetString(string s)
    public static bool IsGetStringMethod(this IMethodSymbol method)
    {
        return method.ReturnType.SpecialType == SpecialType.System_String
            && method.HasParameters(1) && method.Parameters[0].IsString();
    }

    // string GetString(ReadOnlySpan<char> s)
    public static bool IsGetStringSpanMethod(this IMethodSymbol method)
    {
        return method.ReturnType.SpecialType == SpecialType.System_String
            && method.HasParameters(1) && method.Parameters[0].IsSpan("ReadOnlySpan", SpecialType.System_Char);
    }

    // bool Equals(TSelf other) and int CompareTo(TSelf other)
    public static bool TakesOnlySelf(this IMethodSymbol method)
    {
        return method.HasParameters(1) && method.Parameters[0].IsSelf(RefKind.None, method);
    }

    // bool Equals(object? obj)
    public static bool TakesOnlyObject(this IMethodSymbol method)
    {
        return method.HasParameters(1) && method.Parameters[0].Is(SpecialType.System_Object);
    }

    // int GetHashCode() and string ToString()
    public static bool TakesNothing(this IMethodSymbol method)
    {
        return method.HasParameters(0);
    }

    // string ToString(string? format, IFormatProvider? provider) and TSelf Parse(string s, IFormatProvider? provider)
    public static bool TakesStringAndProvider(this IMethodSymbol method)
    {
        return method.HasParameters(2)
            && method.Parameters[0].IsString()
            && method.Parameters[1].IsFormatProvider();
    }

    // TSelf Parse(ReadOnlySpan<TElement> s, IFormatProvider? provider)
    public static bool IsSpanParseMethod(this IMethodSymbol method, SpecialType elementType)
    {
        return method.HasParameters(2)
            && method.Parameters[0].IsSpan("ReadOnlySpan", elementType)
            && method.Parameters[1].IsFormatProvider();
    }

    // bool TryParse(string? s, IFormatProvider? provider, out TSelf result)
    public static bool IsStringTryParseMethod(this IMethodSymbol method)
    {
        return method.HasParameters(3)
            && method.Parameters[0].IsString()
            && method.Parameters[1].IsFormatProvider()
            && method.Parameters[2].IsSelf(RefKind.Out, method);
    }

    // bool TryParse(ReadOnlySpan<TElement> s, IFormatProvider? provider, out TSelf result)
    public static bool IsSpanTryParseMethod(this IMethodSymbol method, SpecialType elementType)
    {
        return method.HasParameters(3)
            && method.Parameters[0].IsSpan("ReadOnlySpan", elementType)
            && method.Parameters[1].IsFormatProvider()
            && method.Parameters[2].IsSelf(RefKind.Out, method);
    }

    // bool TryFormat(Span<TElement> destination, out int written, ReadOnlySpan<char> format, IFormatProvider? provider)
    public static bool IsTryFormatMethod(this IMethodSymbol method, SpecialType elementType)
    {
        return method.HasParameters(4)
            && method.Parameters[0].IsSpan("Span", elementType)
            && method.Parameters[1].Is(SpecialType.System_Int32, RefKind.Out)
            && method.Parameters[2].IsSpan("ReadOnlySpan", SpecialType.System_Char)
            && method.Parameters[3].IsFormatProvider();
    }

    /// <summary>
    /// Determines which generated overload without a format or provider must not be declared beside this method.
    /// </summary>
    /// <remarks>
    /// C# does not allow two methods that differ only in return type, in static or instance, or in ref or out. A parser
    /// that takes a span and only optional parameters keeps the calls that pass one argument.
    /// </remarks>
    public static ShortOverloads GetShortOverload(this IMethodSymbol method)
    {
        switch (method.Name)
        {
            case TargetNames.ParseMethodName when method.HasParameters(1) && method.Parameters[0].IsString():
                return ShortOverloads.ParseString;

            case TargetNames.ParseMethodName when method.AcceptsOnlyCharSpan():
                return ShortOverloads.ParseSpan;

            case TargetNames.TryParseMethodName when method.HasParameters(2)
                && method.Parameters[1].RefKind != RefKind.None
                && SymbolEqualityComparer.Default.Equals(method.Parameters[1].Type, method.ContainingType):
                return method.Parameters[0].IsString() ? ShortOverloads.TryParseString
                    : method.Parameters[0].IsSpan("ReadOnlySpan", SpecialType.System_Char) ? ShortOverloads.TryParseSpan
                    : ShortOverloads.None;

            case TargetNames.TryFormatMethodName when method.HasParameters(2)
                && method.Parameters[0].IsSpan("Span", SpecialType.System_Char)
                && method.Parameters[1].RefKind != RefKind.None
                && method.Parameters[1].Type.SpecialType == SpecialType.System_Int32:
                return ShortOverloads.TryFormat;

            default:
                return ShortOverloads.None;
        }
    }

    // True if C# accepts a call that passes one ReadOnlySpan<char>, including one that it infers as ReadOnlySpan<T>.
    private static bool AcceptsOnlyCharSpan(this IMethodSymbol method)
    {
        return method.Parameters.Length > 0
            && method.Parameters[0] is { RefKind: not (RefKind.Ref or RefKind.Out), Type: INamedTypeSymbol { Name: "ReadOnlySpan", Arity: 1 } span }
            && span.IsInSystemNamespace()
            && (method.Arity == 0
                ? span.TypeArguments[0].SpecialType == SpecialType.System_Char
                : method.Arity == 1 && SymbolEqualityComparer.Default.Equals(span.TypeArguments[0], method.TypeParameters[0]))
            && method.Parameters.Skip(1).All(static parameter => parameter.IsOptional || parameter.IsParams);
    }

    private static bool HasParameters(this IMethodSymbol method, int count)
    {
        return method.Arity == 0 && method.Parameters.Length == count;
    }

    private static bool Is(this IParameterSymbol parameter, SpecialType type, RefKind refKind = RefKind.None)
    {
        return parameter.RefKind == refKind && parameter.Type.SpecialType == type;
    }

    private static bool IsString(this IParameterSymbol parameter)
    {
        return parameter.Is(SpecialType.System_String);
    }

    private static bool IsSelf(this IParameterSymbol parameter, RefKind refKind, IMethodSymbol method)
    {
        return parameter.RefKind == refKind
            && SymbolEqualityComparer.Default.Equals(parameter.Type, method.ContainingType);
    }

    private static bool IsFormatProvider(this IParameterSymbol parameter)
    {
        return parameter.RefKind == RefKind.None
            && parameter.Type is INamedTypeSymbol { Name: "IFormatProvider", Arity: 0 } type
            && type.IsInSystemNamespace();
    }

    private static bool IsSpan(this IParameterSymbol parameter, string name, SpecialType elementType)
    {
        return parameter.RefKind == RefKind.None
            && parameter.Type is INamedTypeSymbol { Arity: 1 } type
            && type.Name == name
            && type.TypeArguments[0].SpecialType == elementType
            && type.IsInSystemNamespace();
    }

    internal static bool IsInSystemNamespace(this INamedTypeSymbol type)
    {
        return type.ContainingType is null
            && type.ContainingNamespace is { Name: "System", ContainingNamespace.IsGlobalNamespace: true };
    }
}
