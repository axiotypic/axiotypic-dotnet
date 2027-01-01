// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Values.Text.Json.Serialization;
using Axiotypic.Values.Units;

namespace Axiotypic.Values;

/// <summary>
/// Checks that a JSON converter writes a default value only if it can read it back.
/// </summary>
public sealed class UninitializedJsonTests
{
    [Fact]
    public void Each_number_converter_refuses_a_zero_value_or_key_that_it_would_not_read()
    {
        AssertRefusesZero(new JsonByteValueConverter<Positive<byte>>());
        AssertRefusesZero(new JsonSByteValueConverter<Positive<sbyte>>());
        AssertRefusesZero(new JsonInt16ValueConverter<Positive<short>>());
        AssertRefusesZero(new JsonInt32ValueConverter<Positive<int>>());
        AssertRefusesZero(new JsonInt64ValueConverter<Positive<long>>());
        AssertRefusesZero(new JsonUInt16ValueConverter<Positive<ushort>>());
        AssertRefusesZero(new JsonUInt32ValueConverter<Positive<uint>>());
        AssertRefusesZero(new JsonUInt64ValueConverter<Positive<ulong>>());
        AssertRefusesZero(new JsonSingleValueConverter<Positive<float>>());
        AssertRefusesZero(new JsonDoubleValueConverter<Positive<double>>());
        AssertRefusesZero(new JsonDecimalValueConverter<Positive<decimal>>());
    }

    private static void AssertRefusesZero<T>(JsonConverter<Positive<T>> converter)
        where T : struct, INumber<T>
    {
        var options = new JsonSerializerOptions { Converters = { converter } };

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Positive<T>>("0", options));
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(default(Positive<T>), options));

        var seven = new Positive<T>(T.CreateChecked(7));
        Assert.Equal("7", JsonSerializer.Serialize(seven, options));
        Assert.Equal(seven, JsonSerializer.Deserialize<Positive<T>>("7", options));

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Positive<T>, int>>("""{"0":1}""", options));
        _ = Assert.Throws<InvalidOperationException>(
            () => JsonSerializer.Serialize(new Dictionary<Positive<T>, int> { [default] = 1 }, options));

        var counts = new Dictionary<Positive<T>, int> { [seven] = 1 };
        Assert.Equal("""{"7":1}""", JsonSerializer.Serialize(counts, options));
        Assert.Equal(counts, JsonSerializer.Deserialize<Dictionary<Positive<T>, int>>("""{"7":1}""", options));
    }

    [Fact]
    public void The_converter_with_number_keys_refuses_a_zero_key_that_it_would_not_read()
    {
        var options = new JsonSerializerOptions { Converters = { new JsonUInt64ValueConverter<Positive<ulong>>() } };

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Positive<ulong>, int>>("""{"0":1}""", options));
        _ = Assert.Throws<InvalidOperationException>(
            () => JsonSerializer.Serialize(new Dictionary<Positive<ulong>, int> { [default] = 1 }, options));
        Assert.Equal("""{"7":1}""", JsonSerializer.Serialize(new Dictionary<Positive<ulong>, int> { [new(7)] = 1 }, options));
    }

    [Fact]
    public void Dates_ages_and_quantities_read_back_their_defaults()
    {
        AssertReadsBack(default(YearDate), "\"\"");
        AssertReadsBack(default(DateMonthOnly), "\"0001-01\"");
        AssertReadsBack(default(AgeInMonths), "\"0:0\"");
        AssertReadsBack(default(Volume), "\"\"");
        AssertReadsBack(Volume.Liter(0), "\"0 L\"");
        AssertReadsBack(default(Length), JsonSerializer.Serialize(Length.FromMillimeters(0)));
        AssertReadsBack(default(Mass), JsonSerializer.Serialize(Mass.FromGrams(0)));

        // A volume of zero has a unit, so it is not the default.
        Assert.NotEqual(default, Volume.Liter(0));
        Assert.Null(default(Volume).Units);
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"  \"")]
    public void Ages_months_lengths_and_masses_refuse_blank_json(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AgeInMonths>(json));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DateMonthOnly>(json));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Length>(json));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Mass>(json));
    }

    private static void AssertReadsBack<T>(T value, string json)
    {
        Assert.Equal(json, JsonSerializer.Serialize(value));
        Assert.Equal(value, JsonSerializer.Deserialize<T>(json));
    }

    [Fact]
    public void A_type_that_parses_the_text_of_its_default_still_writes_it()
    {
        AssertReadsBack(default(CharsOrNone), "\"none\"");
        AssertReadsBack(default(BytesOrNone), "\"none\"");
        AssertReadsBack(new Dictionary<CharsOrNone, int> { [default] = 1 }, """{"none":1}""");
        AssertReadsBack(new Dictionary<BytesOrNone, int> { [default] = 1 }, """{"none":1}""");
        AssertReadsBack(CharsOrNone.FromValue(4), "\"4\"");
        AssertReadsBack(BytesOrNone.FromValue(4), "\"4\"");
    }

    [Fact]
    public void A_default_that_only_the_wrapped_type_rejects_is_refused()
    {
        Assert.True(CharsCategory.IsValidValue(Tag.Empty));
        AssertRefusesDefault<CharsCategory>();
        AssertRefusesDefault<BytesCategory>();
        AssertReadsBack(CharsCategory.FromValue(new Tag("a-tag")), "\"a-tag\"");
        AssertReadsBack(BytesCategory.FromValue(new Tag("a-tag")), "\"a-tag\"");
    }

    private static void AssertRefusesDefault<T>() where T : struct
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<T>("\"\""));
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(default(T)));
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(new Dictionary<T, int> { [default] = 1 }));
    }

    [Fact]
    public void Each_named_converter_refuses_an_empty_value_and_key()
    {
        AssertRefusesEmpty(JsonStringTagConverter.Default);
        AssertRefusesEmpty(JsonStringIdentifierConverter.Default);
        AssertRefusesEmpty(JsonStringLabelConverter.Default);
    }

    private static void AssertRefusesEmpty<T>(JsonConverter<T> converter) where T : struct
    {
        var options = new JsonSerializerOptions { Converters = { converter } };
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(default(T), options));
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(new Dictionary<T, int> { [default] = 1 }, options));
    }

    [Fact]
    public void A_derived_converter_can_read_and_write_empty_text()
    {
        var options = new JsonSerializerOptions { Converters = { new EmptyTagConverter() } };

        Assert.Equal("\"\"", JsonSerializer.Serialize(Tag.Empty, options));
        Assert.Equal(Tag.Empty, JsonSerializer.Deserialize<Tag>("\"\"", options));
        Assert.Equal("""{"":1}""", JsonSerializer.Serialize(new Dictionary<Tag, int> { [Tag.Empty] = 1 }, options));
        Assert.Equal(new Tag("a-tag"), JsonSerializer.Deserialize<Tag>("\"a-tag\"", options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Tag>("\"two words\"", options));
    }

    // The example in the README of Axiotypic.Values.
    private sealed class EmptyTagConverter : JsonStringTagConverter
    {
        protected override bool TryParse(ReadOnlySpan<char> data, out Tag value)
        {
            value = Tag.Empty;
            return data.IsEmpty || base.TryParse(data, out value);
        }
    }

    private readonly record struct Positive<T>(T Number) : IValue<Positive<T>, T>
        where T : struct, INumber<T>
    {
        public static int MaxSerializedCharLength => 32;

        public static bool IsValidValue(T value) => value > T.Zero;

        public static bool TryFromValue(T value, out Positive<T> result)
        {
            result = IsValidValue(value) ? new(value) : default;
            return IsValidValue(value);
        }

        static T IConvertibleTo<Positive<T>, T>.ConvertTo(Positive<T> value) => value.Number;

        static explicit ITryConvertibleFrom<Positive<T>, T>.operator Positive<T>(T value)
            => TryFromValue(value, out var result) ? result : throw new ArgumentOutOfRangeException(nameof(value));

        public string ToString(string? format, IFormatProvider? formatProvider) => Number.ToString(format, formatProvider);

        public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
            => Number.TryFormat(destination, out charsWritten, format, provider);

        public static Positive<T> Parse(string s, IFormatProvider? provider) => new(T.Parse(s, provider));

        public static Positive<T> Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => new(T.Parse(s, provider));

        public static bool TryParse(string? s, IFormatProvider? provider, out Positive<T> result)
            => TryParse(s.AsSpan(), provider, out result);

        public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Positive<T> result)
        {
            result = default;
            return T.TryParse(s, provider, out var value) && TryFromValue(value, out result);
        }
    }
}

