// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Axiotypic.Globalization;
using Axiotypic.Globalization.Text.Json;
using Axiotypic.Language.Annotations;
using Axiotypic.Notifications;
using Axiotypic.Values;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Text.Json.Serialization;
using Axiotypic.Values.TestValues;
using Axiotypic.Values.Units;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi.Tests;

public sealed class ValueTypeSchemaTests
{
    private static readonly Lazy<Task<JsonNode>> s_document =
        new(() => OpenApiDocuments.CreateAsync<Model>(options => options.AddValueTypeSchemas()));

    [Theory]
    [InlineData("identifier", """{"type":"string","format":"identifier","examples":["cat_YTRBuEVPtNac6vF"]}""")]
    [InlineData("tag", """{"type":"string","format":"tag","examples":["writing-card"]}""")]
    [InlineData("languageTag", """{"type":"string","format":"bcp47","examples":["en-GB"]}""")]
    [InlineData("currency", """{"maxLength":3,"minLength":3,"type":"string","format":"iso4217","examples":["GBP"]}""")]
    [InlineData("country", """{"maxLength":2,"type":"string","format":"country-code"}""")]
    [InlineData("path", """{"maxLength":1024,"type":"string","format":"uri-ascii-path"}""")]
    [InlineData("email", """{"type":"string","format":"email-address"}""")]
    [InlineData("code", """{"maxLength":12,"minLength":9,"pattern":"^[A-Z]{3,4}[0-9]{6,8}$","type":"string","format":"diagnostic-code","examples":["ABC123456"]}""")]
    [InlineData("level", """{"enum":["trace","debug","information","warning","error","critical"],"type":"string"}""")]
    [InlineData("light", """{"enum":["red","amber","green"],"type":"string","format":"traffic-light"}""")]
    [InlineData("count", """{"type":"integer","format":"int32"}""")]
    [InlineData("mass", """{"type":"string","format":"mass","examples":["76.5g"]}""")]
    [InlineData("binary", """{"type":"string","format":"byte"}""")]
    [InlineData("hex", """{"type":"string","format":"hex"}""")]
    [InlineData("moneyText", """{"type":"string","format":"money"}""")]
    [InlineData("tags", """{"type":"array","items":{"type":"string","format":"tag","examples":["writing-card"]}}""")]
    [InlineData("features", """{"type":"array","items":{"maxLength":99,"type":"string","format":"word-feature"}}""")]
    public async Task Value_is_published_as_the_json_it_is_written_as(string property, string expected)
    {
        var document = await s_document.Value.ConfigureAwait(true);

        AssertSchema(expected, document.Resolve(document.GetProperty<Model>(property)));
    }

    [Fact]
    public async Task Description_says_what_is_written_after_what_the_value_is()
    {
        var document = await s_document.Value.ConfigureAwait(true);

        Assert.Equal(
            "Represents a mass quantity, stored internally in grams. An amount in grams followed by the unit abbreviation.",
            document.Resolve(document.GetProperty<Model>("mass"))["description"]?.GetValue<string>());
    }

    [Fact]
    public async Task Property_with_a_converter_of_its_own_does_not_use_the_shared_component()
    {
        var document = await s_document.Value.ConfigureAwait(true);
        var hex = document.GetProperty<Model>("hex");

        Assert.Equal("hex", hex["format"]?.GetValue<string>());
        Assert.Equal("A checksum. Hexadecimal-encoded binary data.", hex["description"]?.GetValue<string>());
        AssertSchema("""{"type":["null","string"],"format":"hex"}""", document.GetProperty<Model>("optionalHex"));
        Assert.Equal("#/components/schemas/BinaryValue", document.GetProperty<Model>("binary")["$ref"]?.GetValue<string>());
        Assert.Equal("byte", document["components"]?["schemas"]?["BinaryValue"]?["format"]?.GetValue<string>());
    }

    [Fact]
    public async Task Money_is_published_with_its_members()
    {
        var document = await s_document.Value.ConfigureAwait(true);
        var schema = document.Resolve(document.GetProperty<Model>("money"));

        Assert.Equal("object", schema["type"]?.GetValue<string>());
        Assert.Equal(["amount", "currency"], Assert.IsType<JsonArray>(schema["required"]).Select(name => name?.GetValue<string>()).Order());
        Assert.Equal("string", schema["properties"]?["amount"]?["type"]?.GetValue<string>());
        Assert.Equal("iso4217", schema["properties"]?["currency"]?["format"]?.GetValue<string>());
    }

