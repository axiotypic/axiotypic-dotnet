// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Values.TestValues;
using Axiotypic.Values.Text.Json.Serialization;
using Axiotypic.Values.Units;

namespace Axiotypic.Values;

/// <summary>
/// Verifies the converters selected by <see cref="ValueAttribute.Json"/>.
/// </summary>
public class ValueJsonTests
{
    public static TheoryData<Type, Type> Converters => new()
    {
        { typeof(AgreementLevel), typeof(JsonInt32ValueConverter<AgreementLevel>) },
        { typeof(BinaryInt32Value), typeof(JsonInt32ValueConverter<BinaryInt32Value>) },
        { typeof(TrafficLight), typeof(JsonSpanSerializableValueConverter<TrafficLight, AsciiString>) },
        { typeof(UInt16Value), typeof(JsonUInt16ValueConverter<UInt16Value>) },
        { typeof(OneBasedIndex), typeof(JsonInt32ValueConverter<OneBasedIndex>) },
    };

    [Theory]
    [MemberData(nameof(Converters))]
    public void Generated_attribute_names_the_expected_converter(Type valueType, Type converterType)
    {
        var attribute = valueType.GetCustomAttribute<JsonConverterAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(converterType, attribute.ConverterType);
    }

    [Fact]
    public void Number_form_round_trips()
    {
        Assert.Equal("1", JsonSerializer.Serialize(AgreementLevel.Agree));
        Assert.Equal("-2", JsonSerializer.Serialize(AgreementLevel.DisagreeStrongly));
        Assert.Equal(AgreementLevel.DisagreeStrongly, JsonSerializer.Deserialize<AgreementLevel>("-2"));
        var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AgreementLevel>("987654321"));
        Assert.DoesNotContain("987654321", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void String_form_round_trips()
    {
        Assert.Equal("\"amber\"", JsonSerializer.Serialize(TrafficLight.Amber));
        Assert.Equal(TrafficLight.Green, JsonSerializer.Deserialize<TrafficLight>("\"green\""));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<TrafficLight>("\"blue\""));
    }

