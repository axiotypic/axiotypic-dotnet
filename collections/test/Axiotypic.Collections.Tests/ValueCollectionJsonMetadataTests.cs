// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Text;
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

    private static readonly JsonSerializerOptions s_uniqueGenerated = new(s_generated) { AllowDuplicateProperties = false };

    // A buffer this small makes a stream stop and resume inside a dictionary.
    private static readonly JsonSerializerOptions s_buffered = new(s_reflection) { DefaultBufferSize = 1 };

    private static readonly JsonSerializerOptions s_uniqueConverted = new() { AllowDuplicateProperties = false };

    private static readonly JsonSerializerOptions s_camelCase = new(s_reflection) { DictionaryKeyPolicy = JsonNamingPolicy.CamelCase };

    private static readonly JsonSerializerOptions s_upperCase = new(s_reflection) { Converters = { new UpperCaseConverter() } };

    private static readonly JsonSerializerOptions s_objectKeys = new(s_reflection) { Converters = { new ObjectConverter() } };

    private static readonly JsonSerializerOptions s_faultyKeys = new(s_reflection) { Converters = { new FaultyConverter() } };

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

    // The composed and decomposed forms of an accented e are different JSON names, but this culture sorts them as the same key.
    [Theory]
    [InlineData("""{"Sorted":{"\u00e9":{"Id":1},"e\u0301":{"Id":2},"\u00e9":{"Id":3}}}""", "\u00e9", "3")]
    [InlineData("""{"Sorted":{"e\u0301":{"Id":1},"\u00e9":{"Id":2},"e\u0301":{"Id":3},"\u00e9":{"Id":4}}}""", "\u00e9", "4")]
    [InlineData("""{"Sorted":{"b":{"Id":1},"\u00e9":{"Id":2},"b":{"Id":3},"e\u0301":{"Id":4},"a":{"Id":5},"b":null}}""", "a b \u00e9", "5 null 4")]
    public async Task EveryReaderKeepsTheLastValueOfASortedKey(string json, string keys, string values)
    {
        ArgumentNullException.ThrowIfNull(keys);
        Assert.SkipUnless(CultureInfo.GetCultures(CultureTypes.SpecificCultures).Length > 1, "Needs culture data.");
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Assert.SkipUnless(Comparer<string>.Default.Compare("\u00e9", "e\u0301") == 0, "This culture data orders the two names.");
            await AssertLastValues(json, keys, values);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [InlineData("""{"Sorted":{"b":{"Id":1},"a":{"Id":2}}}""", "a b", "2 1")]
    [InlineData("""{"Sorted":{"a":{"Id":1},"a":{"Id":2}}}""", "a", "2")]
    public Task EveryReaderKeepsDistinctNamesAndTheLastOfAnExactRepeat(string json, string keys, string values)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return AssertLastValues(json, keys, values);
    }

    private static async Task AssertLastValues(string json, string keys, string values)
    {
        foreach (var options in new[] { JsonSerializerOptions.Default, s_reflection, s_generated, s_buffered })
        {
            var items = JsonSerializer.Deserialize<Order>(json, options)!.Sorted!;

            Assert.Equal(values, string.Join(' ', items.Values.Select(line => line?.Id.ToString(CultureInfo.InvariantCulture) ?? "null")));
            Assert.All(keys.Split(' '), key => Assert.True(items.ContainsKey(key)));
            // The names are those in the JSON, with nothing added.
            Assert.All(items.Keys, key => Assert.Contains(key.Normalize(), keys.Split(' ')));

            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            var streamed = await JsonSerializer.DeserializeAsync<Order>(stream, options, TestContext.Current.CancellationToken).ConfigureAwait(false);
            Assert.Equal(items, streamed!.Sorted);
        }
    }

    [Theory]
    [InlineData("""{"Sorted":{"\u00e9":{"Id":1},"e\u0301":{"Id":2}}}""")]
    [InlineData("""{"Sorted":{"\u00e9":{"Id":1},"e\u0301":{"Id":2},"\u00e9":{"Id":3}}}""")]
    public void EveryReaderRejectsNamesThatSortAsEqualIfDuplicatesAreNotAllowed(string json)
    {
        Assert.SkipUnless(CultureInfo.GetCultures(CultureTypes.SpecificCultures).Length > 1, "Needs culture data.");
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Assert.SkipUnless(Comparer<string>.Default.Compare("\u00e9", "e\u0301") == 0, "This culture data orders the two names.");
            AssertRejected(json);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void EveryReaderRejectsAnExactRepeatIfDuplicatesAreNotAllowed()
    {
        const string Json = """{"Sorted":{"a":{"Id":1},"a":{"Id":2},"b":{"Id":3}}}""";
        AssertRejected(Json);

        // The resolver stops at the repeat, before it reads the next name.
        Assert.Equal("$.Sorted.a", Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Order>(Json, s_unique)).Path);
    }

    [Fact]
    public void AManyTimesRepeatedNameStaysInOrder()
    {
        Assert.SkipUnless(CultureInfo.GetCultures(CultureTypes.SpecificCultures).Length > 1, "Needs culture data.");
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Assert.SkipUnless(Comparer<string>.Default.Compare("\u00e9", "e\u0301") == 0, "This culture data orders the two names.");

            // A 16-bit mark would come round again after the other name and put the last value back among the first ones.
            var repeats = string.Join(',', Enumerable.Repeat("\"\u00e9\":1", ushort.MaxValue + 1));
            var json = $"{{{repeats},\"e\u0301\":2,{repeats},\"\u00e9\":3}}";

            var items = JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>(json, s_reflection)!;

            Assert.Equal(3, Assert.Single(items).Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void AFaultInTheCallersKeyConverterNamesThatConverter()
    {
        var items = new ReadOnlySortedValueDictionary<string, int>(new Dictionary<string, int> { ["a"] = 1 });
        var read = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>("""{"a":1}""", s_faultyKeys));
        var write = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(items, s_faultyKeys));

        Assert.Contains(nameof(FaultyConverter), read.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(FaultyConverter), write.Message, StringComparison.Ordinal);
        _ = Assert.Throws<ArgumentNullException>(() => JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>("""{"null":1}""", s_faultyKeys));
    }

    [Fact]
    public void ATypeThatHoldsASortedDictionaryKeepsItsGeneratedWriter()
    {
        // The serializer makes this choice when it configures a contract, and only read-only options return a configured one.
        // Reading or writing JSON makes the shared options read-only, so new ones keep the result independent of the other tests.
        var options = new JsonSerializerOptions(s_generated);
        options.MakeReadOnly();

        // The serializer reports this choice only inside. It depends on the resolver that each contract names, keys included.
        var info = options.GetTypeInfo<Order>();
        var usesWriter = typeof(JsonTypeInfo).GetProperty("CanUseSerializeHandler", BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.NotNull(usesWriter);
        Assert.Equal(true, usesWriter.GetValue(info));
    }

    private static void AssertRejected(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Order>(json, s_uniqueConverted));
        foreach (var options in new[] { s_unique, s_uniqueGenerated })
        {
            var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Order>(json, options));

            Assert.StartsWith("$.Sorted", error.Path, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("""{"prefixABCD":1,"prefixEFGH":2}""")]
    [InlineData("""{"a":1}""")]
    [InlineData("""{"":1,"abcd":2}""")]
    public void ASortedDictionaryKeepsWholeNamesFromAConverterForObjects(string json)
    {
        var items = JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>(json, s_objectKeys)!;

        Assert.Equal(json, JsonSerializer.Serialize(items, s_reflection));
    }

    [Fact]
    public void ASortedDictionaryUsesTheKeyPolicyAndTheCallersKeyConverter()
    {
        var items = new ReadOnlySortedValueDictionary<string, int>(new Dictionary<string, int> { ["Ab"] = 1 });

        Assert.Equal("""{"ab":1}""", JsonSerializer.Serialize(items, s_camelCase));
        Assert.Equal("""{"_Ab":1}""", JsonSerializer.Serialize(items, s_upperCase));
        Assert.Equal("AB", Assert.Single(JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>("""{"ab":1}""", s_upperCase)!).Key);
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

    // System.Text.Json accepts a converter for objects that says it can convert strings.
    private sealed class ObjectConverter : JsonConverter<object>
    {
        public override bool CanConvert(Type typeToConvert) => typeToConvert == typeof(string);

        public override object Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => reader.GetString()!;

        public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
            => writer.WriteStringValue((string)value);

        public override object ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => reader.GetString()!;

        public override void WriteAsPropertyName(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
            => writer.WritePropertyName((string)value);
    }

    private sealed class FaultyConverter : JsonConverter<string>
    {
        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
            => throw new NotSupportedException();

        public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var name = reader.GetString()!;
            return name == "null" ? null! : reader.Read() ? name : "";
        }

        public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            // Writes no name.
        }
    }

    private sealed class UpperCaseConverter : JsonConverter<string>
    {
        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => reader.GetString()!;

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
            => writer.WriteStringValue(value);

        public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => reader.GetString()!.ToUpperInvariant();

        public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
            => writer.WritePropertyName($"_{value}");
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
