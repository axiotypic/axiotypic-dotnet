// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

public sealed class NullableItemJsonTests
{
    private const string CollectionsJson =
        """{"List":[1,null],"Set":[1,null],"Keyed":[1,null],"Dictionary":{"a":1,"b":null},"Sorted":{"a":1,"b":null}}""";

    [Fact]
    public void AGeneratedContextNeedsNoEntryForANullableBuiltInItem()
    {
        var json = """
            {
              "Booleans": [true, null],
              "Characters": ["a", null],
              "Bytes": [1, null],
              "SignedBytes": [-1, null],
              "Shorts": [-2, null],
              "UnsignedShorts": [2, null],
              "Integers": [-3, null],
              "UnsignedIntegers": [3, null],
              "Longs": [-4, null],
              "UnsignedLongs": [4, null],
              "HugeIntegers": [-170141183460469231731687303715884105728, null],
              "UnsignedHugeIntegers": [340282366920938463463374607431768211455, null],
              "Halves": [0.5, null],
              "BrainFloats": [0.25, null],
              "Singles": [1.5, null],
              "Doubles": [2.5, null],
              "Decimals": [3.10, null],
              "ShortDecimals": [1.234567, null],
              "MediumDecimals": [1.234567890123456, null],
              "LongDecimals": [1.234567890123456789012345678901234, null],
              "Guids": ["0f8fad5b-d9cb-469f-a165-70867728950e", null],
              "DateTimes": ["2026-12-29T14:30:00Z", null],
              "Offsets": ["2026-12-29T14:30:00-05:00", null],
              "Dates": ["2026-12-29", null],
              "Times": ["14:30:00", null],
              "Durations": ["1.02:03:04", null],
              "Elements": [{"a":[1]}, null]
            }
            """;
        json = JsonSerializer.Serialize(JsonElement.Parse(json));

        var items = JsonSerializer.Deserialize(json, NullableItemJsonContext.Default.NullableBuiltInItems)!;

        Assert.Equal([true, null], items.Booleans);
        Assert.Equal([-3, null], items.Integers);
        Assert.Equal([3.10m, null], items.Decimals);
        Assert.Equal([new DateOnly(2026, 12, 29), null], items.Dates);
        Assert.Equal(json, JsonSerializer.Serialize(items, NullableItemJsonContext.Default.NullableBuiltInItems));
    }

    [Fact]
    public void EveryBuiltInValueTypeIsTestedAsANullableItem()
    {
        var context = typeof(ReadOnlyValueCollection<>).Assembly.GetType(
            "Axiotypic.Collections.Generic.CollectionJsonContext", throwOnError: true)!;
        var builtIn = context.GetCustomAttributesData()
            .Where(attribute => attribute.AttributeType == typeof(JsonSerializableAttribute))
            .Select(attribute => (Type)attribute.ConstructorArguments[0].Value!)
            .Where(type => type.IsValueType)
            .Select(type => Nullable.GetUnderlyingType(type) ?? type);
        var tested = typeof(NullableBuiltInItems).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => Nullable.GetUnderlyingType(property.PropertyType.GenericTypeArguments[0])!);

