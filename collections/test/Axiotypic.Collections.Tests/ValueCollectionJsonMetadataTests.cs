// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

public sealed class ValueCollectionJsonMetadataTests
{
    private static readonly JsonSerializerOptions s_reflection = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithValueCollections()
    };

    private static readonly JsonSerializerOptions s_generated = new() { TypeInfoResolver = OrderJsonContext.Default.WithValueCollections() };

    // ASP.NET Core also reads numbers from strings, which changes the schema of a number.
    private static readonly JsonSerializerOptions s_web = new(JsonSerializerDefaults.Web) { TypeInfoResolver = s_generated.TypeInfoResolver };

    private static readonly JsonSerializerOptions s_preserve = new(s_reflection) { ReferenceHandler = ReferenceHandler.Preserve };

    private static readonly JsonSerializerOptions s_unique = new(s_reflection) { AllowDuplicateProperties = false };

    private static readonly JsonSerializerOptions s_uniqueConverted = new() { AllowDuplicateProperties = false };

    private static readonly JsonSerializerOptions s_counts = new(s_reflection) { Converters = { new CountConverter() } };

    // Each value collection beside the framework type that has the same JSON.
    public static TheoryData<Type, Type> SameJson => new()
    {
        { typeof(ReadOnlyValueCollection<Line>), typeof(Line[]) },
        { typeof(ReadOnlyValueSet<Line>), typeof(HashSet<Line>) },
        { typeof(ReadOnlyValueDictionary<string, Line>), typeof(Dictionary<string, Line>) },
        { typeof(ReadOnlySortedValueDictionary<string, Line>), typeof(SortedDictionary<string, Line>) },
        { typeof(Lines), typeof(List<Line>) },
        { typeof(ReadOnlyValueCollection<int>), typeof(int[]) },
        { typeof(ReadOnlyValueDictionary<int, ReadOnlyValueCollection<string>>), typeof(Dictionary<int, string[]>) },
    };

    [Theory]
    [MemberData(nameof(SameJson))]
    public void SchemasSayWhatACollectionHolds(Type collection, Type framework)
    {
        foreach (var options in new[] { s_reflection, s_generated, s_web })
        {
            var expected = options.GetJsonSchemaAsNode(framework);
            var actual = options.GetJsonSchemaAsNode(collection);

            Assert.True(JsonNode.DeepEquals(expected, actual), actual.ToJsonString());
        }
    }

    [Theory]
    [InlineData("""{"List":[{"Id":1},{"Id":"x"}]}""", "$.List[1].Id")]
    [InlineData("""{"Set":[{"Id":1},{"Id":"x"}]}""", "$.Set[1].Id")]
    [InlineData("""{"Dictionary":{"a":{"Id":1},"b":{"Id":"x"}}}""", "$.Dictionary.b.Id")]
    [InlineData("""{"Sorted":{"a":{"Id":1},"b":{"Id":"x"}}}""", "$.Sorted.b.Id")]
    [InlineData("""{"Keyed":[{"Id":1},{"Id":"x"}]}""", "$.Keyed[1].Id")]
    public void AnErrorPathStartsAtTheRootOfTheDocument(string json, string path)
    {
        foreach (var options in new[] { s_reflection, s_generated })
        {
            var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Order>(json, options));

            Assert.Equal(path, error.Path);
        }
    }

    [Fact]
    public void TheJsonAndTheReadOnlyCollectionsStayTheSame()
    {
        const string Json = """
            {"List":[{"Id":2},{"Id":1}],"Set":[{"Id":2},{"Id":1}],"Dictionary":{"b":{"Id":2},"a":null},"Sorted":{"a":{"Id":1},"b":{"Id":2}},"Keyed":[{"Id":2},{"Id":1}]}
            """;

        var expected = JsonSerializer.Deserialize<Order>(Json)!;
        foreach (var options in new[] { s_reflection, s_generated })
        {
            var order = JsonSerializer.Deserialize<Order>(Json, options)!;

            Assert.Equal(expected, order);
            Assert.Equal(Json, JsonSerializer.Serialize(order, options));
            _ = Assert.Throws<NotSupportedException>(() => ((ICollection<Line>)order.List!).Add(new(3)));
            _ = Assert.Throws<NotSupportedException>(() => ((ISet<Line>)order.Set!).Add(new(3)));
            _ = Assert.Throws<NotSupportedException>(() => ((IDictionary<string, Line?>)order.Dictionary!)["c"] = new(3));
            _ = Assert.Throws<NotSupportedException>(() => ((IDictionary<string, Line?>)order.Sorted!)["c"] = new(3));
            _ = Assert.Throws<NotSupportedException>(() => ((ICollection<Line>)order.Keyed!).Add(new(3)));
        }
    }

    [Fact]
    public void ASortedDictionaryKeepsTheLastValueWhenItsComparerTreatsTwoNamesAsEqual()
    {
        // The default string order ignores a soft hyphen, which a dictionary of JSON names does not.
        Assert.SkipUnless(Comparer<string>.Default.Compare("ab", "a\u00ADb") == 0, "This culture data orders the two names.");
        const string Json = """{"ab":1,"a\u00ADb":2}""";

        var items = JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>(Json, s_reflection)!;

        Assert.Equal(2, Assert.Single(items).Value);
    }

    [Fact]
    public void ASortedDictionaryRejectsNamesThatItsComparerTreatsAsEqualIfDuplicatesAreNotAllowed()
    {
        Assert.SkipUnless(Comparer<string>.Default.Compare("ab", "a\u00ADb") == 0, "This culture data orders the two names.");
        const string Json = """{"Sorted":{"ab":{"Id":1},"a\u00ADb":{"Id":2}}}""";

        var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Order>(Json, s_unique));

        // The converter gives the same message.
        var converted = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Order>(Json, s_uniqueConverted));
        Assert.StartsWith("Duplicate properties not allowed", converted.Message, StringComparison.Ordinal);
        Assert.StartsWith("Duplicate properties not allowed", error.Message, StringComparison.Ordinal);
        Assert.StartsWith("$.Sorted", error.Path, StringComparison.Ordinal);
    }

    [Fact]
    public void ATypeSetsTheNumberHandlingOfItsCollectionsAndArraysAlike()
    {
        foreach (var options in new[] { s_reflection, s_generated })
        {
            Assert.Equal("""{"Items":["1"],"Map":{"a":"2"},"Array":["3"]}""", JsonSerializer.Serialize(
                new TextTotals([1], new(new Dictionary<string, int> { ["a"] = 2 }), [3]), options));
        }

        // The web defaults read numbers from strings, but this type does not.
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<StrictTotals>("""{"array":["1"]}""", s_web));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<StrictTotals>("""{"items":["1"]}""", s_web));
    }

    [Fact]
    public void APropertyCanSetTheNumberHandlingOfItsItems()
    {
        var json = JsonSerializer.Serialize(new Readings([1, 2]), s_reflection);

        Assert.Equal("""{"Items":["1","2"]}""", json);
        Assert.Equal([1, 2], JsonSerializer.Deserialize<Readings>(json, s_reflection)!.Items);
    }

    [Fact]
    public void PreservedReferencesReachItemsInACollection()
    {
        var line = new Line(1);

        var json = JsonSerializer.Serialize(new Pair(line, [line]), s_preserve);

        Assert.Equal("""{"$id":"1","First":{"$id":"2","Id":1},"Rest":[{"$ref":"2"}]}""", json);
    }

    [Fact]
    public void ATypeCanHoldACollectionOfItself()
    {
        const string Json = """{"Children":[{"Children":[]},{"Children":[{"Children":[]}]}]}""";
        foreach (var options in new[] { s_reflection, s_generated })
        {
            var root = JsonSerializer.Deserialize<Branch>(Json, options)!;

            Assert.Equal(Json, JsonSerializer.Serialize(root, options));
            Assert.Equal("[]", JsonSerializer.Serialize(ReadOnlyValueCollection<Branch>.Empty, options));
        }
    }

    [Fact]
    public void ACallersOwnConverterStillWins()
    {
        Assert.Equal("2", JsonSerializer.Serialize<ReadOnlyValueCollection<int>>([4, 5], s_counts));
    }

    [Fact]
    public void AModifierSeesTheItemType()
    {
        var seen = new List<Type?>();
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithValueCollections().WithAddedModifier(info => seen.Add(info.ElementType))
        };

        _ = options.GetTypeInfo<ReadOnlyValueCollection<int>>();

        Assert.Contains(typeof(int), seen);
    }

    [Fact]
    public void OptionsCanWrapTheirOwnChainOfResolvers()
    {
        var options = new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        options.TypeInfoResolverChain.Insert(0, OrderJsonContext.Default);
        options.TypeInfoResolver = options.TypeInfoResolver.WithValueCollections();

        Assert.Equal(typeof(Line), options.GetTypeInfo<ReadOnlyValueCollection<Line>>().ElementType);
        Assert.Equal(typeof(int), options.GetTypeInfo<ReadOnlyValueSet<int>>().ElementType);
    }

    [Fact]
    public void ATypeThatHoldsACollectionKeepsItsGeneratedWriter()
    {
        // System.Text.Json uses the writer only if the collection names a compatible resolver too.
        Assert.Same(OrderJsonContext.Default, s_generated.GetTypeInfo<ReadOnlyValueCollection<Line>>().OriginatingResolver);
    }

    [Fact]
    public void AnErrorAboutAnUnlistedItemTypeNamesTheCallersContext()
    {
        var error = Assert.Throws<NotSupportedException>(() => s_generated.GetTypeInfo<Readings>());

        Assert.Contains(typeof(OrderJsonContext).FullName!, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownTypeIsLeftToTheNextResolver()
    {
        var generated = ((IJsonTypeInfoResolver)OrderJsonContext.Default).WithValueCollections();

        Assert.Null(generated.GetTypeInfo(typeof(Readings), new()));
        Assert.Equal("resolver", Assert.Throws<ArgumentNullException>(() => ((IJsonTypeInfoResolver)null!).WithValueCollections()).ParamName);
    }

    private sealed class CountConverter : JsonConverter<ReadOnlyValueCollection<int>>
    {
        public override ReadOnlyValueCollection<int> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, ReadOnlyValueCollection<int> value, JsonSerializerOptions options)
            => writer.WriteNumberValue(value.Count);
    }

    private sealed record Readings(
        [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] ReadOnlyValueCollection<int> Items);

    private sealed record Pair(Line First, ReadOnlyValueCollection<Line> Rest);
}

