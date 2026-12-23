// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Axiotypic.Globalization;
using Axiotypic.Globalization.Text.Json;
using Axiotypic.Notifications;
using Axiotypic.Notifications.Text.Json.Serialization;
using Axiotypic.Values;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Text.Json.Serialization;
using Axiotypic.Values.Text.Json.Serialization;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi;

/// <summary>
/// The schemas of this repository's types and JSON converters.
/// </summary>
internal static class ValueTypeSchemas
{
    internal const string TrimmingJustification =
        "The type is part of the application's JSON contracts, whose metadata the serializer also needs.";

    private static readonly string[] s_notificationLevels = ["trace", "debug", "information", "warning", "error", "critical"];

    /// <summary>
    /// The types with a well-known format.
    /// </summary>
    public static Dictionary<Type, Func<OpenApiSchema>> CreateTypes()
    {
        return new()
        {
            [typeof(Identifier)] = () => Text("identifier", example: "cat_YTRBuEVPtNac6vF"),
            [typeof(Tag)] = () => Text("tag", example: "writing-card"),
            [typeof(LanguageTag)] = () => Text("bcp47", example: "en-GB"),
            [typeof(CurrencyCode)] = CreateCurrencyCode,
        };
    }

    /// <summary>
    /// The converters whose output is known. A schema can depend on the type of the value that is written.
    /// </summary>
    public static Dictionary<Type, Func<Type, OpenApiSchema>> CreateConverters()
    {
        return new()
        {
            [typeof(JsonUtf8SpanSerializableValueConverter<,>)] = CreateBoundedText,
            [typeof(JsonSpanSerializableValueConverter<,>)] = CreateBoundedText,
            // Each value says how long it is, which can be longer than its type's usual maximum.
            [typeof(CharWritingJsonConverter<>)] = CreateText,
            [typeof(ByteWritingJsonConverter<>)] = CreateText,
            // These always write within their type's maximum.
            [typeof(JsonStringAsciiCharNConverter<>)] = CreateBoundedText,
            [typeof(JsonStringCharNConverter<>)] = CreateBoundedText,
            [typeof(JsonStringCountryCodeConverter)] = CreateBoundedText,
            [typeof(JsonStringIdentifierConverter)] = CreateBoundedText,
            [typeof(JsonStringLabelConverter)] = CreateBoundedText,
            [typeof(JsonStringTagConverter)] = CreateBoundedText,
            [typeof(JsonObjectMoneyConverter)] = static _ => CreateMoney(),
            [typeof(JsonStringDiagnosticCodeConverter)] = static _ => Text(
                "diagnostic-code",
                example: "ABC123456",
                pattern: "^[A-Z]{3,4}[0-9]{6,8}$",
                minLength: DiagnosticCode.MinLength,
                maxLength: DiagnosticCode.MaxLength),
            // The framework lists an enum's values only for its own string converter. A test checks this list.
            [typeof(JsonStringNotificationLevelConverter)] = static _ => new()
            {
                Type = JsonSchemaType.String,
                Enum = [.. s_notificationLevels.Select(static level => JsonValue.Create(level))],
            },
            [typeof(JsonStringYearDateConverter)] = static _ => new()
            {
                Type = JsonSchemaType.Integer | JsonSchemaType.String,
                Description = "A full date is a yyyy-MM-dd string. A year alone is a number, except year 1, which is the string 0001. An empty value is an empty string or the legacy number 1.",
            },
            [typeof(JsonStringMassConverter)] = static _ => Text(
                "mass",
                example: "76.5g",
                description: "An amount in grams followed by the unit abbreviation."),
            [typeof(JsonStringLengthConverter)] = static _ => Text(
                "length",
                example: "12.5 mm",
                description: "An amount in millimeters followed by the unit abbreviation."),
            [typeof(JsonStringVolumeConverter)] = static _ => Text(
                "volume",
                example: "2 L",
                description: "An amount followed by the unit abbreviation. A volume without units is an empty string."),
            [typeof(JsonStringBinaryValueBase64Converter)] = static _ => Text("byte", description: "Base64-encoded binary data."),
            [typeof(JsonStringBinaryValueHexConverter)] = static _ => Text("hex", description: "Hexadecimal-encoded binary data."),
            // Integers of 32 bits or fewer are int32. A uint64 can exceed int64, and neither float nor double describes
            // the precision of a decimal, so those two have no format.
            [typeof(JsonSByteValueConverter<>)] = static _ => Number(JsonSchemaType.Integer, "int32"),
            [typeof(JsonByteValueConverter<>)] = static _ => Number(JsonSchemaType.Integer, "int32"),
            [typeof(JsonInt16ValueConverter<>)] = static _ => Number(JsonSchemaType.Integer, "int32"),
            [typeof(JsonUInt16ValueConverter<>)] = static _ => Number(JsonSchemaType.Integer, "int32"),
            [typeof(JsonInt32ValueConverter<>)] = static _ => Number(JsonSchemaType.Integer, "int32"),
            [typeof(JsonUInt32ValueConverter<>)] = static _ => Number(JsonSchemaType.Integer, "int64"),
            [typeof(JsonInt64ValueConverter<>)] = static _ => Number(JsonSchemaType.Integer, "int64"),
            [typeof(JsonUInt64ValueConverter<>)] = static _ => Number(JsonSchemaType.Integer, null),
            [typeof(JsonSingleValueConverter<>)] = static _ => Number(JsonSchemaType.Number, "float"),
            [typeof(JsonDoubleValueConverter<>)] = static _ => Number(JsonSchemaType.Number, "double"),
            [typeof(JsonDecimalValueConverter<>)] = static _ => Number(JsonSchemaType.Number, null),
        };
    }

