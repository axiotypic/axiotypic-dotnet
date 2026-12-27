// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Text.Json.Serialization;

namespace Axiotypic;

public class RangeTests
{
    private static readonly JsonSerializerOptions s_instantOptions = new()
    {
        Converters = { JsonStringRangeConverter<DateTime64>.Default },
    };

    [Fact]
    public void TryGetBounds_DistinguishesEmptyFromThePointZero()
    {
        Assert.False(Range<int>.Empty.TryGetBounds(out var start, out var end));
        Assert.Equal(0, start);
        Assert.Equal(0, end);

        var point = new Range<int>(0, 0);
        Assert.True(point.TryGetBounds(out start, out end));
        Assert.Equal(0, start);
        Assert.Equal(0, end);

        Range<int> range = (-2, 5);
        Assert.True(range.TryGetBounds(start: out start, end: out end));
        Assert.Equal(-2, start);
        Assert.Equal(5, end);
    }

    [Fact]
    public void ReversedBounds_ThrowForBothConstructionAndTupleConversion()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Range<int>(5, 2));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => (Range<int>)(5, 2));
    }

    [Fact]
    public void Deconstruct()
    {
        var r = new Range<int>(2, 20);
        var (start, end) = r;
        Assert.Equal(2, start);
        Assert.Equal(20, end);
    }

    [Fact]
    public void Construct()
    {
        Range<int> r = new(2, 20);
        Assert.Equal(2, r.Start);
        Assert.Equal(20, r.End);
    }

    [Fact]
    public void Initialize_sets_start_end_int32()
    {
        var r = new Range<int>(2, 20);
        Assert.Equal(2, r.Start);
        Assert.Equal(20, r.End);
    }

    [Fact]
    public void Initialize_sets_start_end_int64()
    {
        var r = new Range<long>(-586L, 46984635120);
        Assert.Equal(-586L, r.Start);
        Assert.Equal(46984635120, r.End);
    }

    [Fact]
    public void Difference_WhenTheIntegerDistanceDoesNotFit_ThrowsOverflowException()
    {
        Assert.Equal(42, new Range<int>(-2, 40).Difference);
        Assert.Equal(uint.MaxValue, Range<uint>.Unbounded.Difference);
        _ = Assert.Throws<OverflowException>(() => Range<int>.Unbounded.Difference);
        _ = Assert.Throws<OverflowException>(() => Range<long>.Unbounded.Difference);
    }

    [Fact]
    public void Includes_int32()
    {
        var r = new Range<int>(501, 9468);
        Assert.True(r.Includes(501));
        Assert.True(r.Includes(9468));
        Assert.True(r.Includes(502));
        Assert.True(r.Includes(9000));
        Assert.False(r.Includes(0));
        Assert.False(r.Includes(500));
        Assert.False(r.Includes(9469));
    }

    [Fact]
    public void Includes_int64()
    {
        var r = new Range<long>(-6486983541325, 46984635120);
        Assert.True(r.Includes(-6486983541325));
        Assert.True(r.Includes(46984635120));
        Assert.True(r.Includes(0));
        Assert.False(r.Includes(-6486983541326));
        Assert.False(r.Includes(46984635121));
    }

    [Fact]
    public void Serialize_deserialize()
    {
        var r = new Range<long>(-6486983541325, 46984635120);
        var json = JsonSerializer.Serialize(r);
        var r2 = JsonSerializer.Deserialize<Range<long>>(json);
        Assert.Equal(r, r2);
    }

    [Fact]
    public void Serialize_default_options_uses_string_form()
    {
        // The type-level [JsonConverter] on Range<T> makes the string form the wire format even
        // when no converter is registered on the options (as is the case for the source-generated
        // serializer contexts).
        var r = new Range<int>(2026, 2026);
        var json = JsonSerializer.Serialize(r);
        Assert.Equal("\"2026:2026\"", json);

        var r2 = JsonSerializer.Deserialize<Range<int>>(json);
        Assert.Equal(r, r2);
    }

    [Fact]
    public void Serialize_nullable_default_options_uses_string_form()
    {
        Range<int>? r = new Range<int>(2026, 2026);
        var json = JsonSerializer.Serialize(r);
        Assert.Equal("\"2026:2026\"", json);

        var r2 = JsonSerializer.Deserialize<Range<int>?>(json);
        Assert.Equal(r, r2);
    }

    [Fact]
    public void Serialize_deserialize_with_converter()
    {
        var r = new Range<long>(-6486983541325, 46984635120);
        var options = new JsonSerializerOptions { Converters = { JsonStringRangeConverter<long>.Default } };
        var json = JsonSerializer.Serialize(r, options);
        Assert.Equal("\"-6486983541325:46984635120\"", json);
        var r2 = JsonSerializer.Deserialize<Range<long>>(json, options);
        Assert.Equal(r, r2);
    }

    [Fact]
    public void Json_LongFormattedRangesRoundTripAsValuesAndKeys()
    {
        var options = new JsonSerializerOptions { Converters = { new PaddedRangeConverter() } };
        var range = new Range<int>(1, 2);
        var text = new string('0', 79) + "1:" + new string('0', 79) + "2";

        Assert.Equal($"\"{text}\"", JsonSerializer.Serialize(range, options));
        Assert.Equal(range, JsonSerializer.Deserialize<Range<int>>($"\"{text}\"", options));

        var keyed = new Dictionary<Range<int>, bool> { [range] = true };
        var json = $"{{\"{text}\":true}}";
        Assert.Equal(json, JsonSerializer.Serialize(keyed, options));
        Assert.Equal(keyed, JsonSerializer.Deserialize<Dictionary<Range<int>, bool>>(json, options));
    }

    private sealed class PaddedRangeConverter : JsonStringRangeConverter<int>
    {
        protected override string FormatString => "D80";
    }

    [Theory]
    [InlineData(63)]
    [InlineData(80)]
    [InlineData(512)]
    public void Json_AllowsExtraCharactersAroundTheFormattedRange(int digits)
    {
        var options = new JsonSerializerOptions { Converters = { new BracketedRangeConverter(digits) } };
        var range = new Range<int>(1, 2);
        var zeros = new string('0', digits - 1);
        var text = $"[{zeros}1:{zeros}2]";

        Assert.Equal($"\"{text}\"", JsonSerializer.Serialize(range, options));
        var keyed = new Dictionary<Range<int>, bool> { [range] = true };
        Assert.Equal($"{{\"{text}\":true}}", JsonSerializer.Serialize(keyed, options));
    }

    private sealed class BracketedRangeConverter(int digits) : JsonStringRangeConverter<int>
    {
        protected override string FormatString { get; } = $"D{digits}";

        protected override bool TryFormat(Range<int> value, Span<char> data, out int charsWritten)
        {
            charsWritten = 0;
            if (data.Length < 2 || !base.TryFormat(value, data[1..^1], out var length))
            {
                return false;
            }

            data[0] = '[';
            data[length + 1] = ']';
            charsWritten = length + 2;
            return true;
        }
    }

    [Fact]
    public void Json_LongRangesUseTheCustomFormatterForValuesAndKeys()
    {
        var options = new JsonSerializerOptions { Converters = { new CustomRangeConverter() } };
        var range = new Range<int>(1, 2);
        var text = new string('0', 79) + "1/" + new string('0', 79) + "2";

        Assert.Equal($"\"{text}\"", JsonSerializer.Serialize(range, options));
        var keyed = new Dictionary<Range<int>, bool> { [range] = true };
        Assert.Equal($"{{\"{text}\":true}}", JsonSerializer.Serialize(keyed, options));
    }

    [Fact]
    public void Json_DoesNotWriteARangeTheCustomFormatterRefuses()
    {
        var options = new JsonSerializerOptions { Converters = { new CustomRangeConverter() } };
        var range = new Range<int>(-1, 2);

        _ = Assert.Throws<FormatException>(() => JsonSerializer.Serialize(range, options));
        var keyed = new Dictionary<Range<int>, bool> { [range] = true };
        _ = Assert.Throws<FormatException>(() => JsonSerializer.Serialize(keyed, options));
    }

    private sealed class CustomRangeConverter : JsonStringRangeConverter<int>
    {
        protected override string FormatString => "D80";

        protected override bool TryFormat(Range<int> value, Span<char> data, out int charsWritten)
        {
            charsWritten = 0;
            if (value.Start < 0 || !base.TryFormat(value, data, out charsWritten))
            {
                return false;
            }

            data[..charsWritten].Replace(':', '/');
            return true;
        }
    }

    [Fact]
    public void Json_OfInstants_HoldsTheTextOfBothEnds()
    {
        var range = new Range<DateTime64>(new DateTime64(0), new DateTime64(1772353800123));
        const string text = "1970-01-01T00:00:00.000Z:2026-03-01T08:30:00.123Z";

        Assert.Equal($"\"{text}\"", JsonSerializer.Serialize(range, s_instantOptions));
        Assert.Equal(range, JsonSerializer.Deserialize<Range<DateTime64>>($"\"{text}\"", s_instantOptions));

        var keyed = new Dictionary<Range<DateTime64>, int> { [range] = 1 };
        Assert.Equal($"{{\"{text}\":1}}", JsonSerializer.Serialize(keyed, s_instantOptions));
        Assert.Equal(keyed, JsonSerializer.Deserialize<Dictionary<Range<DateTime64>, int>>($"{{\"{text}\":1}}", s_instantOptions));
    }

    [Theory]
    [InlineData("2026-01-02:2026-01-03", 0, 86400000)]
    [InlineData("2026-01-02:2026-01-03T00:00:01Z", 0, 86401000)]
    [InlineData("2026-01-02T00:00:01Z:2026-01-03", 1000, 86400000)]
    [InlineData("2026-01-02T03:04Z:2026-01-02T03:04:05.678Z", 11040000, 11045678)]
    [InlineData("2026-01-02T03:04:05+01:00:2026-01-02T03:04:05Z", 7445000, 11045000)]
    [InlineData("2026-01-02T03:04:05Z:2026-01-02T03:04:05-01:00", 11045000, 14645000)]
    [InlineData("2026-01-02T03:04:05+01:00:2026-01-02T03:04:05+01:00", 7445000, 7445000)]
    public void Parse_InstantsInAnyPairOfForms_ReadsBothEnds(string text, long start, long end)
    {
        const long day = 1767312000000;
        var expected = new Range<DateTime64>(new DateTime64(day + start), new DateTime64(day + end));

        Assert.Equal(expected, Range<DateTime64>.Parse(text, CultureInfo.InvariantCulture));
        Assert.Equal(expected, JsonSerializer.Deserialize<Range<DateTime64>>($"\"{text}\"", s_instantOptions));
    }

    [Theory]
    [InlineData(":")]
    [InlineData("::::::::")]
    [InlineData("2026-01-02")]
    [InlineData("2026-01-02:")]
    [InlineData(":2026-01-02")]
    [InlineData("2026-01-02T03:04:05Z")]
    [InlineData("2026-01-02T03:04:05Z:")]
    [InlineData("2026-01-02T03:04:05Z:2026-01-02")]
    [InlineData("2026-01-02:2026-01-03:2026-01-04")]
    public void TryParse_InstantsWithoutTwoOrderedEnds_ReturnsFalse(string text)
    {
        Assert.False(Range<DateTime64>.TryParse(text, CultureInfo.InvariantCulture, out var result));
        Assert.Equal(default, result);
    }

    [Fact]
    public void Parse_WithAColonAsTheDecimalSeparator_RoundTrips()
    {
        var format = new NumberFormatInfo { NumberDecimalSeparator = ":" };

        foreach (var range in (Range<decimal>[])[new(1m, 2m), new(1m, 2.5m), new(1.5m, 2.5m), new(2.1m, 3m)])
        {
            Assert.Equal(range, Range<decimal>.Parse(range.ToString(null, format), format));
        }
    }

    [Fact]
    public void TryFormat_UsesTheSameFormatForBothBoundsWhenTheBuffersOverlap()
    {
        Span<char> buffer = stackalloc char[5];
        "X2".CopyTo(buffer);
        var range = new Range<int>(10, 15);

        Assert.True(range.TryFormat(buffer, out var written, buffer[..2], CultureInfo.InvariantCulture));
        Assert.Equal("0A:0F", buffer[..written].ToString());
    }

    [Theory]
    [InlineData("1:2:3")]
    [InlineData("1:2:3:4")]
    [InlineData("::1:2")]
    public void TryParse_IntegersWithMoreThanOneColon_ReturnsFalse(string text)
    {
        Assert.False(Range<int>.TryParse(text, CultureInfo.InvariantCulture, out _));
    }

    // Version 0.20.0 and earlier wrote the two numbers of milliseconds.
    [Fact]
    public void Json_OfInstantsAsMilliseconds_ReadsOnlyAsARangeOfIntegers()
    {
        const string json = "\"-1000:1772353800123\"";

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Range<DateTime64>>(json, s_instantOptions));

        var milliseconds = JsonSerializer.Deserialize<Range<long>>(json);
        Assert.Equal(
            new Range<DateTime64>(new DateTime64(-1000), new DateTime64(1772353800123)),
            new Range<DateTime64>(new DateTime64(milliseconds.Start), new DateTime64(milliseconds.End)));
    }

    [Theory]
    [InlineData(1, 2, "1:2")]
    [InlineData(-100, 200, "-100:200")]
    [InlineData(int.MinValue, int.MaxValue, "-2147483648:2147483647")]
    public void ToStringOutputInt32(int start, int end, string expected)
    {
        var range = new Range<int>(start, end);
        var output = range.ToString(null, CultureInfo.InvariantCulture);
        Assert.Equal(expected, output);
    }

    [Theory]
    [InlineData(1, 2, "1:2")]
    [InlineData(-100, 200, "-100:200")]
    [InlineData(long.MinValue, long.MaxValue, "-9223372036854775808:9223372036854775807")]
    public void ToStringOutputInt64(long start, long end, string expected)
    {
        var range = new Range<long>(start, end);
        var output = range.ToString(null, CultureInfo.InvariantCulture);
        Assert.Equal(expected, output);
    }

    [Theory]
    [InlineData("", 0, 0)]
    [InlineData("1:1", 1, 1)]
    [InlineData("-1:1", -1, 1)]
    [InlineData("489512:6489512", 489512, 6489512)]
    public void TryParseInt32(string value, int start, int end)
    {
        Assert.True(Range<int>.TryParse(value, CultureInfo.InvariantCulture, out var range));
        Assert.Equal(start, range.Start);
        Assert.Equal(end, range.End);
    }

    [Theory]
    [InlineData("", 0, 0)]
    [InlineData("1:1", 1, 1)]
    [InlineData("-1:1", -1, 1)]
    [InlineData("106489512:2306489512", 106489512, 2306489512)]
    public void TryParseInt64(string value, long start, long end)
    {
        Assert.True(Range<long>.TryParse(value, CultureInfo.InvariantCulture, out var range));
        Assert.Equal(start, range.Start);
        Assert.Equal(end, range.End);
    }

    [Fact]
    public void TryParse_InvertedRange_ReturnsFalse()
    {
        Assert.False(Range<int>.TryParse("20:10", CultureInfo.InvariantCulture, out _));
        _ = Assert.Throws<FormatException>(() => Range<int>.Parse("20:10", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Range_DistinguishesZeroZeroFromEmpty_RejectsNaN_AndFormatsInt128()
    {
        var zeroRange = new Range<int>(0, 0);
        Assert.False(zeroRange.IsEmpty);
        Assert.True(Range<int>.Empty.IsEmpty);
        Assert.NotEqual(Range<int>.Empty, zeroRange);
        Assert.Equal("0:0", zeroRange.ToString());
        Assert.Equal(string.Empty, Range<int>.Empty.ToString());
        Assert.True(zeroRange.Includes(0));
        Assert.False(Range<int>.Empty.Includes(0));
        Assert.Equal("\"0:0\"", JsonSerializer.Serialize(zeroRange));
        Assert.Equal(zeroRange, JsonSerializer.Deserialize<Range<int>>("\"0:0\""));
        Assert.Equal("\"\"", JsonSerializer.Serialize(Range<int>.Empty));
        Assert.Equal(Range<int>.Empty, JsonSerializer.Deserialize<Range<int>>("\"\""));

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Range<double>(double.NaN, 1.0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Range<double>(1.0, double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Range<double>(double.NaN, double.NaN));
        Assert.False(Range<double>.TryParse("NaN:1", CultureInfo.InvariantCulture, out _));

        var int128Range = Range<Int128>.Unbounded;
        var formatted = int128Range.ToString(null, CultureInfo.InvariantCulture);
        Assert.NotEmpty(formatted);
        Assert.Equal(int128Range, Range<Int128>.Parse(formatted, CultureInfo.InvariantCulture));
    }
}