internal sealed record Line(int Id);

internal sealed record Branch(ReadOnlyValueCollection<Branch> Children);

[JsonNumberHandling(JsonNumberHandling.WriteAsString)]
internal sealed record TextTotals(ReadOnlyValueCollection<int> Items, ReadOnlyValueDictionary<string, int> Map, int[] Array);

[JsonNumberHandling(JsonNumberHandling.Strict)]
internal sealed record StrictTotals(ReadOnlyValueCollection<int>? Items, int[]? Array);

internal sealed record Order(
    ReadOnlyValueCollection<Line>? List,
    ReadOnlyValueSet<Line>? Set,
    ReadOnlyValueDictionary<string, Line?>? Dictionary,
    ReadOnlySortedValueDictionary<string, Line?>? Sorted,
    Lines? Keyed);

[JsonConverter(typeof(JsonKeyedValueCollectionConverter<Lines, int, Line>))]
internal sealed class Lines : ReadOnlyKeyedValueCollection<int, Line>
{
    protected override int GetKeyForItem(Line item) => item.Id;
}

[JsonSerializable(typeof(Order))]
[JsonSerializable(typeof(Branch))]
[JsonSerializable(typeof(TextTotals))]
[JsonSerializable(typeof(StrictTotals))]
[JsonSerializable(typeof(Line[]))]
[JsonSerializable(typeof(HashSet<Line>))]
[JsonSerializable(typeof(List<Line>))]
[JsonSerializable(typeof(Dictionary<string, Line>))]
[JsonSerializable(typeof(SortedDictionary<string, Line>))]
[JsonSerializable(typeof(ReadOnlyValueCollection<int>))]
[JsonSerializable(typeof(int[]))]
[JsonSerializable(typeof(ReadOnlyValueDictionary<int, ReadOnlyValueCollection<string>>))]
[JsonSerializable(typeof(ReadOnlyValueCollection<string>))]
[JsonSerializable(typeof(Dictionary<int, string[]>))]
internal sealed partial class OrderJsonContext : JsonSerializerContext;
