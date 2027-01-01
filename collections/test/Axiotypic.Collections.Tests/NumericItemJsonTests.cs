// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

// .NET 11 added these number types. System.Text.Json has a converter for each.
public sealed class NumericItemJsonTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AContextThatListsOnlyTheCollectionReadsAndWritesItsNumbers(bool describe)
    {
        var options = CreateOptions(describe);

        RoundTrip("-1.5", (BFloat16)(-1.5f), options);
        RoundTrip("-1.234567", Decimal32.Parse("-1.234567", CultureInfo.InvariantCulture), options);
        RoundTrip("-1.234567890123456", Decimal64.Parse("-1.234567890123456", CultureInfo.InvariantCulture), options);
        RoundTrip("-1.234567890123456789012345678901234",
            Decimal128.Parse("-1.234567890123456789012345678901234", CultureInfo.InvariantCulture), options);

        static void RoundTrip<T>(string json, T value, JsonSerializerOptions options) where T : struct
        {
            Check<ReadOnlyValueCollection<T>>($"[{json}]", [value], options);
            Check<ReadOnlyValueCollection<T?>>($"[{json},null]", [value, null], options);
            Check($$"""{"{{json}}":{{json}}}""", new ReadOnlyValueDictionary<T, T>(new Dictionary<T, T> { [value] = value }), options);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheNumbersRespectTheCallersOptions(bool describe)
    {
        var text = CreateOptions(describe);
        text.NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString;
        Check<ReadOnlyValueCollection<Decimal64>>("""["1.5"]""", [(Decimal64)1.5m], text);
        Check<ReadOnlyValueCollection<Decimal64?>>("""["1.5",null]""", [(Decimal64)1.5m, null], text);

        var named = CreateOptions(describe);
        named.NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals;
        Check<ReadOnlyValueCollection<BFloat16>>("""["NaN","-Infinity"]""", [BFloat16.NaN, BFloat16.NegativeInfinity], named);
        Check<ReadOnlyValueCollection<Decimal64?>>("""["NaN",null]""", [Decimal64.NaN, null], named);

        var custom = CreateOptions(describe);
        custom.Converters.Add(new PercentConverter());
        Check<ReadOnlyValueCollection<Decimal64>>("""["50%"]""", [(Decimal64)50m], custom);
        Check<ReadOnlyValueCollection<Decimal64?>>("""["50%",null]""", [(Decimal64)50m, null], custom);
    }

    private static void Check<TCollection>(string json, TCollection expected, JsonSerializerOptions options)
    {
        Assert.Equal(expected, JsonSerializer.Deserialize<TCollection>(json, options));
        Assert.Equal(json, JsonSerializer.Serialize(expected, options));
    }

    private static JsonSerializerOptions CreateOptions(bool describe)
    {
        IJsonTypeInfoResolver resolver = NumericItemJsonContext.Default;
        return new() { TypeInfoResolver = describe ? resolver.WithValueCollections() : resolver };
    }

    private sealed class PercentConverter : JsonConverter<Decimal64>
    {
        public override Decimal64 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            return Decimal64.Parse(reader.GetString()!.TrimEnd('%'), CultureInfo.InvariantCulture);
        }

        public override void Write(Utf8JsonWriter writer, Decimal64 value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture) + "%");
        }
    }
}

// The context must not list a number type or its nullable form. That is what these tests check.
[JsonSerializable(typeof(ReadOnlyValueCollection<BFloat16>))]
[JsonSerializable(typeof(ReadOnlyValueCollection<BFloat16?>))]
[JsonSerializable(typeof(ReadOnlyValueDictionary<BFloat16, BFloat16>))]
[JsonSerializable(typeof(ReadOnlyValueCollection<Decimal32>))]
[JsonSerializable(typeof(ReadOnlyValueCollection<Decimal32?>))]
[JsonSerializable(typeof(ReadOnlyValueDictionary<Decimal32, Decimal32>))]
[JsonSerializable(typeof(ReadOnlyValueCollection<Decimal64>))]
[JsonSerializable(typeof(ReadOnlyValueCollection<Decimal64?>))]
[JsonSerializable(typeof(ReadOnlyValueDictionary<Decimal64, Decimal64>))]
[JsonSerializable(typeof(ReadOnlyValueCollection<Decimal128>))]
[JsonSerializable(typeof(ReadOnlyValueCollection<Decimal128?>))]
[JsonSerializable(typeof(ReadOnlyValueDictionary<Decimal128, Decimal128>))]
internal sealed partial class NumericItemJsonContext : JsonSerializerContext;
