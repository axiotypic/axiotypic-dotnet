// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Values.TestValues;
using static Axiotypic.Values.TestValues.NumericKeys;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A key is the number that the same converter writes and reads as a value, in quotes.
/// </summary>
public sealed class JsonNumberPropertyNameTests
{
    [Fact]
    public void ADictionaryKeyedByAnIntegerWrapperRoundTrips()
    {
        var counts = new Dictionary<AgreementLevel, int> { [AgreementLevel.Agree] = 1, [AgreementLevel.DisagreeStrongly] = 2 };

        var json = JsonSerializer.Serialize(counts);

        Assert.Equal("""{"1":1,"-2":2}""", json);
        Assert.Equal(counts, JsonSerializer.Deserialize<Dictionary<AgreementLevel, int>>(json));
    }

    [Fact]
    public void EachNumberTypeRoundTripsAtItsLimitsWhateverTheCulture()
    {
        var original = CultureInfo.CurrentCulture;

        // Changed signs and separators need no culture data, so this also tests an app that has none.
        var changed = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        changed.NumberFormat.NegativeSign = "~";
        changed.NumberFormat.PositiveSign = "&";
        changed.NumberFormat.NumberDecimalSeparator = ",";
        changed.NumberFormat.NumberGroupSeparator = ".";

        try
        {
            foreach (var culture in new[] { CultureInfo.InvariantCulture, changed })
            {
                CultureInfo.CurrentCulture = culture;

                CheckLimits<SByteKey, sbyte>((sbyte.MinValue, "-128"), (0, "0"), (sbyte.MaxValue, "127"));
                CheckLimits<ByteKey, byte>((byte.MinValue, "0"), (byte.MaxValue, "255"));
                CheckLimits<Int16Key, short>((short.MinValue, "-32768"), (short.MaxValue, "32767"));
                CheckLimits<UInt16Key, ushort>((ushort.MinValue, "0"), (ushort.MaxValue, "65535"));
                CheckLimits<Int32Key, int>((int.MinValue, "-2147483648"), (int.MaxValue, "2147483647"));
                CheckLimits<UInt32Key, uint>((uint.MinValue, "0"), (uint.MaxValue, "4294967295"));
                CheckLimits<Int64Key, long>((long.MinValue, "-9223372036854775808"), (long.MaxValue, "9223372036854775807"));
                CheckLimits<UInt64Key, ulong>((ulong.MinValue, "0"), (ulong.MaxValue, "18446744073709551615"));
                CheckLimits<SingleKey, float>(
                    (float.MinValue, "-3.4028235E+38"), (float.MaxValue, "3.4028235E+38"), (float.Epsilon, "1E-45"), (0.1f, "0.1"));
                CheckLimits<DoubleKey, double>(
                    (double.MinValue, "-1.7976931348623157E+308"), (double.MaxValue, "1.7976931348623157E+308"),
                    (double.Epsilon, "5E-324"), (0.1, "0.1"));
                CheckLimits<DecimalKey, decimal>(
                    (decimal.MinValue, "-79228162514264337593543950335"), (decimal.MaxValue, "79228162514264337593543950335"),
                    (new decimal(1, 0, 0, true, 28), "-0.0000000000000000000000000001"), (1.50m, "1.50"));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void ANegativeZeroKeepsItsSignOnlyWhereThePlainTypeDoes()
    {
        CheckLimits<DoubleKey, double>((-0d, "-0"));
        CheckLimits<SingleKey, float>((-0f, "-0"));
        CheckLimits<DecimalKey, decimal>((decimal.Negate(0.0m), "0.0"));

        Assert.True(double.IsNegative((double)ReadKey<DoubleKey>("-0")));
        Assert.True(float.IsNegative((float)ReadKey<SingleKey>("-0.0")));
        Assert.Equal(0, (int)ReadKey<Int32Key>("-0"));
    }

    [Theory]
    [InlineData("7", true)]
    [InlineData("-7", true)]
    [InlineData("-0", true)]
    [InlineData("\\u0037", true)]
    [InlineData("\\u002d7", true)]
    [InlineData("007", false)]
    [InlineData("-07", false)]
    [InlineData("+7", false)]
    [InlineData("--7", false)]
    [InlineData("-", false)]
    [InlineData(" 7", false)]
    [InlineData("7 ", false)]
    [InlineData("\\t7", false)]
    [InlineData("7\\n", false)]
    [InlineData("7\\u0000", false)]
    [InlineData("\\u00007", false)]
    [InlineData("7.0", false)]
    [InlineData("7e0", false)]
    [InlineData("7,8", false)]
    [InlineData("7]", false)]
    [InlineData("7/**/", false)]
    [InlineData("0x7", false)]
    [InlineData("1,000", false)]
    [InlineData("\\u0667", false)]
    [InlineData("", false)]
    [InlineData("true", false)]
    [InlineData("null", false)]
    [InlineData("[7]", false)]
    [InlineData("\\\"7\\\"", false)]
    public void AnIntegerKeyIsSpelledAsAJsonInteger(string name, bool accepted)
    {
        CheckSpelling<SByteKey>(name, accepted);
        CheckSpelling<Int16Key>(name, accepted);
        CheckSpelling<Int32Key>(name, accepted);
        CheckSpelling<Int64Key>(name, accepted);

        // As the plain types do, the unsigned ones refuse every sign.
        var unsigned = accepted && name is "7" or "\\u0037";
        CheckSpelling<ByteKey>(name, unsigned);
        CheckSpelling<UInt16Key>(name, unsigned);
        CheckSpelling<UInt32Key>(name, unsigned);
        CheckSpelling<UInt64Key>(name, unsigned);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("1.50", true)]
    [InlineData("1e2", true)]
    [InlineData("1E+2", true)]
    [InlineData("1\\u002e5", true)]
    [InlineData("-0.0", true)]
    [InlineData("0.10000000000000000000000000000000000000000000000001", true)]
    [InlineData("1.", false)]
    [InlineData(".5", false)]
    [InlineData("01.5", false)]
    [InlineData("+1.5", false)]
    [InlineData("1,5", false)]
    [InlineData("1.5 ", false)]
    [InlineData("1.5\\u0000", false)]
    [InlineData("1.5.5", false)]
    [InlineData("1e", false)]
    [InlineData("NaN", false)]
    [InlineData("Infinity", false)]
    [InlineData("-Infinity", false)]
    [InlineData("\\u221e", false)]
    [InlineData("1e400", false)]
    [InlineData("-1e400", false)]
    [InlineData("", false)]
    public void AKeyWithAFractionIsSpelledAsAJsonNumber(string name, bool accepted)
    {
        CheckSpelling<SingleKey>(name, accepted);
        CheckSpelling<DoubleKey>(name, accepted);
        CheckSpelling<DecimalKey>(name, accepted);
    }

    [Fact]
    public void ANumberOutsideTheTypeOrItsRuleIsRefusedWithoutRepeatingIt()
    {
        CheckRefused<SByteKey>("128", "-129");
        CheckRefused<ByteKey>("256", "-1");
        CheckRefused<Int16Key>("32768", "-32769");
        CheckRefused<UInt16Key>("65536", "-1");
        CheckRefused<Int32Key>("2147483648", "-2147483649");
        CheckRefused<UInt32Key>("4294967296", "-1");
        CheckRefused<Int64Key>("9223372036854775808", "-9223372036854775809");
        CheckRefused<SingleKey>("1e39", "-1e39");
        CheckRefused<DoubleKey>("1e309", "-1e309");
        CheckRefused<DecimalKey>("79228162514264337593543950336", "-79228162514264337593543950336");

        // These types accept only part of the range.
        CheckRefused<AgreementLevel>("987654321", "-3");
        CheckRefused<OneBasedIndex>("0", "-12345");
        CheckRefused<ByteValue>("7");
        CheckRefused<SByteValue>("7");
        CheckRefused<Int16Value>("7");
        CheckRefused<LimitedUInt16Value>("7");
        CheckRefused<LimitedInt32Value>("7");
        CheckRefused<UInt32Value>("7");
        CheckRefused<Int64Value>("7");
        CheckRefused<SingleValue>("7", "7.0");
        CheckRefused<DoubleValue>("7", "7e0");
        CheckRefused<DecimalValue>("7", "7.00");

        static void CheckRefused<TKey>(params string[] names)
            where TKey : struct
        {
            foreach (var name in names)
            {
                var error = Assert.Throws<JsonException>(() => ReadKey<TKey>(name));
                Assert.Equal($"Invalid property name for {typeof(TKey).Name}.", error.Message);
                _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<TKey, int>>($$"""{"{{name}}":1}"""));
            }
        }
    }

    [Fact]
    public void ANumberThatIsNotFiniteIsNotWritten()
    {
        foreach (var number in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Check(DoubleKey.FromValue(number));
            Check(SingleKey.FromValue((float)number));
        }

        static void Check<TKey>(TKey key)
            where TKey : struct
        {
            // The scalar throws the same type.
            _ = Assert.Throws<ArgumentException>(() => JsonSerializer.Serialize(key));
            _ = Assert.Throws<ArgumentException>(() => JsonSerializer.Serialize(new Dictionary<TKey, int> { [key] = 1 }));

            // This option lets the serializer name these numbers, but the wrappers' converters do not use it.
            var named = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
            _ = Assert.Throws<ArgumentException>(() => JsonSerializer.Serialize(new Dictionary<TKey, int> { [key] = 1 }, named));
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<TKey, int>>("""{"NaN":1}""", named));
        }
    }

    [Fact]
    public void AnUninitializedKeyThatItsTypeRejectsIsNotWritten()
    {
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(default(OneBasedIndex)));
        _ = Assert.Throws<InvalidOperationException>(
            () => JsonSerializer.Serialize(new Dictionary<OneBasedIndex, int> { [default] = 1 }));
    }