    /// <summary>
    /// Creates the schema of a value that is written as a string, with a format named after its type.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2067:UnrecognizedReflectionPattern", Justification = TrimmingJustification)]
    public static OpenApiSchema CreateText(Type valueType)
    {
        // JSON Schema counts Unicode code points, which are as many as the code units only for ASCII.
        return Text(
            CreateFormatName(valueType.Name),
            minLength: IsAsciiValue(valueType) ? GetStaticInt32(valueType, "MinLength") : null);
    }

    /// <summary>
    /// Creates the schema of a value that is written as a string no longer than its type's maximum.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2067:UnrecognizedReflectionPattern", Justification = TrimmingJustification)]
    private static OpenApiSchema CreateBoundedText(Type valueType)
    {
        // A value never has more code points than UTF-16 or UTF-8 code units, so either maximum is safe.
        var schema = CreateText(valueType);
        schema.MaxLength = GetStaticInt32(valueType, nameof(ISpanSerializable<>.MaxSerializedCharLength))
            ?? GetStaticInt32(valueType, nameof(IUtf8SpanSerializable<>.MaxSerializedByteLength));
        return schema;
    }

    /// <summary>
    /// Writes a type name in lowercase with hyphens. For example, <c>UriAsciiPath</c> becomes <c>uri-ascii-path</c>,
    /// and <c>XMLPath`1</c> becomes <c>xml-path</c>.
    /// </summary>
    private static string CreateFormatName(string typeName)
    {
        var arity = typeName.IndexOf('`', StringComparison.Ordinal);
        var name = arity < 0 ? typeName : typeName[..arity];
        var builder = new StringBuilder(name.Length + 4);

        for (var i = 0; i < name.Length; i++)
        {
            // A word starts at a capital after a small letter or digit, or at the last capital of an acronym.
            if (i > 0
                && char.IsUpper(name[i])
                && (!char.IsUpper(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                _ = builder.Append('-');
            }

            _ = builder.Append(char.ToLowerInvariant(name[i]));
        }

        return builder.ToString();
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = TrimmingJustification)]
    private static bool IsAsciiValue(Type type)
    {
        return Array.Exists(type.GetInterfaces(), static implemented =>
            implemented.IsGenericType
            && implemented.GetGenericTypeDefinition() == typeof(IValue<,>)
            && implemented.GetGenericArguments()[1] == typeof(AsciiString));
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = TrimmingJustification)]
    private static int? GetStaticInt32(Type type, string memberName)
    {
        return (type.GetProperty(memberName, BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
            ?? type.GetField(memberName, BindingFlags.Public | BindingFlags.Static)?.GetValue(null)) as int?;
    }

    private static OpenApiSchema CreateCurrencyCode()
    {
        return Text("iso4217", example: "GBP", minLength: CurrencyCode.Length, maxLength: CurrencyCode.Length);
    }

    private static OpenApiSchema CreateMoney()
    {
        // The default value is written as {"amount":"0","currency":""}.
        var currency = CreateCurrencyCode();
        currency.MinLength = null;
        currency.Pattern = "^([A-Z]{3})?$";
        currency.Description = "The ISO 4217 currency code. It is empty only for an unset value, whose amount is 0.";

        return new()
        {
            Type = JsonSchemaType.Object,
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["amount"] = Text(
                    format: null,
                    example: "1234.56",
                    description: "The amount as a decimal string, with '.' as the decimal separator and no thousands separators or currency symbol."),
                ["currency"] = currency,
            },
            Required = new HashSet<string> { "amount", "currency" },
        };
    }

    private static OpenApiSchema Text(
        string? format,
        string? example = null,
        string? pattern = null,
        int? minLength = null,
        int? maxLength = null,
        string? description = null)
    {
        return new()
        {
            Type = JsonSchemaType.String,
            Format = format,
            Examples = example is null ? null : [JsonValue.Create(example)],
            Pattern = pattern,
            MinLength = minLength,
            MaxLength = maxLength,
            Description = description,
        };
    }

    private static OpenApiSchema Number(JsonSchemaType type, string? format)
    {
        return new() { Type = type, Format = format };
    }
}
