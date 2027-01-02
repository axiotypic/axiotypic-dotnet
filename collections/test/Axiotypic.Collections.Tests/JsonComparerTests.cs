// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

public sealed class JsonComparerTests
{
    // The composed and decomposed forms of an accented e.
    private const string Composed = "\u00e9";
    private const string Decomposed = "e\u0301";

    private static readonly JsonSerializerOptions s_loose = new() { TypeInfoResolver = Loosen(new DefaultJsonTypeInfoResolver()) };

    private static readonly JsonSerializerOptions s_looseDescribed = new()
    {
        TypeInfoResolver = Loosen(new DefaultJsonTypeInfoResolver().WithValueCollections())
    };

    private static readonly JsonSerializerOptions s_identity = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        Converters = { new InterningConverter(), new JsonReadOnlyValueDictionaryConverter<string, int>(ReferenceEqualityComparer.Instance) }
    };

    private static readonly JsonSerializerOptions s_identityDescribed = new(s_identity)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithValueCollections()
    };

    private static readonly JsonSerializerOptions s_references = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithValueCollections(),
        ReferenceHandler = ReferenceHandler.Preserve
    };

    private static readonly JsonSerializerOptions s_referencesIgnoreCase = new(s_references)
    {
        Converters =
        {
            new JsonReadOnlyValueDictionaryConverter<string, int>(StringComparer.OrdinalIgnoreCase),
            new JsonReadOnlySortedValueDictionaryConverter<string, Node>(StringComparer.OrdinalIgnoreCase),
        }
    };

    public static TheoryData<bool, bool> Readers => new()
    {
        { false, false },
        { false, true },
        { true, false },
        { true, true },
    };

    [Theory]
    [MemberData(nameof(Readers))]
    public void AnOrdinalSortedDictionaryKeepsKeysThatTheCultureTreatsAsEqual(bool generated, bool described)
    {
        Assert.SkipUnless(CultureInfo.GetCultures(CultureTypes.SpecificCultures).Length > 1, "Needs culture data.");
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Assert.SkipUnless(Comparer<string>.Default.Compare(Composed, Decomposed) == 0, "This culture data orders the two names.");
            var source = new ReadOnlySortedValueDictionary<string, int>(
                new Dictionary<string, int> { [Composed] = 1, [Decomposed] = 2 }, StringComparer.Ordinal);
            var options = Options(generated, described, StringComparer.Ordinal);

            // JSON that was saved without the converter is the same.
            var json = JsonSerializer.Serialize(source);
            Assert.Equal(json, JsonSerializer.Serialize(source, options));
            var copy = JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>(json, options)!;

            Assert.Equal([new(Decomposed, 2), new(Composed, 1)], copy.ToArray());
            Assert.Equal((1, 2), (copy[Composed], copy[Decomposed]));
            _ = Assert.Single(JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>(json)!);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [MemberData(nameof(Readers))]
    public async Task LookupsIgnoreCaseAfterARoundTrip(bool generated, bool described)
    {
        var source = new Catalog(
            new(new Dictionary<string, int> { ["b"] = 1, ["a"] = 2 }, StringComparer.OrdinalIgnoreCase),
            new(new Dictionary<string, int> { ["b"] = 1, ["a"] = 2 }, StringComparer.OrdinalIgnoreCase),
            new LooseSet(["b", "a"]));
        var options = Options(generated, described, StringComparer.OrdinalIgnoreCase);

        var json = JsonSerializer.Serialize(source, options);
        Assert.Equal("""{"Map":{"b":1,"a":2},"Sorted":{"a":2,"b":1},"Set":["b","a"]}""", json);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var streamed = await JsonSerializer.DeserializeAsync<Catalog>(stream, options, TestContext.Current.CancellationToken);

        foreach (var copy in new[] { JsonSerializer.Deserialize<Catalog>(json, options)!, streamed! })
        {
            // Two sets are equal only if their comparers are.
            Assert.Equal(source, copy);
            Assert.Equal(2, copy.Map!["A"]);
            Assert.Equal(2, copy.Sorted!["A"]);
            Assert.True(copy.Set!.IsSupersetOf(["A"]));
        }
    }

    [Theory]
    [MemberData(nameof(Readers))]
    public void TheFirstSpellingAndTheLastValueWinIfTheComparerTreatsNamesAsEqual(bool generated, bool described)
    {
        const string Json = """{"Map":{"a":1,"b":5,"A":2,"a":3},"Sorted":{"a":1,"b":5,"A":2,"a":3},"Set":["a","b","A"]}""";

        var copy = JsonSerializer.Deserialize<Catalog>(Json, Options(generated, described, StringComparer.OrdinalIgnoreCase))!;

        KeyValuePair<string, int>[] expected = [new("a", 3), new("b", 5)];
        Assert.Equal(expected, copy.Map!.ToArray());
        Assert.Equal(expected, copy.Sorted!.ToArray());
        Assert.Equal(["a", "b"], copy.Set!.ToArray());
    }

    [Theory]
    [MemberData(nameof(Readers))]
    public void TheComparerDecidesWhatCountsAsADuplicateProperty(bool generated, bool described)
    {
        var ignoreCase = Options(generated, described, StringComparer.OrdinalIgnoreCase, allowDuplicates: false);
        var ordinal = Options(generated, described, StringComparer.Ordinal, allowDuplicates: false);
        foreach (var name in new[] { "Map", "Sorted" })
        {
            var json = $$$"""{"{{{name}}}":{"a":1,"A":2}}""";
            var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Catalog>(json, ignoreCase));

            Assert.StartsWith("Duplicate properties not allowed", error.Message, StringComparison.Ordinal);
            // Without the resolver, a path starts at the nearest collection that a converter reads.
            Assert.StartsWith(described ? "$." + name : "$", error.Path, StringComparison.Ordinal);
            Assert.NotNull(JsonSerializer.Deserialize<Catalog>(json, ordinal));
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Catalog>($$$"""{"{{{name}}}":{"a":1,"a":2}}""", ordinal));
        }

        // The option is about properties, and a set is an array.
        Assert.Equal(["a"], JsonSerializer.Deserialize<Catalog>("""{"Set":["a","A"]}""", ignoreCase)!.Set!.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AComparerCanSeparateKeysThatTheirOwnEqualityTreatsAsTheSame(bool described)
    {
        const string Json = """{"a":1,"A":2,"a":3}""";
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = Resolver(new DefaultJsonTypeInfoResolver(), described),
            Converters =
            {
                new JsonReadOnlyValueDictionaryConverter<Code, int>(new ExactCodes()),
                new JsonReadOnlySortedValueDictionaryConverter<Code, int>(new ExactCodes()),
                new JsonReadOnlyValueSetConverter<Code>(new ExactCodes()),
            },
        };

        var map = JsonSerializer.Deserialize<ReadOnlyValueDictionary<Code, int>>(Json, options)!;
        var sorted = JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<Code, int>>(Json, options)!;
        var set = JsonSerializer.Deserialize<ReadOnlyValueSet<Code>>("""["a","A","a"]""", options)!;

        Assert.Equal((2, 3, 2), (map.Count, map[new("a")], map[new("A")]));
        Assert.Equal((2, 3, 2), (sorted.Count, sorted[new("a")], sorted[new("A")]));
        Assert.Equal(["a", "A"], set.Select(code => code.Text));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLastValueWinsForNumericKeysThatTheComparerTreatsAsEqual(bool described)
    {
        const string Json = """{"1":1,"11":2,"1":3}""";
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = Resolver(new DefaultJsonTypeInfoResolver(), described),
            Converters =
            {
                new JsonReadOnlyValueDictionaryConverter<int, int>(new LastDigit()),
                new JsonReadOnlySortedValueDictionaryConverter<int, int>(new LastDigit()),
            },
        };

        Assert.Equal([new(1, 3)], JsonSerializer.Deserialize<ReadOnlyValueDictionary<int, int>>(Json, options)!.ToArray());
        Assert.Equal([new(1, 3)], JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<int, int>>(Json, options)!.ToArray());
    }

    [Fact]
    public void AComparerSeesTheKeysThatTheCallersConverterReturns()
    {
        foreach (var options in new[] { s_identity, s_identityDescribed })
        {
            var items = JsonSerializer.Deserialize<ReadOnlyValueDictionary<string, int>>("""{"a":1,"b":5,"a":2}""", options)!;

            Assert.Equal([new("a", 2), new("b", 5)], items.ToArray());
            Assert.Equal(2, items[string.Intern("a")]);
        }
    }

    [Fact]
    public void StringKeysKeepTheNumberHandlingAndSharedReferencesOfTheirProperty()
    {
        foreach (var options in new[] { s_references, s_referencesIgnoreCase })
        {
            var node = new Node();

            var json = JsonSerializer.Serialize(new Graph { Node = node, Nodes = new([new("a", node)]), Totals = new([new("a", 42)]) }, options);
            Assert.Equal("""{"$id":"1","Node":{"$id":"2"},"Nodes":{"a":{"$ref":"2"}},"Totals":{"a":"42"}}""", json);
            var copy = JsonSerializer.Deserialize<Graph>(json, options)!;

            Assert.Same(copy.Node, copy.Nodes!["a"]);
            Assert.Equal(42, copy.Totals!["a"]);
        }
    }

    [Fact]
    public void ASchemaStillDescribesStringKeysAndSets()
    {
        foreach (var generated in new[] { false, true })
        {
            var options = Options(generated, described: true, StringComparer.OrdinalIgnoreCase);
            var map = options.GetJsonSchemaAsNode(typeof(Dictionary<string, int>));

            Assert.True(JsonNode.DeepEquals(map, options.GetJsonSchemaAsNode(typeof(ReadOnlyValueDictionary<string, int>))));
            Assert.True(JsonNode.DeepEquals(map, options.GetJsonSchemaAsNode(typeof(ReadOnlySortedValueDictionary<string, int>))));
            Assert.Equal(typeof(string), options.GetTypeInfo<ReadOnlyValueSet<string>>().ElementType);
        }
    }

    [Fact]
    public void OneConverterServesNestedCollectionsAndSeveralOptions()
    {
        var converter = new JsonReadOnlyValueSetConverter<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var options in new JsonSerializerOptions[] { new() { Converters = { converter } }, new(JsonSerializerDefaults.Web) { Converters = { converter } } })
        {
            var sets = JsonSerializer.Deserialize<ReadOnlyValueList<ReadOnlyValueSet<string>>>("""[["a"],["b"]]""", options)!;

            Assert.True(sets[0].IsSupersetOf(["A"]));
            Assert.True(sets[1].IsSupersetOf(["B"]));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AModifierCanChooseTheComparerOfOneProperty(bool described)
    {
        var sets = JsonSerializer.Deserialize<TwoSets>("""{"Exact":["a"],"Loose":["a"]}""", described ? s_looseDescribed : s_loose)!;

        Assert.False(sets.Exact.IsSupersetOf(["A"]));
        Assert.True(sets.Loose.IsSupersetOf(["A"]));
    }

    [Theory]
    [MemberData(nameof(Readers))]
    public void ANullOrDefaultComparerReadsAsTheDefaultConverterDoes(bool generated, bool described)
    {
        const string Json = """{"Map":{"a":1,"A":2,"a":3},"Sorted":{"b":1,"a":2},"Set":["a","A","a"]}""";
        var expected = JsonSerializer.Deserialize<Catalog>(Json)!;
        foreach (var explicitDefault in new[] { false, true })
        {
            var options = new JsonSerializerOptions
            {
                TypeInfoResolver = Resolver(generated ? CatalogJsonContext.Default : new DefaultJsonTypeInfoResolver(), described),
                Converters =
                {
                    new JsonReadOnlyValueDictionaryConverter<string, int>(explicitDefault ? EqualityComparer<string>.Default : null),
                    new JsonReadOnlySortedValueDictionaryConverter<string, int>(explicitDefault ? Comparer<string>.Default : null),
                    new JsonReadOnlyValueSetConverter<string>(explicitDefault ? EqualityComparer<string>.Default : null),
                },
            };

            Assert.Equal(expected, JsonSerializer.Deserialize<Catalog>(Json, options));
            Assert.Equal(new(null, null, null), JsonSerializer.Deserialize<Catalog>("""{"Map":null,"Sorted":null,"Set":null}""", options));
        }
    }

    private static JsonSerializerOptions Options(bool generated, bool described, StringComparer comparer, bool allowDuplicates = true)
    {
        return new()
        {
            TypeInfoResolver = Resolver(generated ? CatalogJsonContext.Default : new DefaultJsonTypeInfoResolver(), described),
            Converters =
            {
                new JsonReadOnlyValueDictionaryConverter<string, int>(comparer),
                new JsonReadOnlySortedValueDictionaryConverter<string, int>(comparer),
                new JsonReadOnlyValueSetConverter<string>(comparer),
            },
            AllowDuplicateProperties = allowDuplicates,

            // A buffer this small makes a stream stop and resume inside a collection.
            DefaultBufferSize = 1,
        };
    }

    private static IJsonTypeInfoResolver Resolver(IJsonTypeInfoResolver resolver, bool described)
    {
        return described ? resolver.WithValueCollections() : resolver;
    }

    private static IJsonTypeInfoResolver Loosen(IJsonTypeInfoResolver resolver)
    {
        return resolver.WithAddedModifier(static info =>
        {
            if (info.Type == typeof(TwoSets))
            {
                info.Properties.Single(property => property.Name == nameof(TwoSets.Loose)).CustomConverter =
                    new JsonReadOnlyValueSetConverter<string>(StringComparer.OrdinalIgnoreCase);
            }
        });
    }

    // Ignores case, and has no order of its own.
    [JsonConverter(typeof(CodeConverter))]
    private sealed class Code(string text) : IEquatable<Code>
    {
        public string Text => text;

        public bool Equals(Code? other) => string.Equals(text, other?.Text, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object? obj) => Equals(obj as Code);

        public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(text);
    }

    private sealed class CodeConverter : JsonConverter<Code>
    {
        public override Code Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => new(reader.GetString()!);

        public override void Write(Utf8JsonWriter writer, Code value, JsonSerializerOptions options)
            => writer.WriteStringValue(value.Text);

        public override Code ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => new(reader.GetString()!);

        public override void WriteAsPropertyName(Utf8JsonWriter writer, Code value, JsonSerializerOptions options)
            => writer.WritePropertyName(value.Text);
    }

    private sealed class ExactCodes : IEqualityComparer<Code>, IComparer<Code>
    {
        public int Compare(Code? x, Code? y) => string.CompareOrdinal(x?.Text, y?.Text);

        public bool Equals(Code? x, Code? y) => Compare(x, y) == 0;

        public int GetHashCode(Code obj) => StringComparer.Ordinal.GetHashCode(obj.Text);
    }

    private sealed class LastDigit : IEqualityComparer<int>, IComparer<int>
    {
        public int Compare(int x, int y) => (x % 10).CompareTo(y % 10);

        public bool Equals(int x, int y) => Compare(x, y) == 0;

        public int GetHashCode(int obj) => obj % 10;
    }

    // No public constructor of the base class takes a comparer.
    private sealed class LooseSet(IEnumerable<string> items)
        : ReadOnlyValueSet<string>(new HashSet<string>(items, StringComparer.OrdinalIgnoreCase), CollectionOwnership.Transfer);

    private sealed class InterningConverter : JsonConverter<string>
    {
        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => reader.GetString()!;

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
            => writer.WriteStringValue(value);

        public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => string.Intern(reader.GetString()!);

        public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
            => writer.WritePropertyName(value);
    }

    private sealed class Node;

    private sealed class Graph
    {
        public Node? Node { get; set; }

        public ReadOnlySortedValueDictionary<string, Node>? Nodes { get; set; }

        [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)]
        public ReadOnlyValueDictionary<string, int>? Totals { get; set; }
    }

    private sealed record TwoSets(ReadOnlyValueSet<string> Exact, ReadOnlyValueSet<string> Loose);
}

internal sealed record Catalog(
    ReadOnlyValueDictionary<string, int>? Map,
    ReadOnlySortedValueDictionary<string, int>? Sorted,
    ReadOnlyValueSet<string>? Set);

[JsonSerializable(typeof(Catalog))]
[JsonSerializable(typeof(Dictionary<string, int>))]
internal sealed partial class CatalogJsonContext : JsonSerializerContext;
