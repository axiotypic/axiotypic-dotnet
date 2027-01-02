// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text;
using System.Text.Json;
using Axiotypic.Values.TestValues;

namespace Axiotypic.Values;

/// <summary>
/// Checks generated wrappers around types from .NET that have an equality operator but not
/// <see cref="System.Numerics.IEqualityOperators{TSelf, TOther, TResult}"/>.
/// </summary>
public class SystemTypeValueTests
{
    private const string OrderText = "0f8fad5b-d9cb-469f-a165-70867728950e";

    // The Thai, Saudi and Iranian cultures use a calendar other than the Gregorian one by default.
    public static TheoryData<string> Cultures => ["", "en-US", "en-GB", "th-TH", "ar-SA", "fa-IR"];

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Default_text_keeps_the_whole_value_in_every_culture(string name)
    {
        var culture = CultureInfo.GetCultureInfo(name);

        Check<OrderNumber, Guid>(Guid.Parse(OrderText), OrderText, culture);
        Check<ShipDate, DateOnly>(new DateOnly(2026, 12, 31), "2026-12-31", culture);
        Check<ShipDate, DateOnly>(new DateOnly(2028, 2, 29), "2028-02-29", culture);
        Check<ShipDate, DateOnly>(DateOnly.MaxValue, "9999-12-31", culture);
        Check<Delay, TimeSpan>(TimeSpan.Zero, "00:00:00", culture);
        Check<Delay, TimeSpan>(TimeSpan.FromTicks(1), "00:00:00.0000001", culture);
        Check<Delay, TimeSpan>(TimeSpan.MinValue, "-10675199.02:48:05.4775808", culture);
        Check<Delay, TimeSpan>(TimeSpan.MaxValue, "10675199.02:48:05.4775807", culture);
        Check<Symbol, Rune>(new Rune('\0'), "\0", culture);
        Check<Symbol, Rune>(new Rune(' '), " ", culture);
        Check<Symbol, Rune>(new Rune(0x1F600), "\U0001F600", culture);
        Check<Subnet, IPNetwork>(default, "0.0.0.0/0", culture);
        Check<Subnet, IPNetwork>(IPNetwork.Parse("10.0.0.0/8"), "10.0.0.0/8", culture);
        Check<Subnet, IPNetwork>(IPNetwork.Parse("2001:db8::/32"), "2001:db8::/32", culture);
        Check<OpeningTime, TimeOnly>(new TimeOnly(13, 45, 59), "13:45:59.0000000", culture);
        Check<OpeningTime, TimeOnly>(new TimeOnly(13, 45, 59).Add(TimeSpan.FromTicks(1234567)), "13:45:59.1234567", culture);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void A_date_and_time_with_its_own_text_keeps_its_fraction_and_kind(string name)
    {
        var culture = CultureInfo.GetCultureInfo(name);

        foreach (var ticks in new[] { 0, 1234567 })
        {
            foreach (var kind in Enum.GetValues<DateTimeKind>())
            {
                var value = new DateTime(2026, 12, 31, 13, 45, 59, kind).AddTicks(ticks);

                // DateTime.Equals ignores the kind.
                foreach (var read in RoundTrip<RecordedAt, DateTime>(value, culture))
                {
                    Assert.Equal(value.Ticks, read.Ticks);
                    Assert.Equal(kind, read.Kind);
                }
            }

            foreach (var offset in new[] { TimeSpan.Zero, TimeSpan.FromHours(2), new TimeSpan(-9, -30, 0) })
            {
                var value = new DateTimeOffset(2026, 12, 31, 13, 45, 59, offset).AddTicks(ticks);

                // DateTimeOffset.Equals ignores the offset.
                Assert.All(RoundTrip<SentAt, DateTimeOffset>(value, culture), read => Assert.True(value.EqualsExact(read)));
            }
        }
    }

    [Fact]
    public void A_local_time_keeps_its_value_or_is_rejected()
    {
        // A time zone with summer time skips some of these times. Their text would be read back as a later time.
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);
        for (var value = start; value.Year == 2026; value = value.AddMinutes(30))
        {
            if (TimeZoneInfo.Local.IsInvalidTime(value))
            {
                Assert.False(RecordedAt.TryFromValue(value, out _));
                continue;
            }

            var read = (DateTime)RecordedAt.Parse(RecordedAt.FromValue(value).ToString(), CultureInfo.InvariantCulture);
            Assert.Equal(value.Ticks, read.Ticks);
            Assert.Equal(DateTimeKind.Local, read.Kind);
        }
    }