        Assert.Equal(builtIn.Select(type => type.Name).Distinct().Order(), tested.Select(type => type.Name).Order());
    }

    [Fact]
    public void EveryCollectionWritesNullableItems()
    {
        var entries = new Dictionary<string, int?> { ["a"] = 1, ["b"] = null };
        var items = new NullableItemCollections([1, null], [1, null], new([1, null]), new(entries), new(entries));

        Assert.Equal(CollectionsJson, JsonSerializer.Serialize(items, NullableItemJsonContext.Default.NullableItemCollections));
    }

    [Fact]
    public void EveryCollectionReadsNullableItems()
    {
        var items = JsonSerializer.Deserialize(CollectionsJson, NullableItemJsonContext.Default.NullableItemCollections)!;

        Assert.Equal([1, null], items.List);
        Assert.Equal([1, null], items.Set);
        Assert.Equal([1, null], items.Keyed);
        Assert.Equal([new("a", 1), new("b", null)], items.Dictionary);
        Assert.Equal([new("a", 1), new("b", null)], items.Sorted);
    }

    public static TheoryData<Type, Type> SameSchema => new(
        typeof(NullableBuiltInItems).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => (property.PropertyType, property.PropertyType.GenericTypeArguments[0].MakeArrayType()))
            .Concat(
            [
                (typeof(ReadOnlyValueSet<int?>), typeof(HashSet<int?>)),
                (typeof(NullableKeyedCollection), typeof(List<int?>)),
                (typeof(ReadOnlyValueDictionary<string, int?>), typeof(Dictionary<string, int?>)),
                (typeof(ReadOnlySortedValueDictionary<string, int?>), typeof(SortedDictionary<string, int?>)),
            ]));

    [Theory]
    [MemberData(nameof(SameSchema))]
    public void ASchemaNamesTheTypeOfAnUnlistedNullableItem(Type collection, Type framework)
    {
        var expected = JsonSerializerOptions.Default.GetJsonSchemaAsNode(framework);
        var options = new JsonSerializerOptions { TypeInfoResolver = NullableItemJsonContext.Default.WithValueCollections() };
        var actual = options.GetJsonSchemaAsNode(collection);

        Assert.True(JsonNode.DeepEquals(expected, actual), actual.ToJsonString());
    }

    [Fact]
    public void TheResolverKeepsTheJsonOfNullableItems()
    {
        var options = new JsonSerializerOptions { TypeInfoResolver = NullableItemJsonContext.Default.WithValueCollections() };

        var items = JsonSerializer.Deserialize<NullableItemCollections>(CollectionsJson, options)!;
        var error = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<NullableItemCollections>("""{"List":[1,null,"x"]}""", options));

        Assert.Equal([1, null], items.List);
        Assert.Equal(CollectionsJson, JsonSerializer.Serialize(items, options));
        Assert.Equal("$.List[2]", error.Path);
    }

    [Fact]
    public void AnErrorPathNamesTheNullableItem()
    {
        var error = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize("""[1,null,"x"]""", NullableItemJsonContext.Default.ReadOnlyValueCollectionNullableInt32));

        Assert.Equal("$[2]", error.Path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NullableItemsRespectTheCallersOptions(bool describe)
    {
        IJsonTypeInfoResolver resolver = NullableItemJsonContext.Default;
        resolver = describe ? resolver.WithValueCollections() : resolver;
        var numbers = new JsonSerializerOptions
        {
            TypeInfoResolver = resolver,
            NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString
        };
        Check("""["1",null]""", [1, null], numbers);

        var item = new JsonSerializerOptions { TypeInfoResolver = resolver };
        item.Converters.Add(new HexConverter());
        Check("""["ff",null]""", [255, null], item);

        var nullableItem = new JsonSerializerOptions { TypeInfoResolver = resolver };
        nullableItem.Converters.Add(new DashConverter());
        Check("""["-",7]""", [null, 7], nullableItem);

        static void Check(string json, int?[] expected, JsonSerializerOptions options)
        {
            var items = JsonSerializer.Deserialize<ReadOnlyValueCollection<int?>>(json, options)!;
            Assert.Equal(expected, items);
            Assert.Equal(json, JsonSerializer.Serialize(items, options));
        }
    }

    [Fact]
    public void NumberHandlingOnAPropertyAppliesToNullableItems()
    {
        const string Json = """{"List":["1",null],"Dictionary":{"a":"1","b":null}}""";
        var options = new JsonSerializerOptions { TypeInfoResolver = NullableItemJsonContext.Default.WithValueCollections() };

        var items = JsonSerializer.Deserialize<NullableNumbersAsText>(Json, options)!;

        Assert.Equal([1, null], items.List);
        Assert.Equal([new("a", 1), new("b", null)], items.Dictionary);
        Assert.Equal(Json, JsonSerializer.Serialize(items, options));
    }

    private sealed class HexConverter : JsonConverter<int>
    {
        public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            return int.Parse(reader.GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value.ToString("x", CultureInfo.InvariantCulture));
        }
    }

    // Writes a missing item as a dash, so it must replace the converter for the nullable type itself.
    private sealed class DashConverter : JsonConverter<int?>
    {
        public override bool HandleNull => true;

        public override int? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            return reader.TokenType == JsonTokenType.String ? null : reader.GetInt32();
        }

        public override void Write(Utf8JsonWriter writer, int? value, JsonSerializerOptions options)
        {
            if (value is { } number)
            {
                writer.WriteNumberValue(number);
            }
            else
            {
                writer.WriteStringValue("-");
            }
        }
    }
}

