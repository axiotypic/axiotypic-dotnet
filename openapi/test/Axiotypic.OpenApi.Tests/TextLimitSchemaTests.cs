// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Axiotypic.Text.Json.Serialization;
using Axiotypic.Values;
using Axiotypic.Values.OpenApi;
using Axiotypic.Values.Text.Json.Serialization;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi.Tests;

public sealed class TextLimitSchemaTests
{
    private const string TagExample = "writing-card";
    private const string IdentifierExample = "cat_YTRBuEVPtNac6vF";

    // One segment of the longest tag, and the longest prefix and ID of an identifier.
    private static readonly Tag s_longestTag = new(new string('a', Tag.MaxLength));

    private static readonly Identifier s_longestIdentifier = Identifier.Parse(
        new string('a', Identifier.MaxPrefixLength) + "_" + new string('B', Identifier.MaxIdLength),
        CultureInfo.InvariantCulture);

    // The end of each property's name, and where its schema holds the value's own.
    private static readonly (string Name, string[] Path)[] s_uses =
    [
        ("", []),
        ("Optional", []),
        ("List", ["items"]),
        ("OptionalList", ["items"]),
        ("Map", ["additionalProperties"]),
        ("Groups", ["items", "items"]),
        ("Text", []),
        ("OptionalText", []),
        ("Nested", []),
    ];

    public static TheoryData<bool> Metadata => [false, true];

    [Theory]
    [MemberData(nameof(Metadata))]
    public async Task TheLimitFormatAndExampleAppearTogetherWhereverTheValueIsUsed(bool sourceGenerated)
    {
        var document = await OpenApiDocuments
            .CreateAsync<TextLimitModel>(options => options.AddValuesSchemas(), sourceGenerated ? TextLimitContext.Default : null)
            .ConfigureAwait(true);

        foreach (var (name, schema) in GetSchemas(document, "tag"))
        {
            AssertText(name, schema, "tag", Tag.MaxLength, TagExample);
        }

        foreach (var (name, schema) in GetSchemas(document, "identifier"))
        {
            AssertText(name, schema, "identifier", Identifier.MaxLength, IdentifierExample);
        }
    }

    [Theory]
    [MemberData(nameof(Metadata))]
    public async Task EverythingTheDefaultWritersProduceFitsTheSchema(bool sourceGenerated)
    {
        var context = sourceGenerated ? TextLimitContext.Default : null;
        var document = await OpenApiDocuments
            .CreateAsync<TextLimitModel>(options => options.AddValuesSchemas(), context)
            .ConfigureAwait(true);
        var options = context?.Options ?? JsonSerializerOptions.Web;

        foreach (var (tag, tagLength, identifier, identifierLength) in new[]
        {
            (new Tag("ab"), 2, Identifier.Parse("YTRBuEVPtNac", CultureInfo.InvariantCulture), 12),
            (new Tag(TagExample), TagExample.Length, Identifier.Parse(IdentifierExample, CultureInfo.InvariantCulture), IdentifierExample.Length),
            (s_longestTag, Tag.MaxLength, s_longestIdentifier, Identifier.MaxLength),
        })
        {
            var written = JsonSerializer.SerializeToNode(CreateModel(tag, identifier), options)!;

            foreach (var (name, schema) in GetSchemas(document, "tag"))
            {
                AssertFits(name, schema, GetWritten(written, "tag", name), tagLength);
            }

            foreach (var (name, schema) in GetSchemas(document, "identifier"))
            {
                AssertFits(name, schema, GetWritten(written, "identifier", name), identifierLength);
            }
        }
    }

