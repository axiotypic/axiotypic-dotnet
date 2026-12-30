// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Globalization.Text.Json;
using Axiotypic.OpenApi;
using Axiotypic.Values.Text.Json.Serialization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Axiotypic.Globalization.OpenApi;

/// <summary>
/// Adds ASP.NET Core OpenAPI schemas for language tags, ISO codes and money.
/// </summary>
public static class GlobalizationOpenApiExtensions
{
    /// <summary>
    /// Describes language tags, ISO codes and money as the application writes them in JSON.
    /// </summary>
    /// <remarks>
    /// Set <see cref="OpenApiOptions.CreateSchemaReferenceId"/> before registering the first family.
    /// All families in a document share the same mappings.
    /// </remarks>
    /// <param name="options">The options of the document.</param>
    /// <param name="configure">Adds or replaces schemas after the defaults are registered.</param>
    /// <returns>The same document options.</returns>
    public static OpenApiOptions AddGlobalizationSchemas(
        this OpenApiOptions options,
        Action<ValueTypeSchemaOptions>? configure = null)
    {
        var schemas = ValueTypeSchemaOptions.GetOrCreate(options);
        schemas.AddType<LanguageTag>(CreateLanguageTag);
        schemas.AddType<CurrencyCode>(CreateCurrencyCode);
        schemas.AddConverter(typeof(JsonStringCountryCodeConverter), static _ => CreateCountryCode());
        schemas.AddConverter(typeof(JsonObjectMoneyConverter), static _ => CreateMoney());

        // These converters also work without the general mappings from Axiotypic.Values.OpenApi.
        schemas.AddConverterFallback<JsonUtf8SpanSerializableValueConverter<LanguageTag, AsciiString>>(CreateLanguageTag);
        schemas.AddConverterFallback<JsonUtf8SpanSerializableValueConverter<CurrencyCode, AsciiChar3>>(CreateCurrencyCode);
        schemas.AddConverterFallback<JsonUtf8SpanSerializableValueConverter<CountryCode, AsciiChar2>>(CreateCountryCode);
        schemas.AddConverterFallback<JsonUtf8SpanSerializableValueConverter<CountryCode3, AsciiChar3>>(
            static () => new() { Type = JsonSchemaType.String, Format = "country-code3", MaxLength = CountryCode3.MaxSerializedCharLength });
        schemas.AddConverterFallback<JsonUtf8SpanSerializableValueConverter<LanguageCode2, AsciiChar2>>(
            static () => new() { Type = JsonSchemaType.String, Format = "language-code2", MaxLength = LanguageCode2.MaxSerializedCharLength });
        schemas.AddConverterFallback<JsonStringMoneyConverter>(static () => new() { Type = JsonSchemaType.String, Format = "money" });

        configure?.Invoke(schemas);
        return options;
    }

    private static OpenApiSchema CreateLanguageTag()
    {
        return new()
        {
            Type = JsonSchemaType.String,
            Format = "bcp47",
            MaxLength = LanguageTag.MaxSerializedCharLength,
            Examples = ["en-GB"],
        };
    }

    private static OpenApiSchema CreateCountryCode()
    {
        return new() { Type = JsonSchemaType.String, Format = "country-code", MaxLength = CountryCode.MaxSerializedCharLength };
    }

    private static OpenApiSchema CreateCurrencyCode()
    {
        return new()
        {
            Type = JsonSchemaType.String,
            Format = "iso4217",
            Examples = ["GBP"],
            MinLength = CurrencyCode.Length,
            MaxLength = CurrencyCode.Length,
        };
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
                ["amount"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Examples = ["1234.56"],
                    Description = "The amount as a decimal string, with '.' as the decimal separator and no thousands separators or currency symbol.",
                },
                ["currency"] = currency,
            },
            Required = new HashSet<string> { "amount", "currency" },
        };
    }
}
