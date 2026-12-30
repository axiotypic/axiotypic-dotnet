// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Language.Annotations;
using Axiotypic.Values;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi.Tests;

public sealed class ValueCollectionSchemaTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValueCollectionsAreDescribedAsTheFrameworkCollectionsAre(bool generated)
    {
        var document = await OpenApiDocuments.CreateAsync<Model>(
            options => options.AddValueTypeSchemas(),
            generated ? ModelJsonContext.Default : null,
            options => options.TypeInfoResolver = options.TypeInfoResolver!.WithValueCollections()).ConfigureAwait(true);

        AssertSame("array", "list");
        AssertSame("array", "set");
        AssertSame("map", "dictionary");
        AssertSame("map", "sorted");

        void AssertSame(string framework, string collection)
        {
            var expected = document.GetProperty<Model>(framework);
            var actual = document.GetProperty<Model>(collection).DeepClone().AsObject();

            // ASP.NET Core takes a description from the collection's documentation.
            _ = actual.Remove("description");
            Assert.Contains("#/components/schemas/Line", expected.ToJsonString(), StringComparison.Ordinal);
            Assert.True(JsonNode.DeepEquals(expected, actual), actual.ToJsonString());
        }
    }

    [Fact]
    public async Task CollectionValuesHaveOneDescriptionAndPreserveNullability()
    {
        var calls = 0;
        var document = await OpenApiDocuments.CreateAsync<Collections>(options => options.AddValueTypeSchemas(schemas =>
            schemas.MapType<Tag>(() =>
            {
                calls++;
                return new() { Type = JsonSchemaType.String, Description = "A label." };
            }))).ConfigureAwait(true);

        Assert.Equal(2, calls);

        foreach (var schema in new[]
        {
            document.GetProperty<Collections>("items")["items"],
            document.GetProperty<Collections>("map")["additionalProperties"],
        })
        {
            Assert.Equal("A label.", schema?["description"]?.GetValue<string>());
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""["null","string"]"""), schema?["type"]));
        }
    }

    [Fact]
    public async Task ConvertedCollectionsDescribeTheirItemsInsideArraysAndDictionaries()
    {
        var document = await OpenApiDocuments.CreateAsync<Nested>(options => options.AddValueTypeSchemas()).ConfigureAwait(true);

        var array = document.GetProperty<Nested>("groups")["items"];
        var map = document.GetProperty<Nested>("map")["additionalProperties"];
        Assert.Equal("word-feature", array?["items"]?["format"]?.GetValue<string>());
        Assert.True(JsonNode.DeepEquals(array, map));
    }

    [Fact]
    public async Task APropertyConverterCanWriteACollectionAsText()
    {
        var document = await OpenApiDocuments.CreateAsync<Features>(options => options.AddValueTypeSchemas()).ConfigureAwait(true);
        var empty = ReadOnlyWordFeatureValueCollection.Empty;
        var written = JsonSerializer.SerializeToNode(new Features(empty, empty), JsonSerializerOptions.Web);

        Assert.IsType<JsonArray>(written?["items"]);
        Assert.Equal("array", document.GetProperty<Features>("items")["type"]?.GetValue<string>());
        Assert.Equal(JsonValueKind.String, written?["text"]?.GetValueKind());
        var text = document.GetProperty<Features>("text");
        Assert.Null(text["items"]);
        Assert.Null(text["type"]);
    }

    private sealed record Features(
        ReadOnlyWordFeatureValueCollection Items,
        [property: JsonConverter(typeof(FeatureTextConverter))] ReadOnlyWordFeatureValueCollection Text);

    private sealed class FeatureTextConverter : JsonConverter<ReadOnlyWordFeatureValueCollection>
    {
        public override ReadOnlyWordFeatureValueCollection Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw new NotSupportedException();
        }

        public override void Write(Utf8JsonWriter writer, ReadOnlyWordFeatureValueCollection value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value.ToString());
        }
    }

    private sealed record Nested(
        ReadOnlyWordFeatureValueCollection[] Groups,
        Dictionary<string, ReadOnlyWordFeatureValueCollection> Map);

    private sealed record Collections(Tag?[] Items, Dictionary<string, Tag?> Map);

    internal sealed record Line(Tag Tag, int Quantity);

    internal sealed record Model(
        Line[] Array,
        ReadOnlyValueCollection<Line> List,
        ReadOnlyValueSet<Line> Set,
        Dictionary<string, Line> Map,
        ReadOnlyValueDictionary<string, Line> Dictionary,
        ReadOnlySortedValueDictionary<string, Line> Sorted);
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ValueCollectionSchemaTests.Model))]
internal sealed partial class ModelJsonContext : JsonSerializerContext;