// The context below must not list a nullable type or its underlying type. That is what these tests check.
internal sealed record NullableBuiltInItems(
    ReadOnlyValueCollection<bool?> Booleans,
    ReadOnlyValueCollection<char?> Characters,
    ReadOnlyValueCollection<byte?> Bytes,
    ReadOnlyValueCollection<sbyte?> SignedBytes,
    ReadOnlyValueCollection<short?> Shorts,
    ReadOnlyValueCollection<ushort?> UnsignedShorts,
    ReadOnlyValueCollection<int?> Integers,
    ReadOnlyValueCollection<uint?> UnsignedIntegers,
    ReadOnlyValueCollection<long?> Longs,
    ReadOnlyValueCollection<ulong?> UnsignedLongs,
    ReadOnlyValueCollection<Int128?> HugeIntegers,
    ReadOnlyValueCollection<UInt128?> UnsignedHugeIntegers,
    ReadOnlyValueCollection<Half?> Halves,
    ReadOnlyValueCollection<BFloat16?> BrainFloats,
    ReadOnlyValueCollection<float?> Singles,
    ReadOnlyValueCollection<double?> Doubles,
    ReadOnlyValueCollection<decimal?> Decimals,
    ReadOnlyValueCollection<Decimal32?> ShortDecimals,
    ReadOnlyValueCollection<Decimal64?> MediumDecimals,
    ReadOnlyValueCollection<Decimal128?> LongDecimals,
    ReadOnlyValueCollection<Guid?> Guids,
    ReadOnlyValueCollection<DateTime?> DateTimes,
    ReadOnlyValueCollection<DateTimeOffset?> Offsets,
    ReadOnlyValueCollection<DateOnly?> Dates,
    ReadOnlyValueCollection<TimeOnly?> Times,
    ReadOnlyValueCollection<TimeSpan?> Durations,
    ReadOnlyValueCollection<JsonElement?> Elements);

internal sealed record NullableItemCollections(
    ReadOnlyValueCollection<int?> List,
    ReadOnlyValueSet<int?> Set,
    NullableKeyedCollection Keyed,
    ReadOnlyValueDictionary<string, int?> Dictionary,
    ReadOnlySortedValueDictionary<string, int?> Sorted);

internal sealed record NullableNumbersAsText(
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] ReadOnlyValueCollection<int?> List,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] ReadOnlyValueDictionary<string, int?> Dictionary);

[JsonConverter(typeof(JsonKeyedValueCollectionConverter<NullableKeyedCollection, string, int?>))]
internal sealed class NullableKeyedCollection : ReadOnlyKeyedValueCollection<string, int?>
{
    public NullableKeyedCollection()
    {
    }

    public NullableKeyedCollection(IEnumerable<int?> list) : base(list)
    {
    }

    protected override string GetKeyForItem(int? item)
    {
        return item?.ToString(CultureInfo.InvariantCulture) ?? "none";
    }
}

[JsonSerializable(typeof(NullableBuiltInItems))]
[JsonSerializable(typeof(NullableItemCollections))]
[JsonSerializable(typeof(NullableNumbersAsText))]
internal sealed partial class NullableItemJsonContext : JsonSerializerContext;
