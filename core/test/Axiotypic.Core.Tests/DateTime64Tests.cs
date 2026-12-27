// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;

namespace Axiotypic;

public class DateTime64Tests
{
    [Theory]
    [InlineData(-1, 1969, 12, 31)]
    [InlineData(0, 1970, 1, 1)]
    public void UtcDate_ChangesAtUtcMidnight(long milliseconds, int year, int month, int day)
    {
        var instant = new DateTime64(milliseconds);
        Assert.Equal(new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Unspecified), instant.UtcDate);
        Assert.Equal(DateTimeKind.Unspecified, instant.UtcDate.Kind);
        Assert.Equal(instant.Date, instant.UtcDate);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(milliseconds).ToLocalTime(), instant.LocalDateTime);
        Assert.Equal(DateTimeKind.Local, instant.LocalDateTime.Kind);
        Assert.Equal(instant.DateTime, instant.LocalDateTime);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1619827200000)]
    [InlineData(-1)]
    [InlineData(-62135596800000)]
    [InlineData(253402300799999)]
    public void Create_Milliseconds(long milliseconds)
    {
        var date = new DateTime64(milliseconds);
        Assert.Equal(milliseconds, date.TotalMilliseconds);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(milliseconds), date);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1619827200000)]
    [InlineData(-1)]
    [InlineData(-62135596800000)]
    [InlineData(253402300799999)]
    public void Create_DateTimeOffset(long milliseconds)
    {
        var dateTimeOffset = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
        var date = new DateTime64(dateTimeOffset);
        Assert.Equal(milliseconds, date.TotalMilliseconds);
        Assert.Equal(dateTimeOffset, date);
    }

    [Fact]
    public void Serialize()
    {
        var date = new DateTime64(1619827200000);
        var json = JsonSerializer.Serialize(date);
        Assert.Equal("1619827200000", json);
    }

    [Fact]
    public void Deserialize()
    {
        var date = JsonSerializer.Deserialize<DateTime64>("1619827200000");
        Assert.Equal(1619827200000, date.TotalMilliseconds);
    }

    [Theory]
    [InlineData(1L)]
    [InlineData(1000L)]
    [InlineData(1619827200000L)]
    public void UnaryNegation_NegatesValue(long milliseconds)
    {
        var value = new DateTime64(milliseconds);

        var negated = Negate(value);

        Assert.Equal(-milliseconds, negated.TotalMilliseconds);

        static T Negate<T>(T v) where T : IUnaryNegationOperators<T, T>
        {
            return -v;
        }
    }

    [Fact]
    public void BinaryInteger_BigEndianRoundTrip()
    {
        var value = new DateTime64(1619827200000L);
        Span<byte> buffer = stackalloc byte[sizeof(long)];

        var writeSuccess = TryWriteBigEndian(value, buffer, out var bytesWritten);
        var readSuccess = TryReadBigEndian(buffer[..bytesWritten], out DateTime64 result);

        Assert.True(writeSuccess);
        Assert.True(readSuccess);
        Assert.Equal(value, result);

        static bool TryWriteBigEndian<T>(T value, Span<byte> destination, out int bytesWritten)
            where T : IBinaryInteger<T>
        {
            return value.TryWriteBigEndian(destination, out bytesWritten);
        }

        static bool TryReadBigEndian<T>(ReadOnlySpan<byte> source, out T value)
            where T : IBinaryInteger<T>
        {
            return T.TryReadBigEndian(source, isUnsigned: false, out value);
        }
    }

    [Fact]
    public void BinaryInteger_BitwiseAnd_UsesMilliseconds()
    {
        var result = And(new DateTime64(3), new DateTime64(1));

        Assert.Equal(1, result.TotalMilliseconds);

        static T And<T>(T left, T right)
            where T : IBitwiseOperators<T, T, T>
        {
            return left & right;
        }
    }

    [Theory]
    [InlineData(-62135596800001L)]
    [InlineData(253402300800000L)]
    public void CreateChecked_OutOfBounds_ThrowsOverflowException(long milliseconds)
    {
        _ = Assert.Throws<OverflowException>(() => CreateChecked<DateTime64, long>(milliseconds));

        static TResult CreateChecked<TResult, TOther>(TOther value)
            where TResult : INumberBase<TResult>
            where TOther : INumberBase<TOther>
        {
            return TResult.CreateChecked(value);
        }
    }

    // DateTimeOffset is exact to a tick, so it gives the reference results for the arithmetic.
    public static TheoryData<long, long> InstantsAndSpans()
    {
        long[] instants = [0, 1, -1, 1767312000000, -1709214330001, -62135596800000, 253402300799999];
        long[] ticks =
        [
            0, 1, -1, 9999, -9999, 10000, -10000, 10001, -10001, 12345678, -12345678,
            TimeSpan.TicksPerDay, -TimeSpan.TicksPerDay, 36525 * TimeSpan.TicksPerDay, -36525 * TimeSpan.TicksPerDay,
        ];
        var data = new TheoryData<long, long>();

        foreach (var instant in instants)
        {
            foreach (var span in ticks)
            {
                data.Add(instant, span);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(InstantsAndSpans))]
    public void AddAndSubtract_ATimeSpan_MatchDateTimeOffset(long milliseconds, long ticks)
    {
        var value = new DateTime64(milliseconds);
        var span = new TimeSpan(ticks);

        AssertMatches(instant => instant.Add(span), () => value.Add(span), () => value + span);
        AssertMatches(instant => instant.Subtract(span), () => value.Subtract(span), () => value - span);

        void AssertMatches(
            Func<DateTimeOffset, DateTimeOffset> reference, Func<DateTime64> method, Func<DateTime64> operation)
        {
            DateTime64 expected;

            try
            {
                expected = DateTime64.FromDateTimeOffset(reference(DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)));
            }
            catch (ArgumentOutOfRangeException)
            {
                Assert.Equal("value", Assert.Throws<ArgumentOutOfRangeException>(() => method()).ParamName);
                Assert.Equal("right", Assert.Throws<ArgumentOutOfRangeException>(() => operation()).ParamName);
                return;
            }

            Assert.Equal(expected, method());
            Assert.Equal(expected, operation());
        }
    }

    [Fact]
    public void AddAndSubtract_TheLongestTimeSpans_ThrowArgumentOutOfRangeException()
    {
        foreach (var span in (TimeSpan[])[TimeSpan.MinValue, TimeSpan.MaxValue])
        {
            foreach (var value in (DateTime64[])[DateTime64.MinValue, DateTime64.UnixEpoch, DateTime64.MaxValue])
            {
                _ = Assert.Throws<ArgumentOutOfRangeException>(() => value + span);
                _ = Assert.Throws<ArgumentOutOfRangeException>(() => value - span);
            }
        }
    }

    [Theory]
    [InlineData(1767312000000, 1767225600000)]
    [InlineData(1767225600000, 1767312000000)]
    [InlineData(5, 5)]
    [InlineData(253402300799999, -62135596800000)]
    [InlineData(-62135596800000, 253402300799999)]
    public void Subtract_AnotherInstant_ReturnsTheTimeBetweenThem(long left, long right)
    {
        var expected = DateTimeOffset.FromUnixTimeMilliseconds(left) - DateTimeOffset.FromUnixTimeMilliseconds(right);
        var later = new DateTime64(left);
        var earlier = new DateTime64(right);

        Assert.Equal(expected, later - earlier);
        Assert.Equal(expected, later.Subtract(earlier));
        Assert.Equal(later, earlier + (later - earlier));
    }

    [Fact]
    public void ExplicitConversion_RoundsDownToAWholeMillisecond()
    {
        var instant = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);

        Assert.Equal(1767312000000, ((DateTime64)instant.AddTicks(9999)).TotalMilliseconds);
        Assert.Equal(1767311999999, ((DateTime64)instant.AddTicks(-1)).TotalMilliseconds);
    }

    [Theory]
    [InlineData(1767323045678, "2026-01-02T03:04:05.678Z")]
    [InlineData(0, "1970-01-01T00:00:00.000Z")]
    [InlineData(-1, "1969-12-31T23:59:59.999Z")]
    [InlineData(-62135596800000, "0001-01-01T00:00:00.000Z")]
    [InlineData(253402300799999, "9999-12-31T23:59:59.999Z")]
    public void Text_IsIso8601InUtcInEveryCultureAndRoundTrips(long milliseconds, string expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var value = new DateTime64(milliseconds);

        // These cultures use another calendar, other digits or other separators.
        foreach (var name in (string[])["", "en-GB", "de-DE", "th-TH", "ar-SA", "fa-IR"])
        {
            var culture = CultureInfo.GetCultureInfo(name);

            Assert.Equal(expected, value.ToString(null, culture));
            Assert.Equal(expected, value.ToString("", culture));
            Assert.Equal(expected, string.Create(culture, $"{value}"));
            Assert.Equal(value, DateTime64.Parse(expected, culture));
            Assert.Equal(value, DateTime64.Parse(expected.AsSpan(), culture));
            Assert.True(DateTime64.TryParse(expected, culture, out var fromString));
            Assert.Equal(value, fromString);
        }

        Assert.Equal(expected, value.ToString());
    }

    [Fact]
    public void ToStringAndTryFormat_WithADateFormat_UseTheUtcTimeAndTheCulture()
    {
        var value = new DateTime64(1767323045678);
        var german = CultureInfo.GetCultureInfo("de-DE");
        var utc = new DateTime(2026, 1, 2, 3, 4, 5, 678, DateTimeKind.Utc);
        Span<char> buffer = stackalloc char[64];

        foreach (var format in (string[])["d", "D", "G", "O", "R", "u", "yyyy", "HH:mm zzz"])
        {
            var expected = utc.ToString(format, german);

            Assert.Equal(expected, value.ToString(format, german));
            Assert.True(value.TryFormat(buffer, out var written, format, german));
            Assert.Equal(expected, buffer[..written].ToString());
        }

        Assert.Equal("02.01.2026", value.ToString("d", german));
    }

    [Fact]
    public void TryFormat_WithoutAFormat_FillsAnExactBufferAndRefusesAShorterOne()
    {
        const string Expected = "2026-01-02T03:04:05.678Z";
        var value = new DateTime64(1767323045678);
        Span<char> exact = stackalloc char[Expected.Length];
        Span<char> tooSmall = stackalloc char[Expected.Length - 1];
        Span<byte> utf8 = stackalloc byte[Expected.Length];

        Assert.True(value.TryFormat(exact, out var written, default, null));
        Assert.Equal(Expected.Length, written);
        Assert.Equal(Expected, exact.ToString());
        Assert.False(value.TryFormat(tooSmall, out written, default, null));
        Assert.Equal(0, written);

        Assert.True(Utf8.TryWrite(utf8, CultureInfo.InvariantCulture, $"{value}", out written));
        Assert.Equal(Expected, Encoding.UTF8.GetString(utf8[..written]));
        Assert.Equal(value, ParseUtf8<DateTime64>(utf8[..written]));

        static T ParseUtf8<T>(ReadOnlySpan<byte> text) where T : IUtf8SpanParsable<T>
        {
            return T.Parse(text, CultureInfo.InvariantCulture);
        }
    }

    [Theory]
    [InlineData("2026-01-02", 1767312000000)]
    [InlineData("2026-01-02T03:04", 1767323040000)]
    [InlineData("2026-01-02T03:04Z", 1767323040000)]
    [InlineData("2026-01-02T03:04:05", 1767323045000)]
    [InlineData("2026-01-02T03:04:05Z", 1767323045000)]
    [InlineData("2026-01-02T03:04:05.6Z", 1767323045600)]
    [InlineData("2026-01-02T03:04:05.6789999Z", 1767323045678)]
    [InlineData("1969-12-31T23:59:59.9999999Z", -1)]
    [InlineData("2026-01-02T03:04:05.678+01:00", 1767319445678)]
    [InlineData("2026-01-02T03:04:05.678+0100", 1767319445678)]
    [InlineData("2026-01-02T03:04:05.678+1:00", 1767319445678)]
    [InlineData("2026-01-02T03:04:05.678-05:30", 1767342845678)]
    [InlineData(" 2026-01-02 ", 1767312000000)]
    public void Parse_Iso8601_ReadsTheInstant(string text, long expected)
    {
        Assert.Equal(expected, DateTime64.Parse(text, null).TotalMilliseconds);
        Assert.True(DateTime64.TryParse(text, null, out var result));
        Assert.Equal(expected, result.TotalMilliseconds);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("1767312000000")]
    [InlineData("03:04")]
    [InlineData("01/02/2026")]
    [InlineData("2 January 2026")]
    [InlineData("2026-02-30")]
    [InlineData("2026-01-02T25:00Z")]
    [InlineData("2026-01-02T03:04:05.")]
    [InlineData("2026-01-02T03:04:05.Z")]
    [InlineData("2026-01-02T03:04:05.+01:00")]
    [InlineData("2026-01-02T03:04:05.12345678Z")]
    [InlineData("0001-01-01T00:00:00+01:00")]
    [InlineData("9999-12-31T23:59:59-01:00")]
    public void Parse_AnythingElse_IsRefused(string text)
    {
        _ = Assert.Throws<FormatException>(() => DateTime64.Parse(text, CultureInfo.InvariantCulture));
        _ = Assert.Throws<FormatException>(() => DateTime64.Parse(text.AsSpan(), CultureInfo.InvariantCulture));
        Assert.False(DateTime64.TryParse(text, CultureInfo.InvariantCulture, out var fromString));
        Assert.Equal(default, fromString);
        Assert.False(DateTime64.TryParse(text.AsSpan(), CultureInfo.InvariantCulture, out var fromSpan));
        Assert.Equal(default, fromSpan);
    }

    [Fact]
    public void Range_OfInstants_RoundTripsAsText()
    {
        var range = new Range<DateTime64>(new DateTime64(1767323045678), new DateTime64(1767409445678));

        Assert.Equal("2026-01-02T03:04:05.678Z:2026-01-03T03:04:05.678Z", range.ToString());
        Assert.Equal(range, Range<DateTime64>.Parse(range.ToString(), null));
        Assert.Equal(
            new Range<DateTime64>(new DateTime64(1767312000000), new DateTime64(1767398400000)),
            Range<DateTime64>.Parse("2026-01-02:2026-01-03", null));
        Assert.False(Range<DateTime64>.TryParse("2026-01-02T03:04:05.678Z", null, out _));
        Assert.False(Range<DateTime64>.TryParse("2026-01-03:2026-01-02", null, out _));
    }
}