    [Fact]
    public void A_date_reads_only_its_own_text()
    {
        var thai = CultureInfo.GetCultureInfo("th-TH");

        // The framework reads this year in the calendar of the culture, which gives another date.
        Assert.Equal(new DateOnly(1483, 12, 31), DateOnly.Parse("2026-12-31", thai));
        Assert.Equal(new DateOnly(2026, 12, 31), (DateOnly)ShipDate.Parse("2026-12-31", thai));

        foreach (var text in new[]
        {
            "", "01/02/2026", "12/31/2026", "31/12/2569", "2026-1-2", "20261231", "31 December", "2026-02-29",
            " 2026-12-31", "2026-12-31 ", "2026-12-31\0", "2026-12-31T00:00:00", "1999-12-31",
        })
        {
            Assert.False(ShipDate.TryParse(text, CultureInfo.InvariantCulture, out var fromString), text);
            Assert.Equal(default, fromString);
            Assert.False(ShipDate.TryParse(text.AsSpan(), thai, out var fromSpan), text);
            Assert.Equal(default, fromSpan);
            Assert.Throws<FormatException>(() => ShipDate.Parse(text, CultureInfo.InvariantCulture));
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ShipDate>(JsonSerializer.Serialize(text)));
        }
    }

    [Fact]
    public void A_date_still_accepts_a_format_and_culture()
    {
        var date = ShipDate.FromValue(new DateOnly(2026, 12, 31));
        var thai = CultureInfo.GetCultureInfo("th-TH");
        Span<char> buffer = stackalloc char[20];

        Assert.Equal("31/12/2569", date.ToString("dd/MM/yyyy", thai));
        Assert.Equal("12/31/2026", date.ToStringInvariant("d"));
        Assert.Equal("2026-12-31", date.ToString("", thai));
        Assert.True(date.TryFormat(buffer, out var written, "dd/MM/yyyy", thai));
        Assert.Equal("31/12/2569", buffer[..written]);
        Assert.Equal("2026-12-31", $"{date}");
        Assert.Equal("2026-12-31", date.ToString());
    }

    [Fact]
    public void A_date_is_written_as_utf8_and_through_a_string_pool_in_the_same_form()
    {
        var thai = CultureInfo.GetCultureInfo("th-TH");
        var date = PooledDate.FromValue(new DateOnly(2026, 12, 31));
        Span<byte> buffer = stackalloc byte[20];

        Assert.True(date.TryFormat(buffer, out var written, default, thai));
        Assert.Equal("2026-12-31"u8, buffer[..written]);
        Assert.True(date.TryFormat(buffer, out written, "dd/MM/yyyy", thai));
        Assert.Equal("31/12/2569"u8, buffer[..written]);
        Assert.Equal("<2026-12-31>", date.ToString(null, thai));
    }

    [Fact]
    public void Dates_sort_in_date_order()
    {
        // Sorted as text with the month first, 2027 would come before 2026.
        DateOnly[] expected = [new(2026, 2, 1), new(2026, 12, 31), new(2027, 1, 1), new(2027, 1, 2)];
        ShipDate[] dates = [.. expected.Reverse().Select(ShipDate.FromValue)];

        Array.Sort(dates);

        Assert.Equal(expected, dates.Select(static date => (DateOnly)date));
        Assert.True(dates[1] < dates[2]);
        Assert.True(dates[2] >= dates[1]);
        Assert.False(dates[1] == dates[2]);
    }

    private static void Check<TValue, T>(T value, string text, CultureInfo culture)
        where T : IEquatable<T>, ISpanFormattable, ISpanParsable<T>
        where TValue : struct, IEquatableValue<TValue, T>
    {
        Assert.Equal(text, TValue.FromValue(value).ToString(null, culture));
        Assert.All(RoundTrip<TValue, T>(value, culture), read => Assert.Equal(value, read));
        Assert.Equal(text, JsonSerializer.Deserialize<string>(JsonSerializer.Serialize(TValue.FromValue(value))));
    }

    /// <summary>
    /// Writes a value and reads it back as a string, as characters, as JSON and as a JSON property name.
    /// </summary>
    private static List<T> RoundTrip<TValue, T>(T value, CultureInfo culture)
        where T : IEquatable<T>, ISpanFormattable, ISpanParsable<T>
        where TValue : struct, IEquatableValue<TValue, T>
    {
        var wrapper = TValue.FromValue(value);
        Span<char> buffer = stackalloc char[TValue.MaxSerializedCharLength];
        Assert.True(wrapper.TryFormat(buffer, out var written, default, culture));

        return
        [
            TValue.ConvertTo(ValueParser.Parse<TValue>(wrapper.ToString(null, culture), culture)),
            TValue.ConvertTo(ValueParser.Parse<TValue>(buffer[..written], culture)),
            TValue.ConvertTo(JsonSerializer.Deserialize<TValue>(JsonSerializer.Serialize(wrapper))),
            TValue.ConvertTo(Assert.Single(JsonSerializer.Deserialize<Dictionary<TValue, int>>(
                JsonSerializer.Serialize(new Dictionary<TValue, int> { [wrapper] = 1 }))!).Key),
        ];
    }
}

// DateOnly cannot parse UTF-8, so the type supplies those two members.
[EquatableValue(MaxSerializedCharLength = 10)]
internal readonly partial struct PooledDate : IEquatableValue<PooledDate, DateOnly>, IUtf8SpanSerializable<PooledDate>
{
    public static int MaxSerializedByteLength => 10;

    public static bool IsValidValue(DateOnly value)
    {
        return true;
    }

    public static PooledDate Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider)
    {
        return Parse(Encoding.UTF8.GetString(utf8Text), provider);
    }

    public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out PooledDate result)
    {
        return TryParse(Encoding.UTF8.GetString(utf8Text), provider, out result);
    }

    // Marks the text, to show that ToString calls this method.
    private static string GetString(string text)
    {
        return $"<{text}>";
    }
}
