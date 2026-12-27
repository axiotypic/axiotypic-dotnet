// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Axiotypic.Globalization;
using Axiotypic.Globalization.OpenApi;
using Axiotypic.Globalization.Text.Json;
using Axiotypic.Notifications;
using Axiotypic.Notifications.OpenApi;
using Axiotypic.Values;
using Axiotypic.Values.OpenApi;
using Axiotypic.Values.Text.Json.Serialization;
using Axiotypic.Values.Units;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi.Tests;

public sealed class FamilySchemaTests
{
    [Fact]
    public async Task Values_can_be_used_without_money_or_notifications()
    {
        var document = await OpenApiDocuments.CreateAsync<Model>(options => options.AddValuesSchemas()).ConfigureAwait(true);

        Assert.Equal("tag", Schema(document, "tag")["format"]?.GetValue<string>());
        Assert.Null(Schema(document, "price")["properties"]);
        Assert.Null(Schema(document, "code")["pattern"]);
    }

    [Fact]
    public async Task Notifications_can_be_used_without_values_or_money()
    {
        var document = await OpenApiDocuments.CreateAsync<Model>(options => options.AddNotificationSchemas()).ConfigureAwait(true);

        Assert.Equal("diagnostic-code", Schema(document, "code")["format"]?.GetValue<string>());
        Assert.NotNull(Schema(document, "level")["enum"]);
        Assert.Null(Schema(document, "tag")["format"]);
        Assert.Null(Schema(document, "price")["properties"]);
    }

    [Fact]
    public async Task Globalization_describes_its_codes_and_money_without_registering_other_families()
    {
        var document = await OpenApiDocuments.CreateAsync<Model>(options => options.AddGlobalizationSchemas()).ConfigureAwait(true);
        var all = await OpenApiDocuments.CreateAsync<Model>(options => options.AddValueTypeSchemas()).ConfigureAwait(true);

        Assert.Null(Schema(document, "tag")["format"]);
        Assert.Null(Schema(document, "code")["pattern"]);
        foreach (var property in new[] { "language", "languageCode", "country", "country3", "currency", "price", "priceText" })
        {
            var schema = Schema(document, property);
            Assert.NotNull(schema["type"]);
            Assert.True(JsonNode.DeepEquals(Schema(all, property), schema), property);
        }
    }

    [Fact]
    public async Task Families_compose_in_any_order_and_apply_each_description_once()
    {
        var all = await OpenApiDocuments.CreateAsync<Model>(options => options.AddValueTypeSchemas()).ConfigureAwait(true);
        var selected = await OpenApiDocuments.CreateAsync<Model>(options => options
            .AddNotificationSchemas()
            .AddGlobalizationSchemas()
            .AddValuesSchemas()
            .AddValueTypeSchemas()).ConfigureAwait(true);

        Assert.True(JsonNode.DeepEquals(all["components"], selected["components"]));
        Assert.Equal(
            "Represents a mass quantity, stored internally in grams. An amount in grams followed by the unit abbreviation.",
            Schema(selected, "mass")["description"]?.GetValue<string>());
    }

    [Fact]
    public async Task Registering_another_family_keeps_explicit_mappings_in_this_document_only()
    {
        var document = await OpenApiDocuments.CreateAsync<Model>(options => options
            .AddNotificationSchemas(schemas => schemas
                .MapType<Tag>(() => new() { Type = JsonSchemaType.String, Format = "label" })
                .MapConverter(typeof(JsonUtf8SpanSerializableValueConverter<,>), () => new() { Type = JsonSchemaType.String, Format = "custom" }))
            .AddGlobalizationSchemas()
            .AddValuesSchemas()).ConfigureAwait(true);

        Assert.Equal("label", Schema(document, "tag")["format"]?.GetValue<string>());
        Assert.Equal("custom", Schema(document, "country")["format"]?.GetValue<string>());

        var other = await OpenApiDocuments.CreateAsync<Model>(options => options.AddValueTypeSchemas()).ConfigureAwait(true);
        Assert.Equal("tag", Schema(other, "tag")["format"]?.GetValue<string>());
        Assert.Equal("country-code", Schema(other, "country")["format"]?.GetValue<string>());
    }

    private static JsonNode Schema(JsonNode document, string property)
    {
        return document.Resolve(document.GetProperty<Model>(property));
    }

    private sealed record Model(
        Tag Tag,
        Mass Mass,
        LanguageTag Language,
        LanguageCode2 LanguageCode,
        CountryCode Country,
        CountryCode3 Country3,
        CurrencyCode Currency,
        Money Price,
        [property: JsonConverter(typeof(JsonStringMoneyConverter))] Money PriceText,
        DiagnosticCode Code,
        NotificationLevel Level);
}