    [Fact]
    public void Each_number_type_round_trips_its_limits_and_rejects_other_values()
    {
        Check((ByteValue)byte.MaxValue, "255", "256");
        Check((SByteValue)sbyte.MinValue, "-128", "-129");
        Check((Int16Value)short.MinValue, "-32768", "-32769");
        Check((LimitedUInt16Value)ushort.MaxValue, "65535", "65536");
        Check((LimitedInt32Value)int.MinValue, "-2147483648", "-2147483649");
        Check((UInt32Value)uint.MaxValue, "4294967295", "4294967296");
        Check((Int64Value)long.MinValue, "-9223372036854775808", "-9223372036854775809");
        Check((UInt64Value)ulong.MaxValue, "18446744073709551615", "18446744073709551616");
        Check((SingleValue)float.MaxValue, "3.4028235E+38", "\"1\"");
        Check((DoubleValue)double.MaxValue, "1.7976931348623157E+308", "\"1\"");
        Check((DecimalValue)decimal.MinValue, "-79228162514264337593543950335", "-79228162514264337593543950336");
        Check((DecimalValue)1.10m, "1.10", "true");

        static void Check<T>(T value, string json, string invalid)
            where T : struct
        {
            Assert.Equal(json, JsonSerializer.Serialize(value));
            Assert.Equal(value, JsonSerializer.Deserialize<T>(json));
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<T>(invalid));
            var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<T>("7"));
            Assert.Equal($"Invalid {typeof(T).Name} value.", error.Message);
        }
    }

    [Fact]
    public void Number_form_rejects_overflow_to_infinity()
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SingleValue>("1e39"));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DoubleValue>("-1e309"));
    }

    [Fact]
    public void Direct_reads_report_malformed_text_as_a_json_error()
    {
        Check<Label>();
        Check<Tag>();
        Check<YearDate>();
        Check<UInt64Value>(asKey: true);

        static void Check<T>(bool asKey = false)
        {
            var converter = (JsonConverter<T>)JsonSerializerOptions.Default.GetConverter(typeof(T));
            Assert.Throws<JsonException>(() => Read(asKey ? "{\"\\ud800\":1}"u8 : "\"\\ud800\""u8));
            var invalid = asKey ? "{\"x\":1}"u8.ToArray() : "\"x\""u8.ToArray();
            invalid[asKey ? 2 : 1] = 0xff;
            Assert.Throws<JsonException>(() => Read(invalid));

            void Read(ReadOnlySpan<byte> json)
            {
                var reader = new Utf8JsonReader(json);
                Assert.True(reader.Read());
                if (asKey)
                {
                    Assert.True(reader.Read());
                    _ = converter.ReadAsPropertyName(ref reader, typeof(T), JsonSerializerOptions.Default);
                }
                else
                {
                    _ = converter.Read(ref reader, typeof(T), JsonSerializerOptions.Default);
                }
            }
        }
    }

    [Fact]
    public void String_values_are_read_from_segmented_input()
    {
        Check(new UriSlug("a/b-c"), "\"a\\u002fb-c\"");
        Check(new Label("Café \U0001F600"), "\"Café \U0001F600\"");
        Check(new Tag("a:b"), "\"a:b\"");
        Check(new Code("A1"), "\"\\u00411\"");
        Check(new YearDate(2024, 3, 15), "\"2024-03-15\"");
        Check(new DateMonthOnly(new(2024, 3, 1)), "\"2024-03\"");
        Check(Length.FromMeters(1.5), "\"1.5 m\"");
        Check(Mass.FromGrams(1.5), "\"1.5 g\"");

        static void Check<T>(T expected, string json)
        {
            var reader = new Utf8JsonReader(Segment.CreateSequence(Encoding.UTF8.GetBytes(json)));
            Assert.True(reader.Read());
            Assert.True(reader.HasValueSequence);

            var converter = (JsonConverter<T>)JsonSerializerOptions.Default.GetConverter(typeof(T));
            Assert.Equal(expected, converter.Read(ref reader, typeof(T), JsonSerializerOptions.Default));
        }
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("18446744073709551615", ulong.MaxValue)]
    public void UInt64_property_name_round_trips(string name, ulong key)
    {
        var json = $"{{\"{name}\":1}}";
        var values = JsonSerializer.Deserialize<Dictionary<UInt64Value, int>>(json);

        Assert.NotNull(values);
        Assert.Equal(1, values[(UInt64Value)key]);
        Assert.Equal(json, JsonSerializer.Serialize(values));
    }

    [Fact]
    public void UInt64_property_name_accepts_escaped_digits_across_segments()
    {
        var escaped = string.Concat("18446744073709551615".Select(c => $"\\u003{c}"));
        var reader = new Utf8JsonReader(Segment.CreateSequence(Encoding.UTF8.GetBytes($"{{\"{escaped}\":1}}")));
        Assert.True(reader.Read());
        Assert.True(reader.Read());
        Assert.True(reader.HasValueSequence);

        var converter = new JsonUInt64ValueConverter<UInt64Value>();
        Assert.Equal((UInt64Value)ulong.MaxValue,
            converter.ReadAsPropertyName(ref reader, typeof(UInt64Value), JsonSerializerOptions.Default));
    }

    [Fact]
    public void UInt64_property_name_is_read_without_allocating_strings()
    {
        var converter = new JsonUInt64ValueConverter<UInt64Value>();
        _ = ReadKey();
        var start = AllocationCounter.Start();
        var key = ReadKey();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - start;

        Assert.Equal((UInt64Value)1234, key);
        Assert.Equal(0, allocated);

        UInt64Value ReadKey()
        {
            var reader = new Utf8JsonReader("{\"1234\":1}"u8);
            _ = reader.Read();
            _ = reader.Read();
            return converter.ReadAsPropertyName(ref reader, typeof(UInt64Value), JsonSerializerOptions.Default);
        }
    }

    // Reject alternate spellings, overflow and the one number that UInt64Value excludes.
    [Theory]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("+1")]
    [InlineData("-0")]
    [InlineData("01")]
    [InlineData("1\\u0000")]
    [InlineData("18446744073709551616")]
    [InlineData("123456789012345678901")]
    [InlineData("7")]
    [InlineData("")]
    public void Invalid_UInt64_property_name_is_rejected(string name)
    {
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Dictionary<UInt64Value, int>>($"{{\"{name}\":1}}"));
    }

    // One byte in each segment.
    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public static ReadOnlySequence<byte> CreateSequence(byte[] bytes)
        {
            var first = new Segment { Memory = bytes.AsMemory(0, 1) };
            var last = first;
            for (var i = 1; i < bytes.Length; i++)
            {
                var next = new Segment { Memory = bytes.AsMemory(i, 1), RunningIndex = i };
                last.Next = next;
                last = next;
            }

            return new(first, 0, last, 1);
        }
    }
}