    [Fact]
    public async Task Year_date_can_be_a_number_or_a_string()
    {
        var document = await s_document.Value.ConfigureAwait(true);
        var types = Assert.IsType<JsonArray>(document.Resolve(document.GetProperty<Model>("date"))["type"]);

        Assert.Equal(["integer", "string"], types.Select(type => type?.GetValue<string>()).Order());
    }

    [Fact]
    public async Task Property_with_a_converter_that_writes_the_same_json_uses_the_shared_component()
    {
        var document = await s_document.Value.ConfigureAwait(true);

        Assert.Equal("#/components/schemas/CountryCode", document.GetProperty<Model>("origin")["$ref"]?.GetValue<string>());
    }

    [Fact]
    public async Task Converters_on_source_generated_properties_are_recognized()
    {
        var document = await OpenApiDocuments
            .CreateAsync<SourceGeneratedModel>(options => options.AddValueTypeSchemas(), SourceGeneratedContext.Default)
            .ConfigureAwait(true);

        AssertSchema("""{"type":"string","format":"hex"}""", document.GetProperty<SourceGeneratedModel>("hex"));
        AssertSchema("""{"type":["null","string"],"format":"hex"}""", document.GetProperty<SourceGeneratedModel>("optionalHex"));
    }

    [Fact]
    public async Task Nullable_use_leaves_the_shared_component_non_nullable()
    {
        var document = await s_document.Value.ConfigureAwait(true);
        var choices = Assert.IsType<JsonArray>(document.GetProperty<Model>("optionalTag")["oneOf"]);

        Assert.Contains(choices, choice => choice?["type"]?.GetValue<string>() == "null");
        Assert.Contains(choices, choice => choice?["$ref"]?.GetValue<string>() == "#/components/schemas/Tag");
        Assert.Equal("string", document["components"]?["schemas"]?["Tag"]?["type"]?.GetValue<string>());
    }

    [Fact]
    public async Task Nullable_value_written_in_place_is_nullable()
    {
        var document = await OpenApiDocuments.CreateAsync<Model>(options =>
        {
            options.CreateSchemaReferenceId = typeInfo =>
                typeInfo.Type == typeof(Model) ? nameof(Model) : null;
            options.AddValueTypeSchemas();
        }).ConfigureAwait(true);

        AssertJson("""["null","string"]""", document.GetProperty<Model>("optionalTag")["type"]);
        Assert.Equal("string", document.GetProperty<Model>("tag")["type"]?.GetValue<string>());
    }

    [Fact]
    public async Task Collection_with_a_converter_is_written_in_place()
    {
        var document = await s_document.Value.ConfigureAwait(true);

        Assert.Null(document.GetProperty<Model>("features")["$ref"]);
        Assert.Null(document["components"]?["schemas"]?[nameof(ReadOnlyWordFeatureValueCollection)]);
    }

    [Fact]
    public async Task Enumerated_values_are_the_ones_the_serializer_writes()
    {
        var document = await s_document.Value.ConfigureAwait(true);
        var schema = document.Resolve(document.GetProperty<Model>("level"));

        Assert.Equal(
            Enum.GetValues<NotificationLevel>().Select(level => JsonSerializer.SerializeToNode(level)?.GetValue<string>()),
            Assert.IsType<JsonArray>(schema["enum"]).Select(level => level?.GetValue<string>()));
    }

    [Fact]
    public async Task Annotations_are_kept_while_they_describe_the_written_type()
    {
        var document = await OpenApiDocuments.CreateAsync<AnnotatedModel>(options =>
        {
            options.CreateSchemaReferenceId = typeInfo =>
                typeInfo.Type == typeof(AnnotatedModel) ? nameof(AnnotatedModel) : null;
            options.AddValueTypeSchemas(schemas => schemas.MapConverter(typeof(TicksConverter), CreateTicks));
        }).ConfigureAwait(true);

        var tag = document.GetProperty<AnnotatedModel>("tag");
        Assert.Equal(20, tag["maxLength"]?.GetValue<int>());

        // The limit is for a string, but the value is written as a number.
        AssertJson(
            """{"minimum":0,"type":"integer","description":"When it ends. A number of ticks.","format":"int64"}""",
            document.GetProperty<AnnotatedModel>("ends"));
        AssertJson(
            """{"type":["null","integer"],"description":"A number of ticks.","format":"int64","minimum":0}""",
            document.GetProperty<AnnotatedModel>("optionalEnds"));
    }

