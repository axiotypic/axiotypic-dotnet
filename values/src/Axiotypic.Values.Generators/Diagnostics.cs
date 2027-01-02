// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators;

internal static class Diagnostics
{
    internal static readonly DiagnosticDescriptor MultipleMarkers = new(
        "AXVG0001", "Multiple value marker attributes",
        "Value type '{0}' must have exactly one value marker attribute",
        "Axiotypic.Values", DiagnosticSeverity.Error, isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor MissingValueInterface = new(
        "AXVG0002", "Missing value interface",
        "Value type '{0}' must implement {1}<{0}, T> for its underlying type T",
        "Axiotypic.Values", DiagnosticSeverity.Error, isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor UnsupportedJsonForm = new(
        "AXVG0003", "JSON converter cannot be generated",
        "The generator cannot attach a JSON converter to value type '{0}': {1}",
        "Axiotypic.Values", DiagnosticSeverity.Error, isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor DeclaredJsonConverter = new(
        "AXVG0004", "JSON converter declared by hand",
        "Value type '{0}' declares its own [JsonConverter], so the generator does not attach {1}. Remove the attribute or the Json setting.",
        "Axiotypic.Values", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor JsonSourceGenerationCannotSeeConverter = new(
        "AXVG0005", "Generated JSON converter is invisible to System.Text.Json source generation",
        "System.Text.Json source generation in this project cannot see the [JsonConverter] that the value generator attaches to '{0}'. Declare the attribute by hand if a JsonSerializerContext here serializes the type.",
        "Axiotypic.Values", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor UnsupportedEfCoreValueConverter = new(
        "AXVG0006", "EF Core value converter cannot be generated",
        "The generator cannot generate EF Core value converter '{0}': {1}",
        "Axiotypic.Values", DiagnosticSeverity.Error, isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor UnsupportedValueType = new(
        "AXVG0007", "Value type cannot be generated",
        "The generator cannot complete value type '{0}': {1}",
        "Axiotypic.Values", DiagnosticSeverity.Error, isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor UnsupportedNegation = new(
        "AXVG0008", "Unsigned value cannot be negated",
        "The underlying type of '{0}' is unsigned, so its generated unary minus throws for every value except zero. Remove INegatableValue<{0}>.",
        "Axiotypic.Values", DiagnosticSeverity.Error, isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor EqualityWithoutHashCode = new(
        "AXVG0009", "Custom equality without a matching hash code",
        "Value type '{0}' declares its own Equals but does not override GetHashCode(). Its hash code then covers the whole underlying value, so equal values can have different hash codes. Override GetHashCode() to hash only what Equals compares.",
        "Axiotypic.Values", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor DefaultTextLosesData = new(
        "AXVG0010", "Default text loses part of the value",
        "Value type '{0}' must {1}",
        "Axiotypic.Values", DiagnosticSeverity.Error, isEnabledByDefault: true);
}
