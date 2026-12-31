// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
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

        // An uninitialized value is written as an empty string.
        foreach (var (tag, tagLength, identifier, identifierLength) in new[]
        {
            (default(Tag), 0, default(Identifier), 0),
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
    public async Task ACustomWriterCanExceedTheTypesMaximum()
    {
        // A converter that an application derives says how much it writes, so the type's limit does not apply.
        var written = JsonSerializer.SerializeToNode(new CustomModel(s_longestTag, s_longestTag), JsonSerializerOptions.Web);
        Assert.True(written?["custom"]?.GetValue<string>().Length > Tag.MaxLength);

        var property = await OpenApiDocuments
            .CreateAsync<CustomModel>(options => options.AddValuesSchemas())
            .ConfigureAwait(true);
        AssertCustom(property.GetProperty<CustomModel>("custom"));
        AssertText("tag", property.Resolve(property.GetProperty<CustomModel>("tag")), "tag", Tag.MaxLength, TagExample);

        var application = await OpenApiDocuments.CreateAsync<CustomModel>(
            options => options.AddValuesSchemas(),
            configureJson: options => options.Converters.Add(new PrefixedTagConverter())).ConfigureAwait(true);
        AssertCustom(application.Resolve(application.GetProperty<CustomModel>("tag")));

        static void AssertCustom(JsonNode schema)
        {
            Assert.Equal("tag", schema["format"]?.GetValue<string>());
            Assert.Null(schema["maxLength"]);
            Assert.Null(schema["minLength"]);
        }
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

    private static void AssertFits(string name, JsonNode schema, string text, int expectedLength)
    {
        Assert.Equal(expectedLength, text.Length);
        Assert.True(text.Length <= schema["maxLength"]?.GetValue<int>(), $"{name}: {schema.ToJsonString()}");
        Assert.True(text.Length >= (schema["minLength"]?.GetValue<int>() ?? 0), $"{name}: {schema.ToJsonString()}");
    }

    private sealed record CustomModel(
        Tag Tag,
        [property: JsonConverter(typeof(PrefixedTagConverter))] Tag Custom);

    private sealed class PrefixedTagConverter : CharWritingJsonConverter<Tag>
    {
        private const string Prefix = "tag:";

        protected override int GetMaxCharCountToWrite(Tag value)
        {
            return Prefix.Length + Tag.MaxLength;
        }

        protected override bool TryParse(ReadOnlySpan<char> data, out Tag value)
        {
            value = default;
            return data.StartsWith(Prefix, StringComparison.Ordinal) && Tag.TryParse(data[Prefix.Length..], out value);
        }

        protected override bool TryFormat(Tag value, Span<char> data, out int charsWritten)
        {
            return data.TryWrite($"{Prefix}{value}", out charsWritten);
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