// Each of these types rejects 7, to show that reading JSON applies the rule of the type.
[EquatableValue(Json = ValueJson.Number)]
internal readonly partial struct ByteValue : IEquatableValue<ByteValue, byte>
{
    public static int MaxSerializedCharLength => 3;

    public static bool IsValidValue(byte value)
    {
        return value != 7;
    }
}

[EquatableValue(Json = ValueJson.Number)]
internal readonly partial struct SByteValue : IEquatableValue<SByteValue, sbyte>
{
    public static int MaxSerializedCharLength => 4;

    public static bool IsValidValue(sbyte value)
    {
        return value != 7;
    }
}

[EquatableValue(Json = ValueJson.Number)]
internal readonly partial struct Int16Value : IEquatableValue<Int16Value, short>
{
    public static int MaxSerializedCharLength => 6;

    public static bool IsValidValue(short value)
    {
        return value != 7;
    }
}

[EquatableValue(Json = ValueJson.Number)]
internal readonly partial struct LimitedUInt16Value : IEquatableValue<LimitedUInt16Value, ushort>
{
    public static int MaxSerializedCharLength => 5;

    public static bool IsValidValue(ushort value)
    {
        return value != 7;
    }
}

[EquatableValue(Json = ValueJson.Number)]
internal readonly partial struct LimitedInt32Value : IEquatableValue<LimitedInt32Value, int>
{
    public static int MaxSerializedCharLength => 11;

    public static bool IsValidValue(int value)
    {
        return value != 7;
    }
}

[EquatableValue(Json = ValueJson.Number)]
internal readonly partial struct UInt32Value : IEquatableValue<UInt32Value, uint>
{
    public static int MaxSerializedCharLength => 10;

    public static bool IsValidValue(uint value)
    {
        return value != 7;
    }
}

[EquatableValue(Json = ValueJson.Number)]
internal readonly partial struct Int64Value : IEquatableValue<Int64Value, long>
{
    public static int MaxSerializedCharLength => 20;

    public static bool IsValidValue(long value)
    {
        return value != 7;
    }
}

[EquatableValue(Json = ValueJson.Number)]
internal readonly partial struct UInt64Value : IEquatableValue<UInt64Value, ulong>
{
    public static int MaxSerializedCharLength => 20;

    public static bool IsValidValue(ulong value)
    {
        return value != 7;
    }
}

[EquatableValue(Json = ValueJson.Number)]
internal readonly partial struct SingleValue : IEquatableValue<SingleValue, float>
{
    public static int MaxSerializedCharLength => 32;

    public static bool IsValidValue(float value)
    {
        return value != 7;
    }
}

[EquatableValue(Json = ValueJson.Number)]
internal readonly partial struct DoubleValue : IEquatableValue<DoubleValue, double>
{
    public static int MaxSerializedCharLength => 32;

    public static bool IsValidValue(double value)
    {
        return value != 7;
    }
}

[EquatableValue(Json = ValueJson.Number)]
internal readonly partial struct DecimalValue : IEquatableValue<DecimalValue, decimal>
{
    public static int MaxSerializedCharLength => 32;

    public static bool IsValidValue(decimal value)
    {
        return value != 7;
    }
}
