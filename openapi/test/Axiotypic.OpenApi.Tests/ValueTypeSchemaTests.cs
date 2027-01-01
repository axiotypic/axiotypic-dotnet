// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Axiotypic.Globalization;
using Axiotypic.Globalization.Text.Json;
using Axiotypic.Language.Annotations;
using Axiotypic.Notifications;
using Axiotypic.Text.Json.Serialization;
using Axiotypic.Values;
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
    [InlineData("identifier", """{"maxLength":280,"type":"string","format":"identifier","examples":["cat_YTRBuEVPtNac6vF"]}""")]
    [InlineData("tag", """{"maxLength":120,"type":"string","format":"tag","examples":["writing-card"]}""")]
    [InlineData("languageTag", """{"maxLength":35,"type":"string","format":"bcp47","examples":["en-GB"]}""")]
    [InlineData("currency", """{"maxLength":3,"minLength":3,"type":"string","format":"iso4217","examples":["GBP"]}""")]
    [InlineData("country", """{"maxLength":2,"type":"string","format":"country-code"}""")]
    [InlineData("path", """{"maxLength":1024,"type":"string","format":"uri-ascii-path"}""")]
    [InlineData("email", """{"type":"string","format":"email-address"}""")]
    [InlineData("code", """{"maxLength":12,"pattern":"^([A-Z]{3,4}[0-9]{6,8})?$","type":"string","format":"diagnostic-code","examples":["ABC123456"]}""")]
    [InlineData("level", """{"enum":["trace","debug","information","warning","error","critical"],"type":"string"}""")]
    [InlineData("light", """{"enum":["red","amber","green"],"type":"string","format":"traffic-light"}""")]
    [InlineData("count", """{"type":"integer","format":"int32"}""")]
    [InlineData("mass", """{"type":"string","format":"mass","examples":["76.5g"]}""")]
    [InlineData("length", """{"type":"string","format":"length","examples":["12.5 mm"]}""")]
    [InlineData("volume", """{"type":"string","format":"volume","examples":["2 L"]}""")]
    [InlineData("binary", """{"type":"string","format":"byte"}""")]
    [InlineData("hex", """{"type":"string","format":"hex"}""")]
    [InlineData("moneyText", """{"type":"string","format":"money"}""")]
    [InlineData("tags", """{"type":"array","items":{"maxLength":120,"type":"string","format":"tag","examples":["writing-card"]}}""")]
    [InlineData("features", """{"type":"array","items":{"type":"string","format":"word-feature"}}""")]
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
    public async Task The_code_schema_allows_the_empty_string_that_the_converter_writes()
    {
        var document = await s_document.Value.ConfigureAwait(true);
        var schema = document.Resolve(document.GetProperty<Model>("code"));
        var pattern = Assert.IsType<string>(schema["pattern"]?.GetValue<string>());

        Assert.Null(schema["minLength"]);
        foreach (var code in new[] { DiagnosticCode.Empty, new DiagnosticCode("ABC123456"), new DiagnosticCode("ABCD12345678") })
        {
            Assert.Matches(pattern, JsonSerializer.SerializeToNode(code)?.GetValue<string>());
        }

        Assert.DoesNotMatch(pattern, "ABC12345");
        Assert.DoesNotMatch(pattern, "abc123456");

        var notification = await OpenApiDocuments.CreateAsync<Notification>(options => options.AddValueTypeSchemas()).ConfigureAwait(true);
        Assert.Equal(9, notification.GetProperty<Notification>("code")["minLength"]?.GetValue<int>());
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
    public async Task Money_schema_accepts_an_unset_value()
    {
        var document = await s_document.Value.ConfigureAwait(true);
        var currency = document.Resolve(document.GetProperty<Model>("money"))["properties"]?["currency"];
        var pattern = Assert.IsType<string>(currency?["pattern"]?.GetValue<string>());

        Assert.Null(currency?["minLength"]);
        Assert.All(
            [default, Money.Zero(CurrencyCode.NoCurrency), new Money(1m, CurrencyCode.BritishPound)],
            money => Assert.Matches(pattern, JsonSerializer.SerializeToNode(money)?["currency"]?.GetValue<string>()));
        Assert.DoesNotMatch(pattern, "GB");
    }

    [Fact]
    public void Quantity_examples_are_what_is_written()
    {
        Assert.Equal("\"12.5 mm\"", JsonSerializer.Serialize(Length.FromMillimeters(12.5)));
        Assert.Equal("\"2 L\"", JsonSerializer.Serialize(Volume.Liter(2)));
        Assert.Equal("\"\"", JsonSerializer.Serialize(default(Volume)));
    }

    [Fact]
    public async Task Feature_with_several_values_can_be_longer_than_its_types_usual_maximum()
    {
        var values = "ABCD".Select(letter => new AlphaNumericCode(new string(letter, 32)));
        var written = JsonSerializer.SerializeToNode(new WordFeature(new AlphaNumericCode("Case"), values))?.GetValue<string>();
        var document = await s_document.Value.ConfigureAwait(true);

        Assert.Equal(136, written?.Length);
        Assert.True(written?.Length > WordFeature.MaxSerializedCharLength);
        Assert.Null(document.GetProperty<Model>("features")["items"]?["maxLength"]);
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

    [Theory]
    [InlineData("optionalLevel")]
    [InlineData("optionalLight")]
    public async Task Nullable_list_of_values_written_in_place_includes_null(string property)
    {
        var document = await CreateInPlaceAsync<NullableModel>().ConfigureAwait(true);
        var schema = document.GetProperty<NullableModel>(property);

        AssertNullable(schema);
        Assert.Contains(null, Assert.IsType<JsonArray>(schema["enum"]));
    }

    [Fact]
    public async Task Items_of_a_nullable_list_of_values_include_null()
    {
        var document = await OpenApiDocuments
            .CreateAsync<NullableModel>(options => options.AddValueTypeSchemas())
            .ConfigureAwait(true);

        AssertJson(
            """{"enum":["trace","debug","information","warning","error","critical",null],"type":["null","string"]}""",
            document.GetProperty<NullableModel>("levels")["items"]);
        Assert.DoesNotContain(null, Assert.IsType<JsonArray>(
            document["components"]?["schemas"]?[nameof(NotificationLevel)]?["enum"]));
    }

    [Fact]
    public async Task Nullable_reference_written_in_place_is_nullable()
    {
        var document = await CreateInPlaceAsync<NullableModel>(schemas => schemas
            .MapConverter(typeof(ReversedConverter), () => new() { Type = JsonSchemaType.String, Format = "reversed" }))
            .ConfigureAwait(true);

        AssertSchema("""{"type":["null","string"],"format":"reversed"}""", document.GetProperty<NullableModel>("optionalReversed"));
        AssertSchema("""{"type":"string","format":"reversed"}""", document.GetProperty<NullableModel>("reversed"));
        AssertSchema("""{"type":["null","string"],"format":"word-feature"}""", document.GetProperty<NullableModel>("optionalFeature"));
        AssertSchema("""{"type":"string","format":"word-feature"}""", document.GetProperty<NullableModel>("feature"));
        AssertNullable(document.GetProperty<NullableModel>("optionalFeatures"));
        Assert.Equal("array", document.GetProperty<NullableModel>("features")["type"]?.GetValue<string>());
    }

    [Fact]
    public async Task Property_can_restore_the_converter_that_the_application_replaced()
    {
        var document = await OpenApiDocuments.CreateAsync<PriceModel>(
            options => options.AddValueTypeSchemas(),
            configureJson: options => options.Converters.Add(JsonStringMoneyConverter.Default)).ConfigureAwait(true);

        AssertSchema("""{"type":"string","format":"money"}""", document.Resolve(document.GetProperty<PriceModel>("price")));
        Assert.Equal("object", document.GetProperty<PriceModel>("detailed")["type"]?.GetValue<string>());
        Assert.NotNull(document.GetProperty<PriceModel>("detailed")["properties"]?["amount"]);
    }

    [Fact]
    public async Task Type_with_a_replaced_converter_does_not_use_this_packages_schema()
    {
        var document = await OpenApiDocuments.CreateAsync<LevelModel>(
            options => options.AddValueTypeSchemas(),
            configureJson: options => options.Converters.Add(new JsonNumberEnumConverter<NotificationLevel>()))
            .ConfigureAwait(true);

        AssertSchema("""{"type":"integer"}""", document.Resolve(document.GetProperty<LevelModel>("level")));
    }

    [Fact]
    public async Task Property_keeps_the_schema_of_a_converter_that_the_framework_knows()
    {
        var document = await OpenApiDocuments
            .CreateAsync<LevelModel>(options => options.AddValueTypeSchemas())
            .ConfigureAwait(true);

        AssertSchema("""{"type":"integer"}""", document.GetProperty<LevelModel>("number"));
        AssertSchema("""{"type":["null","integer"]}""", document.GetProperty<LevelModel>("optionalNumber"));
        Assert.Equal("string", document.Resolve(document.GetProperty<LevelModel>("level"))["type"]?.GetValue<string>());
    }

    [Fact]
    public async Task Converter_factory_can_be_mapped()
    {
        var document = await OpenApiDocuments.CreateAsync<FactoryModel>(options =>
            options.AddValueTypeSchemas(schemas => schemas
                .MapConverter(typeof(TicksConverterFactory), CreateTicks)
                .MapConverter(typeof(SwitchConverterFactory), () => new() { Type = JsonSchemaType.String, Format = "switch" })),
            configureJson: options => options.Converters.Add(new TicksConverterFactory())).ConfigureAwait(true);

        AssertSchema("""{"minimum":0,"type":"integer","format":"int64"}""", document.Resolve(document.GetProperty<FactoryModel>("ends")));
        AssertSchema("""{"minimum":0,"type":"integer","format":"int64"}""", document.Resolve(document.GetProperty<FactoryModel>("starts")));
        AssertSchema("""{"type":"string","format":"switch"}""", document.Resolve(document.GetProperty<FactoryModel>("switch")));
    }

    [Fact]
    public async Task Converter_factory_that_a_resolver_configured_is_used_as_it_is()
    {
        var document = await OpenApiDocuments.CreateAsync<ConfiguredModel>(
            options => options.AddValueTypeSchemas(schemas => schemas.MapConverter(typeof(TicksConverter), CreateTicks)),
            configureJson: options => options.TypeInfoResolver = new DefaultJsonTypeInfoResolver
            {
                Modifiers =
                {
                    static typeInfo =>
                    {
                        foreach (var property in typeInfo.Properties.Where(static property => property.PropertyType == typeof(DateTimeOffset)))
                        {
                            property.CustomConverter = new ConfiguredConverterFactory("ticks");
                        }
                    },
                },
            }).ConfigureAwait(true);

        AssertSchema("""{"minimum":0,"type":"integer","format":"int64"}""", document.GetProperty<ConfiguredModel>("ends"));
    }

    [Fact]
    public async Task Collection_does_not_need_metadata_for_its_items()
    {
        Assert.Null(FeaturesContext.Default.GetTypeInfo(typeof(WordFeature)));

        var document = await OpenApiDocuments
            .CreateAsync<FeaturesModel>(options => options.AddValueTypeSchemas(), FeaturesContext.Default)
            .ConfigureAwait(true);

        AssertSchema(
            """{"type":"array","items":{"type":"string","format":"word-feature"}}""",
            document.GetProperty<FeaturesModel>("features"));
    }

    [Fact]
    public async Task Stricter_limit_applies()
    {
        var document = await CreateInPlaceAsync<LimitedModel>(schemas => schemas
            .MapType<UInt16Value>(() => new() { Type = JsonSchemaType.Integer, Minimum = "10", Maximum = "1000" }))
            .ConfigureAwait(true);

        Assert.Equal(20, document.GetProperty<LimitedModel>("shortPath")["maxLength"]?.GetValue<int>());
        Assert.Equal(1024, document.GetProperty<LimitedModel>("longPath")["maxLength"]?.GetValue<int>());
        Assert.Equal(2, document.GetProperty<LimitedModel>("code")["minLength"]?.GetValue<int>());
        AssertSchema("""{"minimum":10,"maximum":200,"type":"integer"}""", document.GetProperty<LimitedModel>("count"));
    }

    [Fact]
    public async Task Stricter_limit_of_one_property_does_not_change_the_shared_component()
    {
        var document = await OpenApiDocuments
            .CreateAsync<LimitedModel>(options => options.AddValueTypeSchemas())
            .ConfigureAwait(true);

        AssertSchema("""{"maxLength":20,"type":"string","format":"uri-ascii-path"}""", document.GetProperty<LimitedModel>("shortPath"));
        AssertSchema(
            """{"maxLength":20,"type":["null","string"],"format":"uri-ascii-path"}""",
            document.GetProperty<LimitedModel>("optionalShortPath"));

        var shared = document.GetProperty<LimitedModel>("longPath");
        Assert.Equal("#/components/schemas/UriAsciiPath", shared["$ref"]?.GetValue<string>());
        AssertSchema("""{"maxLength":1024,"type":"string","format":"uri-ascii-path"}""", document.Resolve(shared));
        Assert.Equal("^a", document.GetProperty<LimitedModel>("patterned")["pattern"]?.GetValue<string>());
        Assert.Null(document.Resolve(document.GetProperty<LimitedModel>("tag"))["pattern"]);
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
    public async Task Nullable_registration_fails_without_replacing_the_underlying_mapping()
    {
        var called = false;
        var document = await OpenApiDocuments.CreateAsync<Model>(options => options.AddValueTypeSchemas(schemas =>
        {
            schemas.MapType<CurrencyCode>(() => new() { Type = JsonSchemaType.String, Format = "currency" });

            var error = Assert.Throws<ArgumentException>(() => schemas.MapType<CurrencyCode?>(() =>
            {
                called = true;
                return new() { Type = JsonSchemaType.String, Format = "unused" };
            }));
            Assert.Contains("MapType<CurrencyCode>", error.Message, StringComparison.Ordinal);
        })).ConfigureAwait(true);

        Assert.False(called);
        AssertSchema("""{"type":"string","format":"currency"}""", document.Resolve(document.GetProperty<Model>("currency")));
    }

    [Fact]
    public void Nullable_registration_names_the_type_arguments_of_a_generic_value()
    {
        new OpenApiOptions().AddValueTypeSchemas(schemas =>
        {
            var error = Assert.Throws<ArgumentException>(() => schemas.MapType<KeyValuePair<int, string>?>(CreateTicks));
            Assert.Contains("MapType<T>", error.Message, StringComparison.Ordinal);
            Assert.Contains(typeof(KeyValuePair<int, string>).ToString(), error.Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Null_factory_is_rejected_before_the_nullable_type()
    {
        new OpenApiOptions().AddValueTypeSchemas(schemas =>
            Assert.Throws<ArgumentNullException>("createSchema", () => schemas.MapType<CurrencyCode?>(null!)));
    }

    [Fact]
    public async Task Underlying_mapping_allows_null_only_for_nullable_properties_and_items()
    {
        var document = await CreateInPlaceAsync<CurrencyModel>(schemas => schemas
            .MapType<CurrencyCode>(() => new() { Type = JsonSchemaType.String, Format = "currency" }))
            .ConfigureAwait(true);

        const string currency = """{"type":"string","format":"currency"}""";
        const string optional = """{"type":["null","string"],"format":"currency"}""";
        AssertSchema(currency, document.GetProperty<CurrencyModel>("currency"));
        AssertSchema(optional, document.GetProperty<CurrencyModel>("optionalCurrency"));
        AssertSchema(currency, document.GetProperty<CurrencyModel>("currencies")["items"]);
        AssertSchema(optional, document.GetProperty<CurrencyModel>("optionalCurrencies")["items"]);
        AssertSchema(
            """{"type":["null","string"],"format":"currency","minLength":3}""",
            document.GetProperty<CurrencyModel>("limited"));
        AssertSchema(
            """{"type":["null","string"],"format":"currency-code","maxLength":3}""",
            document.GetProperty<CurrencyModel>("converted"));
    }

    [Fact]
    public async Task Mapping_a_reference_type_preserves_property_nullability()
    {
        var document = await CreateInPlaceAsync<NullableModel>(schemas => schemas
            .MapType<WordFeature>(() => new() { Type = JsonSchemaType.String, Format = "feature" }))
            .ConfigureAwait(true);

        AssertSchema("""{"type":"string","format":"feature"}""", document.GetProperty<NullableModel>("feature"));
        AssertSchema("""{"type":["null","string"],"format":"feature"}""", document.GetProperty<NullableModel>("optionalFeature"));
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

    private static Task<JsonNode> CreateInPlaceAsync<TModel>(Action<ValueTypeSchemaOptions>? configure = null)
    {
        return OpenApiDocuments.CreateAsync<TModel>(options =>
        {
            options.CreateSchemaReferenceId = typeInfo => typeInfo.Type == typeof(TModel) ? typeof(TModel).Name : null;
            options.AddValueTypeSchemas(configure);
        });
    }

    private static void AssertNullable(JsonNode schema)
    {
        Assert.Contains("null", Assert.IsType<JsonArray>(schema["type"]).Select(type => type?.GetValue<string>()));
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
        Length Length,
        Volume Volume,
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

    private sealed record NullableModel(
        NotificationLevel? OptionalLevel,
        TrafficLight? OptionalLight,
        NotificationLevel?[] Levels,
        NotificationLevel Level,
        [property: JsonConverter(typeof(ReversedConverter))] string Reversed,
        [property: JsonConverter(typeof(ReversedConverter))] string? OptionalReversed,
        WordFeature Feature,
        WordFeature? OptionalFeature,
        ReadOnlyWordFeatureValueCollection Features,
        ReadOnlyWordFeatureValueCollection? OptionalFeatures);

    private sealed record CurrencyModel(
        CurrencyCode Currency,
        CurrencyCode? OptionalCurrency,
        CurrencyCode[] Currencies,
        CurrencyCode?[] OptionalCurrencies,
        [property: MinLength(3)] CurrencyCode? Limited,
        [property: JsonConverter(typeof(JsonStringAsciiCharNConverter<CurrencyCode>))] CurrencyCode? Converted);

    private sealed record PriceModel(
        Money Price,
        [property: JsonConverter(typeof(JsonObjectMoneyConverter))] Money Detailed);

    private sealed record LevelModel(
        NotificationLevel Level,
        [property: JsonConverter(typeof(JsonNumberEnumConverter<NotificationLevel>))] NotificationLevel Number,
        [property: JsonConverter(typeof(JsonNumberEnumConverter<NotificationLevel>))] NotificationLevel? OptionalNumber);

    private sealed record FactoryModel(
        [property: JsonConverter(typeof(TicksConverterFactory))] DateTimeOffset Ends,
        DateTimeOffset Starts,
        Switch Switch);

    private sealed record ConfiguredModel(DateTimeOffset Ends);

    private sealed record LimitedModel(
        [property: MaxLength(20)] UriAsciiPath ShortPath,
        [property: MaxLength(20)] UriAsciiPath? OptionalShortPath,
        [property: MaxLength(5000)] UriAsciiPath LongPath,
        [property: RegularExpression("^a")] Tag Patterned,
        Tag Tag,
        [property: MinLength(2)] DiagnosticCode Code,
        [property: Range(1, 200)] UInt16Value Count);

    [JsonConverter(typeof(SwitchConverterFactory))]
    private readonly record struct Switch(bool IsOn);

    private sealed class SwitchConverterFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert)
        {
            return typeToConvert == typeof(Switch);
        }

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        {
            return new SwitchConverter();
        }

        private sealed class SwitchConverter : JsonConverter<Switch>
        {
            public override Switch Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                return new(reader.GetString() == "on");
            }

            public override void Write(Utf8JsonWriter writer, Switch value, JsonSerializerOptions options)
            {
                writer.WriteStringValue(value.IsOn ? "on" : "off");
            }
        }
    }

    private sealed class ReversedConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            return Reverse(reader.GetString());
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(Reverse(value));
        }

        private static string? Reverse(string? value)
        {
            return value is null ? null : new([.. value.Reverse()]);
        }
    }

    // The serializer cannot create this one, so only an instance can be used.
    private sealed class ConfiguredConverterFactory(string unit) : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert)
        {
            return typeToConvert == typeof(DateTimeOffset);
        }

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        {
            return unit == "ticks" ? new TicksConverter() : throw new NotSupportedException();
        }
    }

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

internal sealed record FeaturesModel(ReadOnlyWordFeatureValueCollection Features);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(FeaturesModel))]
internal sealed partial class FeaturesContext : JsonSerializerContext;