// These write a rejected default as "none", and read it.
[EquatableValue(MaxSerializedCharLength = 11, Json = ValueJson.String)]
internal readonly partial struct CharsOrNone : IEquatableValue<CharsOrNone, int>
{
    public static bool IsValidValue(int value) => value > 0;

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
        => UnguardedText.TryFormat(_value, destination, out charsWritten, format, provider);

    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out CharsOrNone result)
    {
        result = default;
        return s is "none" || (int.TryParse(s, provider, out var value) && TryFromValue(value, out result));
    }
}

[EquatableValue(MaxSerializedCharLength = 11, Json = ValueJson.String)]
internal readonly partial struct BytesOrNone : IEquatableValue<BytesOrNone, int>, IUtf8SpanSerializable<BytesOrNone>
{
    public static int MaxSerializedByteLength => 11;

    public static bool IsValidValue(int value) => value > 0;

    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        if (_value != 0)
        {
            return _value.TryFormat(utf8Destination, out bytesWritten, format, provider);
        }

        var success = "none"u8.TryCopyTo(utf8Destination);
        bytesWritten = success ? 4 : 0;
        return success;
    }

    public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out BytesOrNone result)
    {
        result = default;
        return utf8Text.SequenceEqual("none"u8) || (int.TryParse(utf8Text, provider, out var value) && TryFromValue(value, out result));
    }
}

// These accept every tag, but no tag can be read from the text of Tag.Empty.
[EquatableValue(MaxSerializedCharLength = 100, Json = ValueJson.String)]
internal readonly partial struct CharsCategory : IEquatableValue<CharsCategory, Tag>
{
    public static bool IsValidValue(Tag value) => true;
}

[EquatableValue(MaxSerializedCharLength = 100, Json = ValueJson.String)]
internal readonly partial struct BytesCategory : IEquatableValue<BytesCategory, Tag>, IUtf8SpanSerializable<BytesCategory>
{
    public static int MaxSerializedByteLength => 100;

    public static bool IsValidValue(Tag value) => true;
}