    [Fact]
    public async Task Mapped_type_replaces_the_built_in_schema()
    {
        var document = await OpenApiDocuments.CreateAsync<Model>(options => options.AddValueTypeSchemas(schemas => schemas
            .MapType<Tag>(() => new() { Type = JsonSchemaType.String, Format = "label", Examples = ["home"] }))).ConfigureAwait(true);

        AssertSchema(
            """{"type":"string","format":"label","examples":["home"]}""",
            document.Resolve(document.GetProperty<Model>("tag")));
        AssertSchema(
            """{"type":"string","format":"label","examples":["home"]}""",
            document.GetProperty<Model>("tags")["items"]);
    }

    [Fact]
    public async Task Mapped_type_is_not_used_where_its_converter_writes_another_type()
    {
        var document = await OpenApiDocuments.CreateAsync<Model>(options => options.AddValueTypeSchemas(schemas => schemas
            .MapType<UInt16Value>(() => new() { Type = JsonSchemaType.String }))).ConfigureAwait(true);

        Assert.Equal("integer", document.Resolve(document.GetProperty<Model>("count"))["type"]?.GetValue<string>());
    }

    [Fact]
    public async Task Mapped_schema_needs_a_type()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => OpenApiDocuments.CreateAsync<Model>(options =>
            options.AddValueTypeSchemas(schemas => schemas.MapType<Tag>(() => new() { Format = "label" })))).ConfigureAwait(true);
    }

    [Fact]
    public void Only_a_json_converter_can_be_mapped_as_one()
    {
        new OpenApiOptions().AddValueTypeSchemas(schemas =>
            Assert.Throws<ArgumentException>(() => schemas.MapConverter(typeof(string), CreateTicks)));
    }

    private static OpenApiSchema CreateTicks()
    {
        return new() { Type = JsonSchemaType.Integer, Format = "int64", Minimum = "0", Description = "A number of ticks." };
    }

    // The framework takes the start of a description from the type's documentation comments.
    private static void AssertSchema(string expected, JsonNode? actual)
    {
        var schema = actual?.DeepClone().AsObject();
        _ = schema?.Remove("description");
        AssertJson(expected, schema);
    }

    private static void AssertJson(string expected, JsonNode? actual)
    {
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), $"Expected {expected}\nActual   {actual?.ToJsonString()}");
    }

    private sealed record Model(
        Identifier Identifier,
        Tag Tag,
        Tag? OptionalTag,
        LanguageTag LanguageTag,
        CurrencyCode Currency,
        CountryCode Country,
        [property: JsonConverter(typeof(JsonStringCountryCodeConverter))] CountryCode Origin,
        UriAsciiPath Path,
        EmailAddress Email,
        DiagnosticCode Code,
        NotificationLevel Level,
        TrafficLight Light,
        UInt16Value Count,
        YearDate Date,
        Mass Mass,
        Money Money,
        [property: JsonConverter(typeof(JsonStringMoneyConverter))] Money MoneyText,
        BinaryValue Binary,
        [property: JsonConverter(typeof(JsonStringBinaryValueHexConverter)), Description("A checksum.")] BinaryValue Hex,
        [property: JsonConverter(typeof(JsonStringBinaryValueHexConverter))] BinaryValue? OptionalHex,
        IReadOnlyList<Tag> Tags,
        ReadOnlyWordFeatureValueCollection Features);

    private sealed record AnnotatedModel(
        [property: MaxLength(20)] Tag Tag,
        [property: MaxLength(30), Description("When it ends."), JsonConverter(typeof(TicksConverterFactory))] DateTimeOffset Ends,
        [property: JsonConverter(typeof(TicksConverterFactory))] DateTimeOffset? OptionalEnds);

    private sealed class TicksConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            return new(reader.GetInt64(), TimeSpan.Zero);
        }

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
        {
            writer.WriteNumberValue(value.UtcTicks);
        }
    }

    private sealed class TicksConverterFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert)
        {
            return typeToConvert == typeof(DateTimeOffset);
        }

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        {
            return new TicksConverter();
        }
    }
}

internal sealed record SourceGeneratedModel(
    [property: JsonConverter(typeof(JsonStringBinaryValueHexConverter))] BinaryValue Hex,
    [property: JsonConverter(typeof(JsonStringBinaryValueHexConverter))] BinaryValue? OptionalHex);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(SourceGeneratedModel))]
internal sealed partial class SourceGeneratedContext : JsonSerializerContext;