    [Theory]
    [InlineData("0", "-0")]
    [InlineData("1", "1.0")]
    [InlineData("100", "1e2")]
    [InlineData("1", "\\u0031")]
    public void ASecondSpellingOfAKeyReplacesTheValueAsForThePlainType(string first, string second)
    {
        var json = $$"""{"{{first}}":1,"{{second}}":2}""";

        Check<DoubleKey, double>();
        Check<SingleKey, float>();
        Check<DecimalKey, decimal>();

        void Check<TKey, T>()
            where TKey : struct, IValue<TKey, T>
            where T : notnull, IEquatable<T>
        {
            Assert.Equal([2], JsonSerializer.Deserialize<Dictionary<T, int>>(json)!.Values);
            Assert.Equal([2], JsonSerializer.Deserialize<Dictionary<TKey, int>>(json)!.Values);

            var strict = new JsonSerializerOptions { AllowDuplicateProperties = false };
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<T, int>>(json, strict));
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<TKey, int>>(json, strict));
        }
    }

    [Fact]
    public void AnIntegerKeyHasASecondSpellingOnlyForZeroOrWhenEscaped()
    {
        Assert.Equal([2], JsonSerializer.Deserialize<Dictionary<Int32Key, int>>("""{"0":1,"-0":2}""")!.Values);
        Assert.Equal([2], JsonSerializer.Deserialize<Dictionary<Int32Key, int>>("""{"1":1,"\u0031":2}""")!.Values);

        // The plain type reads both of these as 1 and keeps only the last value.
        Assert.Equal([2], JsonSerializer.Deserialize<Dictionary<int, int>>("""{"1":1,"01":2}""")!.Values);
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Int32Key, int>>("""{"1":1,"01":2}"""));
    }

    [Fact]
    public void AKeyIsReadWhenEscapedOrSplitAcrossSegments()
    {
        Check<Int32Key, int>("-2147483648", int.MinValue);
        Check<DoubleKey, double>("-1.5e-3", -0.0015);
        Check<DecimalKey, decimal>("1.50", 1.50m);

        // Longer than any buffer on the stack.
        Check<DecimalKey, decimal>("0.5" + new string('0', 5000), 0.5m);

        static void Check<TKey, T>(string name, T expected)
            where TKey : struct, IValue<TKey, T>
            where T : IEquatable<T>
        {
            var escaped = string.Concat(name.Select(c => $"\\u{(int)c:x4}"));

            Assert.Equal(expected, (T)ReadKey<TKey>(name));
            Assert.Equal(expected, (T)ReadKey<TKey>(escaped));
            Assert.Equal(expected, (T)ReadKey<TKey>(name, segmented: true));
            Assert.Equal(expected, (T)ReadKey<TKey>(escaped, segmented: true));
        }
    }

    [Fact]
    public void AnIntegerKeyThatIsTooLongIsRefusedBeforeItIsCopied()
    {
        Check<SByteKey>();
        Check<ByteKey>();
        Check<Int16Key>();
        Check<UInt16Key>();
        Check<Int32Key>();
        Check<UInt32Key>();
        Check<Int64Key>();
        Check<UInt64Key>();

        // The longest integer, with every character escaped, is not too long.
        var longest = string.Concat("-9223372036854775808".Select(c => $"\\u{(int)c:x4}"));
        Assert.Equal(long.MinValue, (long)ReadKey<Int64Key>(longest));

        static void Check<TKey>()
            where TKey : struct
        {
            // Only the check of the length, which comes before the buffer, gives this message.
            var expected = $"Could not convert {typeof(TKey).Name} value: value was too long.";
            var zeros = new string('0', 5000);
            Assert.Equal(expected, Assert.Throws<JsonException>(() => ReadKey<TKey>("\\u0031" + zeros)).Message);
            Assert.Equal(expected, Assert.Throws<JsonException>(() => ReadKey<TKey>("1" + zeros, segmented: true)).Message);
        }
    }

    // The serializer would turn some other exceptions into a JsonException, so these read the name directly.
    [Theory]
    [InlineData("x")]
    [InlineData("-")]
    [InlineData("7x")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("\\\"7\\\"")]
    [InlineData("[7]")]
    [InlineData("")]
    public void ANameThatIsNotANumberIsRefusedWithTheMessageOfTheConverter(string name)
    {
        Check<Int32Key>();
        Check<DoubleKey>();
        Check<DecimalKey>();

        void Check<TKey>()
            where TKey : struct
        {
            var error = Assert.Throws<JsonException>(() => ReadKey<TKey>(name));
            Assert.Equal($"Invalid property name for {typeof(TKey).Name}.", error.Message);
        }
    }

    [Fact]
    public void AConverterThatOverridesOnlyValuesKeepsTheNumberAsItsKey()
    {
        var options = new JsonSerializerOptions { Converters = { new NamedValueConverter() } };

        Assert.Equal("\"level 1\"", JsonSerializer.Serialize(AgreementLevel.Agree, options));
        Assert.Equal(
            """{"1":1}""",
            JsonSerializer.Serialize(new Dictionary<AgreementLevel, int> { [AgreementLevel.Agree] = 1 }, options));
    }

    [Fact]
    public void ADirectReadReportsBadInputAsAJsonError()
    {
        _ = Assert.Throws<JsonException>(() => ReadKey<Int32Key>("\\ud800"));
        _ = Assert.Throws<JsonException>(() => ReadKey<DecimalKey>("\\ud800"));

        var error = Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader("5"u8);
            _ = reader.Read();
            _ = new JsonInt32ValueConverter<Int32Key>().ReadAsPropertyName(ref reader, typeof(Int32Key), JsonSerializerOptions.Default);
        });
        Assert.Equal("Expected a property name for Int32Key.", error.Message);
        _ = Assert.Throws<ArgumentNullException>("writer", () =>
            new JsonInt32ValueConverter<Int32Key>().WriteAsPropertyName(null!, default, JsonSerializerOptions.Default));
    }

    [Fact]
    public void KeysAreReadAndWrittenWithoutAllocating()
    {
        CheckAllocations(new JsonInt32ValueConverter<Int32Key>(), Int32Key.FromValue(int.MinValue));
        CheckAllocations(new JsonDoubleValueConverter<DoubleKey>(), DoubleKey.FromValue(double.MinValue));
        CheckAllocations(new JsonDecimalValueConverter<DecimalKey>(), DecimalKey.FromValue(decimal.MinValue));

        static void CheckAllocations<TKey>(JsonConverter<TKey> converter, TKey key)
            where TKey : struct
        {
            var output = new ArrayBufferWriter<byte>(4096);
            using var writer = new Utf8JsonWriter(output);
            RoundTrip();

            var start = AllocationCounter.Start();
            var read = RoundTrip();
            var allocated = GC.GetAllocatedBytesForCurrentThread() - start;

            Assert.Equal(key, read);
            Assert.Equal(0, allocated);

            TKey RoundTrip()
            {
                output.ResetWrittenCount();
                writer.Reset();
                writer.WriteStartObject();
                converter.WriteAsPropertyName(writer, key, JsonSerializerOptions.Default);
                writer.WriteNumberValue(1);
                writer.WriteEndObject();
                writer.Flush();

                var reader = new Utf8JsonReader(output.WrittenSpan);
                _ = reader.Read();
                _ = reader.Read();
                return converter.ReadAsPropertyName(ref reader, typeof(TKey), JsonSerializerOptions.Default);
            }
        }
    }

    [Fact]
    public void AConverterThatAnApplicationDerivesKeepsItsOwnKeys()
    {
        var options = new JsonSerializerOptions { Converters = { new NamedLevelConverter() } };
        var counts = new Dictionary<AgreementLevel, int> { [AgreementLevel.Agree] = 1 };

        var json = JsonSerializer.Serialize(counts, options);

        Assert.Equal("""{"level 1":1}""", json);
        Assert.Equal(counts, JsonSerializer.Deserialize<Dictionary<AgreementLevel, int>>(json, options));
    }

    // Compares a key with the value that the same converter writes, and with a key of the plain type.
    private static void CheckLimits<TKey, T>(params (T Number, string Text)[] cases)
        where TKey : struct, IValue<TKey, T>
        where T : notnull, IEquatable<T>
    {
        foreach (var (number, text) in cases)
        {
            Assert.True(TKey.TryFromValue(number, out var key));
            var json = JsonSerializer.Serialize(new Dictionary<TKey, int> { [key] = 1 });

            Assert.Equal($$"""{"{{text}}":1}""", json);
            Assert.Equal(text, JsonSerializer.Serialize(key));
            Assert.Equal(json, JsonSerializer.Serialize(new Dictionary<T, int> { [number] = 1 }));
            Assert.Equal(key, Assert.Single(JsonSerializer.Deserialize<Dictionary<TKey, int>>(json)!).Key);
        }
    }

    private static void CheckSpelling<TKey>(string name, bool accepted)
        where TKey : struct
    {
        var json = $$"""{"{{name}}":1}""";
        if (!accepted)
        {
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<TKey, int>>(json));
            return;
        }

        // The same text without quotes and escapes is a JSON number, which the converter reads as the same value.
        var number = JsonSerializer.Deserialize<string>($"\"{name}\"")!;
        Assert.Equal(
            JsonSerializer.Deserialize<TKey>(number),
            Assert.Single(JsonSerializer.Deserialize<Dictionary<TKey, int>>(json)!).Key);
    }

    private static TKey ReadKey<TKey>(string name, bool segmented = false)
        where TKey : struct
    {
        var json = Encoding.UTF8.GetBytes($$"""{"{{name}}":1}""");
        var reader = segmented ? new Utf8JsonReader(Segment.CreateSequence(json)) : new Utf8JsonReader(json);
        Assert.True(reader.Read());
        Assert.True(reader.Read());
        Assert.Equal(segmented, reader.HasValueSequence);

        var converter = (JsonConverter<TKey>)JsonSerializerOptions.Default.GetConverter(typeof(TKey));
        return converter.ReadAsPropertyName(ref reader, typeof(TKey), JsonSerializerOptions.Default);
    }

    private sealed class NamedLevelConverter : JsonInt32ValueConverter<AgreementLevel>
    {
        private const string Prefix = "level ";

        public override AgreementLevel ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            return AgreementLevel.FromValue(int.Parse(reader.GetString().AsSpan(Prefix.Length), CultureInfo.InvariantCulture));
        }

        public override void WriteAsPropertyName(Utf8JsonWriter writer, AgreementLevel value, JsonSerializerOptions options)
        {
            writer.WritePropertyName(string.Create(CultureInfo.InvariantCulture, $"{Prefix}{(int)value}"));
        }
    }

    private sealed class NamedValueConverter : JsonInt32ValueConverter<AgreementLevel>
    {
        public override AgreementLevel Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw new NotSupportedException();
        }

        public override void Write(Utf8JsonWriter writer, AgreementLevel value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(string.Create(CultureInfo.InvariantCulture, $"level {(int)value}"));
        }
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