    [Fact]
    public void TheBuiltInWritersRefuseAnUninitializedValueInEveryUse()
    {
        // No schema needs to allow an empty string, because none of these uses can write one.
        var tag = new Tag(TagExample);
        var identifier = Identifier.Parse(IdentifierExample, CultureInfo.InvariantCulture);
        var valid = CreateModel(tag, identifier);

        foreach (var model in new[]
        {
            valid with { Tag = default },
            valid with { TagOptional = default(Tag) },
            valid with { TagList = [default] },
            valid with { TagText = default },
            valid with { TagOptionalText = default(Tag) },
            valid with { Identifier = default },
            valid with { IdentifierOptional = default(Identifier) },
            valid with { IdentifierList = [default] },
            valid with { IdentifierText = default },
            valid with { IdentifierOptionalText = default(Identifier) },
        })
        {
            _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(model, JsonSerializerOptions.Web));
            _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(model, TextLimitContext.Default.TextLimitModel));
        }
    }

    [Fact]
    public async Task APropertyThatNamesTheTagConverterKeepsItsMinimum()
    {
        var document = await OpenApiDocuments
            .CreateAsync<TextLimitModel>(options => options.AddValuesSchemas())
            .ConfigureAwait(true);

        foreach (var name in new[] { "tagText", "tagOptionalText" })
        {
            var schema = document.GetProperty<TextLimitModel>(name);
            Assert.Equal(Tag.MinLength, schema["minLength"]?.GetValue<int>());
            AssertText(name, schema, "tag", Tag.MaxLength, TagExample);
        }

        // The shared components have never had a minimum.
        Assert.Null(document.Resolve(document.GetProperty<TextLimitModel>("tag"))["minLength"]);
        Assert.Null(document.Resolve(document.GetProperty<TextLimitModel>("identifierText"))["minLength"]);
    }

    public static TheoryData<JsonConverter, JsonConverter> CustomConverters => new()
    {
        { new PrefixedTagConverter(), new PrefixedIdentifierConverter() },
        { new DerivedTagConverter(), new DerivedIdentifierConverter() },
        { new Utf8TagConverter(), new PrefixedIdentifierConverter() },
        { new DerivedConverterFactory(), new DerivedConverterFactory() },
    };

    [Theory]
    [MemberData(nameof(CustomConverters))]
    public async Task AConverterThatTheApplicationRegistersGetsNoLimitOrExample(JsonConverter tag, JsonConverter identifier)
    {
        var options = new JsonSerializerOptions(JsonSerializerOptions.Web) { Converters = { tag, identifier } };
        var written = JsonSerializer.SerializeToNode(new TextLimitNested(s_longestTag, s_longestIdentifier), options);
        var document = await OpenApiDocuments.CreateAsync<TextLimitNested>(
            options => options.AddValuesSchemas(),
            configureJson: options =>
            {
                options.Converters.Add(tag);
                options.Converters.Add(identifier);
            }).ConfigureAwait(true);

        Assert.True(written?["tag"]?.GetValue<string>().Length > Tag.MaxLength);
        Assert.True(written?["identifier"]?.GetValue<string>().Length > Identifier.MaxLength);
        AssertGeneral(document.Resolve(document.GetProperty<TextLimitNested>("tag")), "tag");
        AssertGeneral(document.Resolve(document.GetProperty<TextLimitNested>("identifier")), "identifier");

        // The example of the built-in writers has no prefix, so these converters refuse it.
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Tag>($"\"{TagExample}\"", options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Identifier>($"\"{IdentifierExample}\"", options));
    }

    [Fact]
    public async Task AConverterThatAPropertyNamesGetsNoLimitOrExample()
    {
        var document = await OpenApiDocuments
            .CreateAsync<CustomModel>(options => options.AddValuesSchemas())
            .ConfigureAwait(true);

        AssertGeneral(document.GetProperty<CustomModel>("prefixed"), "tag");
        AssertGeneral(document.GetProperty<CustomModel>("derived"), "tag");
        AssertGeneral(document.GetProperty<CustomModel>("utf8"), "tag");
        AssertGeneral(document.GetProperty<CustomModel>("created"), "tag");
        AssertGeneral(document.GetProperty<CustomModel>("derivedIdentifier"), "identifier");
        AssertGeneral(document.GetProperty<CustomModel>("createdIdentifier"), "identifier");
        AssertText("tag", document.Resolve(document.GetProperty<CustomModel>("tag")), "tag", Tag.MaxLength, TagExample);
    }

    [Fact]
    public async Task OtherBoundedTypesAndAnnotationsKeepTheirLimits()
    {
        var document = await OpenApiDocuments
            .CreateAsync<TextModel>(options => options.AddValuesSchemas())
            .ConfigureAwait(true);

        Assert.Equal(Label.MaxLength, GetMaxLength("label"));
        Assert.Equal(Label.MaxLength, GetMaxLength("labelText"));
        Assert.Equal(UriSlug.MaxLength, GetMaxLength("slug"));

        // The stricter of the two limits applies.
        Assert.Equal(Tag.MaxLength, GetMaxLength("longTag"));
        Assert.Equal(20, GetMaxLength("shortTag"));

        int? GetMaxLength(string property)
        {
            return document.Resolve(document.GetProperty<TextModel>(property))["maxLength"]?.GetValue<int>();
        }
    }

    [Fact]
    public async Task AnExplicitMappingOfABuiltInConverterStillAppliesToOnesDerivedFromIt()
    {
        var document = await OpenApiDocuments.CreateAsync<CustomModel>(options => options.AddValuesSchemas(schemas => schemas
            .MapConverter(typeof(JsonStringTagConverter), () => new() { Type = JsonSchemaType.String, Format = "mapped", MaxLength = 124 })))
            .ConfigureAwait(true);

        var derived = document.GetProperty<CustomModel>("derived");
        Assert.Equal("mapped", derived["format"]?.GetValue<string>());
        Assert.Equal(124, derived["maxLength"]?.GetValue<int>());
    }

    [Fact]
    public async Task AMappingFromTheApplicationReplacesTheLimit()
    {
        var document = await OpenApiDocuments.CreateAsync<TextLimitModel>(options => options.AddValuesSchemas(schemas => schemas
            .MapType<Tag>(() => new() { Type = JsonSchemaType.String, Format = "label" })
            .MapConverter(typeof(JsonUtf8SpanSerializableValueConverter<,>), () => new() { Type = JsonSchemaType.String, Format = "custom" })))
            .ConfigureAwait(true);

        foreach (var name in new[] { "tag", "tagList" })
        {
            var schema = document.GetProperty<TextLimitModel>(name);
            schema = document.Resolve(schema["items"] ?? schema);
            Assert.Equal("label", schema["format"]?.GetValue<string>());
            Assert.Null(schema["maxLength"]);
            Assert.Null(schema["examples"]);
        }

        var identifier = document.Resolve(document.GetProperty<TextLimitModel>("identifier"));
        Assert.Equal("custom", identifier["format"]?.GetValue<string>());
        Assert.Null(identifier["maxLength"]);
    }

    private static TextLimitModel CreateModel(Tag tag, Identifier identifier)
    {
        return new(
            tag, tag, [tag], [tag], new() { ["key"] = tag }, [[tag]], tag, tag, new(tag, identifier),
            identifier, identifier, [identifier], [identifier], new() { ["key"] = identifier }, [[identifier]], identifier, identifier);
    }

    private static IEnumerable<(string Name, JsonNode Schema)> GetSchemas(JsonNode document, string value)
    {
        foreach (var (name, path) in s_uses)
        {
            var schema = name == "Nested"
                ? document["components"]!["schemas"]![nameof(TextLimitNested)]!["properties"]![value]!
                : document.GetProperty<TextLimitModel>(value + name);

            foreach (var step in path)
            {
                schema = schema[step] ?? throw new InvalidOperationException($"{value}{name} has no '{step}'.");
            }

            if (schema["oneOf"] is JsonArray choices)
            {
                schema = choices.Single(choice => choice?["$ref"] is not null)!;
            }

            yield return (name, document.Resolve(schema));
        }
    }

    private static string GetWritten(JsonNode model, string value, string name)
    {
        var node = name switch
        {
            "Nested" => model["nested"]![value],
            "List" or "OptionalList" => model[value + name]![0],
            "Map" => model[value + name]!["key"],
            "Groups" => model[value + name]![0]![0],
            _ => model[value + name],
        };

        return node!.GetValue<string>();
    }

    private static void AssertText(string name, JsonNode schema, string format, int maxLength, string example)
    {
        Assert.True(maxLength == schema["maxLength"]?.GetValue<int>(), $"{name}: {schema.ToJsonString()}");
        Assert.Equal(format, schema["format"]?.GetValue<string>());
        Assert.Equal([example], Assert.IsType<JsonArray>(schema["examples"]).Select(item => item?.GetValue<string>()));
    }

    // The converter decides what it writes, so only the format is known.
    private static void AssertGeneral(JsonNode schema, string format)
    {
        Assert.Equal(format, schema["format"]?.GetValue<string>());
        Assert.Null(schema["maxLength"]);
        Assert.Null(schema["minLength"]);
        Assert.Null(schema["examples"]);
    }

    private static void AssertFits(string name, JsonNode schema, string text, int expectedLength)
    {
        Assert.Equal(expectedLength, text.Length);
        Assert.True(text.Length <= schema["maxLength"]?.GetValue<int>(), $"{name}: {schema.ToJsonString()}");
        Assert.True(text.Length >= (schema["minLength"]?.GetValue<int>() ?? 0), $"{name}: {schema.ToJsonString()}");
    }

    private sealed record CustomModel(
        Tag Tag,
        [property: JsonConverter(typeof(PrefixedTagConverter))] Tag Prefixed,
        [property: JsonConverter(typeof(DerivedTagConverter))] Tag Derived,
        [property: JsonConverter(typeof(Utf8TagConverter))] Tag Utf8,
        [property: JsonConverter(typeof(DerivedConverterFactory))] Tag Created,
        [property: JsonConverter(typeof(DerivedIdentifierConverter))] Identifier DerivedIdentifier,
        [property: JsonConverter(typeof(DerivedConverterFactory))] Identifier CreatedIdentifier);

    private sealed record TextModel(
        Label Label,
        [property: JsonConverter(typeof(JsonStringLabelConverter))] Label LabelText,
        UriSlug Slug,
        [property: MaxLength(200)] Tag LongTag,
        [property: MaxLength(20)] Tag ShortTag);

    private sealed class DerivedConverterFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert)
        {
            return typeToConvert == typeof(Tag) || typeToConvert == typeof(Identifier);
        }

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        {
            return typeToConvert == typeof(Tag) ? new DerivedTagConverter() : new DerivedIdentifierConverter();
        }
    }

    private sealed class Utf8TagConverter : ByteWritingJsonConverter<Tag>
    {
        protected override int GetMaxByteCountToWrite(Tag value)
        {
            return Prefixed.Prefix.Length + Tag.MaxLength;
        }

        protected override bool TryParse(ReadOnlySpan<byte> data, out Tag value)
        {
            return Prefixed.TryParse(Encoding.UTF8.GetString(data), out value);
        }

        protected override bool TryFormat(Tag value, Span<byte> data, out int bytesWritten)
        {
            return Utf8.TryWrite(data, $"{Prefixed.Prefix}{value}", out bytesWritten);
        }
    }

    private static class Prefixed
    {
        public const string Prefix = "id:";

        public static bool TryFormat<T>(T value, Span<char> data, out int charsWritten)
        {
            return data.TryWrite($"{Prefix}{value}", out charsWritten);
        }

        public static bool TryParse<T>(ReadOnlySpan<char> data, out T value)
            where T : struct, ISpanParsable<T>
        {
            value = default;
            return data.StartsWith(Prefix, StringComparison.Ordinal)
                && T.TryParse(data[Prefix.Length..], CultureInfo.InvariantCulture, out value);
        }
    }

    private sealed class PrefixedTagConverter : CharWritingJsonConverter<Tag>
    {
        protected override int MaxCharCountToRead => Prefixed.Prefix.Length + Tag.MaxLength;

        protected override int GetMaxCharCountToWrite(Tag value)
        {
            return MaxCharCountToRead;
        }

        protected override bool TryParse(ReadOnlySpan<char> data, out Tag value)
        {
            return Prefixed.TryParse(data, out value);
        }

        protected override bool TryFormat(Tag value, Span<char> data, out int charsWritten)
        {
            return Prefixed.TryFormat(value, data, out charsWritten);
        }
    }

    private sealed class DerivedTagConverter : JsonStringTagConverter
    {
        protected override int MaxCharCountToRead => Prefixed.Prefix.Length + Tag.MaxLength;

        protected override int GetMaxCharCountToWrite(Tag value)
        {
            return MaxCharCountToRead;
        }

        protected override bool TryParse(ReadOnlySpan<char> data, out Tag value)
        {
            return Prefixed.TryParse(data, out value);
        }

        protected override bool TryFormat(Tag value, Span<char> data, out int charsWritten)
        {
            return Prefixed.TryFormat(value, data, out charsWritten);
        }
    }

    private sealed class PrefixedIdentifierConverter : CharWritingJsonConverter<Identifier>
    {
        protected override int MaxCharCountToRead => Prefixed.Prefix.Length + Identifier.MaxLength;

        protected override int GetMaxCharCountToWrite(Identifier value)
        {
            return MaxCharCountToRead;
        }

        protected override bool TryParse(ReadOnlySpan<char> data, out Identifier value)
        {
            return Prefixed.TryParse(data, out value);
        }

        protected override bool TryFormat(Identifier value, Span<char> data, out int charsWritten)
        {
            return Prefixed.TryFormat(value, data, out charsWritten);
        }
    }

    private sealed class DerivedIdentifierConverter : JsonStringIdentifierConverter
    {
        protected override int MaxCharCountToRead => Prefixed.Prefix.Length + Identifier.MaxLength;

        protected override int GetMaxCharCountToWrite(Identifier value)
        {
            return MaxCharCountToRead;
        }

        protected override bool TryParse(ReadOnlySpan<char> data, out Identifier value)
        {
            return Prefixed.TryParse(data, out value);
        }

        protected override bool TryFormat(Identifier value, Span<char> data, out int charsWritten)
        {
            return Prefixed.TryFormat(value, data, out charsWritten);
        }
    }
}

internal sealed record TextLimitModel(
    Tag Tag,
    Tag? TagOptional,
    IReadOnlyList<Tag> TagList,
    Tag?[] TagOptionalList,
    Dictionary<string, Tag> TagMap,
    List<Tag[]> TagGroups,
    [property: JsonConverter(typeof(JsonStringTagConverter))] Tag TagText,
    [property: JsonConverter(typeof(JsonStringTagConverter))] Tag? TagOptionalText,
    TextLimitNested Nested,
    Identifier Identifier,
    Identifier? IdentifierOptional,
    IReadOnlyList<Identifier> IdentifierList,
    Identifier?[] IdentifierOptionalList,
    Dictionary<string, Identifier> IdentifierMap,
    List<Identifier[]> IdentifierGroups,
    [property: JsonConverter(typeof(JsonStringIdentifierConverter))] Identifier IdentifierText,
    [property: JsonConverter(typeof(JsonStringIdentifierConverter))] Identifier? IdentifierOptionalText);

internal sealed record TextLimitNested(Tag Tag, Identifier Identifier);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(TextLimitModel))]
internal sealed partial class TextLimitContext : JsonSerializerContext;
