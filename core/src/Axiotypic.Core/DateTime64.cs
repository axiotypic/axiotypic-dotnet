// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json.Serialization;
using Axiotypic.Text.Json.Serialization;

namespace Axiotypic;

/// <summary>
/// Represents an instant as the whole number of milliseconds since the Unix epoch (1970-01-01T00:00:00Z).
/// </summary>
/// <remarks>
/// The public members treat a value as an instant: a <see cref="TimeSpan"/> can be added, two values are a
/// <see cref="TimeSpan"/> apart, and text is ISO 8601 in UTC. The type also implements <see cref="IBinaryInteger{TSelf}"/>
/// over the millisecond count, so that generic numeric code can store and convert it. Those members are reached only
/// through the interface, because the sum or product of two instants is not an instant.
/// </remarks>
[JsonConverter(typeof(JsonDateTime64NumberConverter))]
public readonly record struct DateTime64 : IBinaryInteger<DateTime64>, IMinMaxValue<DateTime64>
{
    internal const long MinMilliseconds = -62135596800000L;
    internal const long MaxMilliseconds = 253402300799999L;

    private const string TextFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    private static readonly string[] s_parseFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
        "yyyy-MM-dd'T'HH:mmK",
        "yyyy-MM-dd",
    ];

    /// <summary>Gets the minimum representable <see cref="DateTime64"/> value (year 0001 UTC).</summary>
    public static DateTime64 MinValue { get; } = new(MinMilliseconds);

    /// <summary>Gets the maximum representable <see cref="DateTime64"/> value (year 9999 UTC).</summary>
    public static DateTime64 MaxValue { get; } = new(MaxMilliseconds);

    /// <summary>Gets the Unix epoch, 1970-01-01T00:00:00Z.</summary>
    public static DateTime64 UnixEpoch { get; } = new(0L);

    /// <summary>
    /// Initializes a new <see cref="DateTime64"/> from the specified number of milliseconds since the Unix epoch.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if the value is outside the supported range.</exception>
    public DateTime64(long millisecondsSinceUnixEpoch)
    {
        Guard.IsInRange(millisecondsSinceUnixEpoch, MinMilliseconds, MaxMilliseconds + 1, nameof(millisecondsSinceUnixEpoch));
        TotalMilliseconds = millisecondsSinceUnixEpoch;
    }

    /// <summary>
    /// Initializes a new <see cref="DateTime64"/> from the instant of the specified <see cref="DateTimeOffset"/>,
    /// rounded down to a whole millisecond. The offset is not kept.
    /// </summary>
    public DateTime64(DateTimeOffset dateTime)
    {
        TotalMilliseconds = dateTime.ToUnixTimeMilliseconds();
    }

    /// <summary>Gets the UTC calendar date at midnight, with <see cref="DateTimeKind.Unspecified"/>.</summary>
    public DateTime Date => DateTimeOffset.FromUnixTimeMilliseconds(TotalMilliseconds).Date;

    /// <summary>Gets the UTC calendar date at midnight, with <see cref="DateTimeKind.Unspecified"/>.</summary>
    public DateTime UtcDate => Date;

    /// <summary>
    /// Gets the local <see cref="System.DateTime"/> representation of this value, with
    /// <see cref="DateTimeKind.Local"/>. Use <see cref="UtcDateTime"/> for the UTC time.
    /// </summary>
    public DateTime DateTime => DateTimeOffset.FromUnixTimeMilliseconds(TotalMilliseconds).LocalDateTime;

    /// <summary>
    /// Gets the date and time in the computer's local time zone, with <see cref="DateTimeKind.Local"/>.
    /// Use <c>LocalDateTime.Date</c> for the local calendar date.
    /// </summary>
    public DateTime LocalDateTime => DateTime;

    /// <summary>Gets the UTC <see cref="System.DateTime"/> representation of this value.</summary>
    public DateTime UtcDateTime => DateTimeOffset.FromUnixTimeMilliseconds(TotalMilliseconds).UtcDateTime;

    /// <summary>Gets the total number of milliseconds since the Unix epoch (1970-01-01T00:00:00Z).</summary>
    public long TotalMilliseconds { get; }

    /// <summary>Returns the <see cref="DateTimeOffset"/> representation of this value.</summary>
    public DateTimeOffset ToDateTimeOffset()
    {
        return DateTimeOffset.FromUnixTimeMilliseconds(TotalMilliseconds);
    }

    /// <summary>Gets a <see cref="DateTime64"/> representing the current instant. This is the same as <see cref="UtcNow"/>.</summary>
    public static DateTime64 Now => UtcNow;

    /// <summary>Gets a <see cref="DateTime64"/> representing the current instant.</summary>
    public static DateTime64 UtcNow => new(DateTimeOffset.UtcNow);

    /// <summary>Creates a <see cref="DateTime64"/> from the specified number of milliseconds since the Unix epoch.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside the supported range.</exception>
    public static DateTime64 FromUnixTimeMilliseconds(long milliseconds)
    {
        return FromMilliseconds(milliseconds, nameof(milliseconds));
    }

    /// <summary>Creates a <see cref="DateTime64"/> from the specified number of seconds since the Unix epoch.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside the supported range.</exception>
    /// <exception cref="OverflowException">The number of milliseconds does not fit in a <see cref="long"/>.</exception>
    public static DateTime64 FromUnixTimeSeconds(long seconds)
    {
        return FromMilliseconds(checked(seconds * 1000), nameof(seconds));
    }

    private static DateTime64 FromMilliseconds(long milliseconds, string parameterName)
    {
        return milliseconds is < MinMilliseconds or > MaxMilliseconds
            ? throw new ArgumentOutOfRangeException(parameterName, $"The result is outside the range of {nameof(DateTime64)}.")
            : new DateTime64(milliseconds);
    }

    static DateTime64 INumberBase<DateTime64>.One { get; } = new(1L);

    static int INumberBase<DateTime64>.Radix { get; } = 2;

    static DateTime64 INumberBase<DateTime64>.Zero => UnixEpoch;

    static DateTime64 IAdditiveIdentity<DateTime64, DateTime64>.AdditiveIdentity => UnixEpoch;

    static DateTime64 IMultiplicativeIdentity<DateTime64, DateTime64>.MultiplicativeIdentity => new(1L);

    static DateTime64 INumberBase<DateTime64>.Abs(DateTime64 value)
    {
        return new(long.Abs(value.TotalMilliseconds));
    }

    static bool INumberBase<DateTime64>.IsCanonical(DateTime64 value)
    {
        return true;
    }

    static bool INumberBase<DateTime64>.IsComplexNumber(DateTime64 value)
    {
        return false;
    }

    static bool INumberBase<DateTime64>.IsEvenInteger(DateTime64 value)
    {
        return long.IsEvenInteger(value.TotalMilliseconds);
    }

    static bool INumberBase<DateTime64>.IsFinite(DateTime64 value)
    {
        return true;
    }

    static bool INumberBase<DateTime64>.IsImaginaryNumber(DateTime64 value)
    {
        return false;
    }

    static bool INumberBase<DateTime64>.IsInfinity(DateTime64 value)
    {
        return false;
    }

    static bool INumberBase<DateTime64>.IsInteger(DateTime64 value)
    {
        return true;
    }

    static bool INumberBase<DateTime64>.IsNaN(DateTime64 value)
    {
        return false;
    }

    static bool INumberBase<DateTime64>.IsNegative(DateTime64 value)
    {
        return long.IsNegative(value.TotalMilliseconds);
    }

    static bool INumberBase<DateTime64>.IsNegativeInfinity(DateTime64 value)
    {
        return false;
    }

    static bool INumberBase<DateTime64>.IsNormal(DateTime64 value)
    {
        return value.TotalMilliseconds != 0L;
    }

    static bool INumberBase<DateTime64>.IsOddInteger(DateTime64 value)
    {
        return long.IsOddInteger(value.TotalMilliseconds);
    }

    static bool INumberBase<DateTime64>.IsPositive(DateTime64 value)
    {
        return long.IsPositive(value.TotalMilliseconds);
    }

    static bool INumberBase<DateTime64>.IsPositiveInfinity(DateTime64 value)
    {
        return false;
    }

    static bool INumberBase<DateTime64>.IsRealNumber(DateTime64 value)
    {
        return true;
    }

    static bool INumberBase<DateTime64>.IsSubnormal(DateTime64 value)
    {
        return false;
    }

    static bool INumberBase<DateTime64>.IsZero(DateTime64 value)
    {
        return value.TotalMilliseconds == 0L;
    }

    static DateTime64 INumberBase<DateTime64>.MaxMagnitude(DateTime64 x, DateTime64 y)
    {
        return new(long.MaxMagnitude(x.TotalMilliseconds, y.TotalMilliseconds));
    }

    static DateTime64 INumberBase<DateTime64>.MaxMagnitudeNumber(DateTime64 x, DateTime64 y)
    {
        return new(long.MaxMagnitude(x.TotalMilliseconds, y.TotalMilliseconds));
    }

    static DateTime64 INumberBase<DateTime64>.MinMagnitude(DateTime64 x, DateTime64 y)
    {
        return new(long.MinMagnitude(x.TotalMilliseconds, y.TotalMilliseconds));
    }

    static DateTime64 INumberBase<DateTime64>.MinMagnitudeNumber(DateTime64 x, DateTime64 y)
    {
        return new(long.MinMagnitude(x.TotalMilliseconds, y.TotalMilliseconds));
    }

    /// <summary>Parses the specified character span as the millisecond count for a <see cref="DateTime64"/>.</summary>
    /// <exception cref="OverflowException">The number is outside the supported range.</exception>
    public static DateTime64 Parse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider)
    {
        return FromResult(long.Parse(s, style, provider));
    }

    /// <summary>Parses the specified string as the millisecond count for a <see cref="DateTime64"/>.</summary>
    /// <exception cref="OverflowException">The number is outside the supported range.</exception>
    public static DateTime64 Parse(string s, NumberStyles style, IFormatProvider? provider)
    {
        return FromResult(long.Parse(s, style, provider));
    }

    /// <summary>
    /// Parses a date or date and time, such as <c>2026-01-02T03:04:05.678Z</c>. See
    /// <see cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out DateTime64)"/> for the accepted formats.
    /// </summary>
    /// <param name="s">The text to parse.</param>
    /// <param name="provider">Not used, because ISO 8601 is the same in every culture.</param>
    /// <exception cref="FormatException">
    /// The text is not an ISO 8601 date or time, or the instant is outside the supported range. To read a millisecond
    /// count, use <see cref="Parse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?)"/>.
    /// </exception>
    public static DateTime64 Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return TryParse(s, provider, out var result)
            ? result
            : ThrowHelper.ThrowFormatException<DateTime64>($"The text is not an ISO 8601 date or time that {nameof(DateTime64)} can hold.");
    }

    /// <inheritdoc cref="Parse(ReadOnlySpan{char}, IFormatProvider?)"/>
    public static DateTime64 Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    static bool INumberBase<DateTime64>.TryConvertFromChecked<TOther>(TOther value, out DateTime64 result)
    {
        if (Int64Conversion.TryChecked(value, out var ms))
        {
            result = FromResult(ms);
            return true;
        }

        result = default;
        return false;
    }

    static bool INumberBase<DateTime64>.TryConvertFromSaturating<TOther>(TOther value, out DateTime64 result)
    {
        if (Int64Conversion.TrySaturating(value, out var ms))
        {
            result = new DateTime64(Math.Clamp(ms, MinMilliseconds, MaxMilliseconds));
            return true;
        }

        result = default;
        return false;
    }

    static bool INumberBase<DateTime64>.TryConvertFromTruncating<TOther>(TOther value, out DateTime64 result)
    {
        if (Int64Conversion.TryTruncating(value, out var ms))
        {
            result = new DateTime64(Math.Clamp(ms, MinMilliseconds, MaxMilliseconds));
            return true;
        }

        result = default;
        return false;
    }

    static bool INumberBase<DateTime64>.TryConvertToChecked<TOther>(DateTime64 value, out TOther result)
    {
        return INumberConversion<long>.ToChecked(value.TotalMilliseconds, out result!);
    }

    static bool INumberBase<DateTime64>.TryConvertToSaturating<TOther>(DateTime64 value, out TOther result)
    {
        return INumberConversion<long>.ToSaturating(value.TotalMilliseconds, out result!);
    }

    static bool INumberBase<DateTime64>.TryConvertToTruncating<TOther>(DateTime64 value, out TOther result)
    {
        return INumberConversion<long>.ToTruncating(value.TotalMilliseconds, out result!);
    }

    /// <summary>Attempts to parse the specified character span as the millisecond count for a <see cref="DateTime64"/>.</summary>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        NumberStyles style,
        IFormatProvider? provider,
        out DateTime64 result)
    {
        if (long.TryParse(s, style, provider, out var ms) && ms is >= MinMilliseconds and <= MaxMilliseconds)
        {
            result = new DateTime64(ms);
            return true;
        }

        result = default;
        return false;
    }

    /// <summary>Attempts to parse the specified string as the millisecond count for a <see cref="DateTime64"/>.</summary>
    public static bool TryParse(
        string? s,
        NumberStyles style,
        IFormatProvider? provider,
        out DateTime64 result)
    {
        return TryParse(s.AsSpan(), style, provider, out result);
    }

    /// <summary>
    /// Attempts to parse a date or date and time, such as <c>2026-01-02T03:04:05.678Z</c>.
    /// </summary>
    /// <remarks>
    /// The date is <c>yyyy-MM-dd</c>. An optional time starts with <c>THH:mm</c> and may include seconds and up to
    /// seven fractional digits. The time can end with <c>Z</c> or a signed offset such as <c>+01:00</c>,
    /// <c>+0100</c> or <c>+1:00</c>. Without an offset the time is UTC. The result rounds down to a whole millisecond.
    /// </remarks>
    /// <param name="s">The text to parse.</param>
    /// <param name="provider">Not used, because ISO 8601 is the same in every culture.</param>
    /// <param name="result">The instant, or the default value if the text cannot be parsed.</param>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out DateTime64 result)
    {
        // The fraction digits in the format are optional, so it also matches a decimal point with no digit after it.
        var point = s.IndexOf('.');
        var hasEmptyFraction = point >= 0 && (point + 1 == s.Length || !char.IsAsciiDigit(s[point + 1]));

        if (!hasEmptyFraction && DateTimeOffset.TryParseExact(
            s,
            s_parseFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AllowLeadingWhite | DateTimeStyles.AllowTrailingWhite,
            out var instant))
        {
            result = new DateTime64(instant);
            return true;
        }

        result = default;
        return false;
    }

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out DateTime64)"/>
    public static bool TryParse(string? s, IFormatProvider? provider, out DateTime64 result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <inheritdoc/>
    public bool Equals(DateTime64 other)
    {
        return TotalMilliseconds == other.TotalMilliseconds;
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(TotalMilliseconds);
    }

    /// <summary>Returns the instant as ISO 8601 text in UTC, such as <c>2026-01-02T03:04:05.678Z</c>.</summary>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <summary>
    /// Returns the UTC date and time as text. Without a format, it is ISO 8601 text that does not depend on the culture.
    /// </summary>
    /// <param name="format">A <see cref="System.DateTime"/> format, or <see langword="null"/> for ISO 8601.</param>
    /// <param name="formatProvider">The culture for <paramref name="format"/>.</param>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return string.IsNullOrEmpty(format)
            ? UtcDateTime.ToString(TextFormat, CultureInfo.InvariantCulture)
            : UtcDateTime.ToString(format, formatProvider);
    }

    /// <summary>
    /// Attempts to write the UTC date and time as text. Without a format, it is ISO 8601 text that does not depend on
    /// the culture.
    /// </summary>
    /// <param name="destination">The span to write to.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <param name="format">A <see cref="System.DateTime"/> format, or an empty span for ISO 8601.</param>
    /// <param name="provider">The culture for <paramref name="format"/>.</param>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        return format.IsEmpty
            ? UtcDateTime.TryFormat(destination, out charsWritten, TextFormat, CultureInfo.InvariantCulture)
            : UtcDateTime.TryFormat(destination, out charsWritten, format, provider);
    }

    /// <inheritdoc/>
    public int CompareTo(object? obj)
    {
        if (obj is null)
        {
            return 1;
        }

        return obj is DateTime64 other
            ? CompareTo(other)
            : throw new ArgumentException($"Object must be of type {nameof(DateTime64)}.", nameof(obj));
    }

    /// <inheritdoc/>
    public int CompareTo(DateTime64 other)
    {
        return TotalMilliseconds.CompareTo(other.TotalMilliseconds);
    }

    // Integer arithmetic and parsing overflow as they do for other number types. The constructor reports a bad
    // argument instead, which would name a parameter that the caller did not pass.
    private static DateTime64 FromResult(long milliseconds)
    {
        return milliseconds is < MinMilliseconds or > MaxMilliseconds
            ? throw new OverflowException("The value is outside the range of DateTime64.")
            : new DateTime64(milliseconds);
    }

    /// <summary>Returns the instant that is <paramref name="value"/> later, rounded down to a whole millisecond.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The result is outside the supported range.</exception>
    public DateTime64 Add(TimeSpan value)
    {
        return Offset(value, subtract: false, nameof(value));
    }

    /// <summary>Returns the instant that is <paramref name="value"/> earlier, rounded down to a whole millisecond.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The result is outside the supported range.</exception>
    public DateTime64 Subtract(TimeSpan value)
    {
        return Offset(value, subtract: true, nameof(value));
    }

    /// <summary>Returns the time from <paramref name="value"/> to this instant, which is negative if this is earlier.</summary>
    public TimeSpan Subtract(DateTime64 value)
    {
        return new((TotalMilliseconds - value.TotalMilliseconds) * TimeSpan.TicksPerMillisecond);
    }

    private DateTime64 Offset(TimeSpan value, bool subtract, string parameterName)
    {
        // Negate the parts separately because the tick count of TimeSpan.MinValue cannot be negated.
        var (milliseconds, ticks) = Math.DivRem(value.Ticks, TimeSpan.TicksPerMillisecond);
        if (subtract)
        {
            milliseconds = -milliseconds;
            ticks = -ticks;
        }

        return FromMilliseconds(TotalMilliseconds + (ticks < 0 ? milliseconds - 1 : milliseconds), parameterName);
    }

    /// <summary>Returns the instant that is <paramref name="right"/> later, rounded down to a whole millisecond.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The result is outside the supported range.</exception>
    public static DateTime64 operator +(DateTime64 left, TimeSpan right)
    {
        return left.Offset(right, subtract: false, nameof(right));
    }

    /// <summary>Returns the instant that is <paramref name="right"/> earlier, rounded down to a whole millisecond.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The result is outside the supported range.</exception>
    public static DateTime64 operator -(DateTime64 left, TimeSpan right)
    {
        return left.Offset(right, subtract: true, nameof(right));
    }

    /// <summary>Returns the time from <paramref name="right"/> to <paramref name="left"/>.</summary>
    public static TimeSpan operator -(DateTime64 left, DateTime64 right)
    {
        return left.Subtract(right);
    }

    static DateTime64 IUnaryPlusOperators<DateTime64, DateTime64>.operator +(DateTime64 value)
    {
        return value;
    }

    static DateTime64 IAdditionOperators<DateTime64, DateTime64, DateTime64>.operator +(DateTime64 left, DateTime64 right)
    {
        return FromResult(left.TotalMilliseconds + right.TotalMilliseconds);
    }

    static DateTime64 IUnaryNegationOperators<DateTime64, DateTime64>.operator -(DateTime64 value)
    {
        return FromResult(-value.TotalMilliseconds);
    }

    static DateTime64 ISubtractionOperators<DateTime64, DateTime64, DateTime64>.operator -(DateTime64 left, DateTime64 right)
    {
        return FromResult(left.TotalMilliseconds - right.TotalMilliseconds);
    }

    static DateTime64 IIncrementOperators<DateTime64>.operator ++(DateTime64 value)
    {
        return FromResult(value.TotalMilliseconds + 1);
    }

    static DateTime64 IDecrementOperators<DateTime64>.operator --(DateTime64 value)
    {
        return FromResult(value.TotalMilliseconds - 1);
    }

    static DateTime64 IMultiplyOperators<DateTime64, DateTime64, DateTime64>.operator *(DateTime64 left, DateTime64 right)
    {
        return FromResult(checked(left.TotalMilliseconds * right.TotalMilliseconds));
    }

    static DateTime64 IDivisionOperators<DateTime64, DateTime64, DateTime64>.operator /(DateTime64 left, DateTime64 right)
    {
        return FromResult(left.TotalMilliseconds / right.TotalMilliseconds);
    }

    static bool IEqualityOperators<DateTime64, DateTime64, bool>.operator ==(DateTime64 left, DateTime64 right)
    {
        return left.TotalMilliseconds == right.TotalMilliseconds;
    }

    static bool IEqualityOperators<DateTime64, DateTime64, bool>.operator !=(DateTime64 left, DateTime64 right)
    {
        return left.TotalMilliseconds != right.TotalMilliseconds;
    }

    /// <summary>Determines whether one <see cref="DateTime64"/> is later than another.</summary>
    public static bool operator >(DateTime64 left, DateTime64 right)
    {
        return left.TotalMilliseconds > right.TotalMilliseconds;
    }

    /// <summary>Determines whether one <see cref="DateTime64"/> is later than or equal to another.</summary>
    public static bool operator >=(DateTime64 left, DateTime64 right)
    {
        return left.TotalMilliseconds >= right.TotalMilliseconds;
    }

    /// <summary>Determines whether one <see cref="DateTime64"/> is earlier than another.</summary>
    public static bool operator <(DateTime64 left, DateTime64 right)
    {
        return left.TotalMilliseconds < right.TotalMilliseconds;
    }

    /// <summary>Determines whether one <see cref="DateTime64"/> is earlier than or equal to another.</summary>
    public static bool operator <=(DateTime64 left, DateTime64 right)
    {
        return left.TotalMilliseconds <= right.TotalMilliseconds;
    }

    static DateTime64 IModulusOperators<DateTime64, DateTime64, DateTime64>.operator %(DateTime64 left, DateTime64 right)
    {
        return new DateTime64(left.TotalMilliseconds % right.TotalMilliseconds);
    }

    /// <summary>Converts a <see cref="DateTime64"/> to a <see cref="DateTimeOffset"/>.</summary>
    public static implicit operator DateTimeOffset(DateTime64 value)
    {
        return value.ToDateTimeOffset();
    }

    /// <summary>
    /// Converts a <see cref="DateTimeOffset"/> to a <see cref="DateTime64"/>, rounded down to a whole millisecond.
    /// The offset is not kept.
    /// </summary>
    public static explicit operator DateTime64(DateTimeOffset value)
    {
        return FromDateTimeOffset(value);
    }

    /// <summary>
    /// Creates a <see cref="DateTime64"/> from the specified <see cref="DateTimeOffset"/>, rounded down to a whole
    /// millisecond. The offset is not kept.
    /// </summary>
    public static DateTime64 FromDateTimeOffset(DateTimeOffset value)
    {
        return new(value);
    }

    int IBinaryInteger<DateTime64>.GetByteCount()
    {
        return ((IBinaryInteger<long>)TotalMilliseconds).GetByteCount();
    }

    int IBinaryInteger<DateTime64>.GetShortestBitLength()
    {
        return ((IBinaryInteger<long>)TotalMilliseconds).GetShortestBitLength();
    }

    static DateTime64 IBinaryInteger<DateTime64>.PopCount(DateTime64 value)
    {
        return new DateTime64(long.PopCount(value.TotalMilliseconds));
    }

    // The default rotations combine two shifts. A shift alone can exceed the date range even when the result fits.
    static DateTime64 IBinaryInteger<DateTime64>.RotateLeft(DateTime64 value, int rotateAmount)
    {
        return FromResult(long.RotateLeft(value.TotalMilliseconds, rotateAmount));
    }

    static DateTime64 IBinaryInteger<DateTime64>.RotateRight(DateTime64 value, int rotateAmount)
    {
        return FromResult(long.RotateRight(value.TotalMilliseconds, rotateAmount));
    }

    static DateTime64 IBinaryInteger<DateTime64>.TrailingZeroCount(DateTime64 value)
    {
        return new DateTime64(long.TrailingZeroCount(value.TotalMilliseconds));
    }

    static bool IBinaryInteger<DateTime64>.TryReadBigEndian(ReadOnlySpan<byte> source, bool isUnsigned, out DateTime64 value)
    {
        if (TryReadBigEndian(source, isUnsigned, out long milliseconds)
            && milliseconds is >= MinMilliseconds and <= MaxMilliseconds)
        {
            value = new DateTime64(milliseconds);
            return true;
        }

        value = default;
        return false;
    }

    static bool IBinaryInteger<DateTime64>.TryReadLittleEndian(ReadOnlySpan<byte> source, bool isUnsigned, out DateTime64 value)
    {
        if (TryReadLittleEndian(source, isUnsigned, out long milliseconds)
            && milliseconds is >= MinMilliseconds and <= MaxMilliseconds)
        {
            value = new DateTime64(milliseconds);
            return true;
        }

        value = default;
        return false;
    }

    bool IBinaryInteger<DateTime64>.TryWriteBigEndian(Span<byte> destination, out int bytesWritten)
    {
        return TryWriteBigEndian(TotalMilliseconds, destination, out bytesWritten);
    }

    bool IBinaryInteger<DateTime64>.TryWriteLittleEndian(Span<byte> destination, out int bytesWritten)
    {
        return TryWriteLittleEndian(TotalMilliseconds, destination, out bytesWritten);
    }

    static bool IBinaryNumber<DateTime64>.IsPow2(DateTime64 value)
    {
        return long.IsPow2(value.TotalMilliseconds);
    }

    static DateTime64 IBinaryNumber<DateTime64>.Log2(DateTime64 value)
    {
        return new DateTime64(long.Log2(value.TotalMilliseconds));
    }

    static DateTime64 IBitwiseOperators<DateTime64, DateTime64, DateTime64>.operator &(DateTime64 left, DateTime64 right)
    {
        return FromResult(left.TotalMilliseconds & right.TotalMilliseconds);
    }

    static DateTime64 IBitwiseOperators<DateTime64, DateTime64, DateTime64>.operator |(DateTime64 left, DateTime64 right)
    {
        return FromResult(left.TotalMilliseconds | right.TotalMilliseconds);
    }

    static DateTime64 IBitwiseOperators<DateTime64, DateTime64, DateTime64>.operator ^(DateTime64 left, DateTime64 right)
    {
        return FromResult(left.TotalMilliseconds ^ right.TotalMilliseconds);
    }

    static DateTime64 IBitwiseOperators<DateTime64, DateTime64, DateTime64>.operator ~(DateTime64 value)
    {
        return FromResult(~value.TotalMilliseconds);
    }

    static DateTime64 IShiftOperators<DateTime64, int, DateTime64>.operator <<(DateTime64 value, int shiftAmount)
    {
        return FromResult(value.TotalMilliseconds << shiftAmount);
    }

    static DateTime64 IShiftOperators<DateTime64, int, DateTime64>.operator >>(DateTime64 value, int shiftAmount)
    {
        return new DateTime64(value.TotalMilliseconds >> shiftAmount);
    }

    static DateTime64 IShiftOperators<DateTime64, int, DateTime64>.operator >>>(DateTime64 value, int shiftAmount)
    {
        return FromResult(value.TotalMilliseconds >>> shiftAmount);
    }

    private static bool TryReadBigEndian<T>(ReadOnlySpan<byte> source, bool isUnsigned, out T value)
        where T : IBinaryInteger<T>
    {
        return T.TryReadBigEndian(source, isUnsigned, out value);
    }

    private static bool TryReadLittleEndian<T>(ReadOnlySpan<byte> source, bool isUnsigned, out T value)
        where T : IBinaryInteger<T>
    {
        return T.TryReadLittleEndian(source, isUnsigned, out value);
    }

    private static bool TryWriteBigEndian<T>(T value, Span<byte> destination, out int bytesWritten)
        where T : IBinaryInteger<T>
    {
        return value.TryWriteBigEndian(destination, out bytesWritten);
    }

    private static bool TryWriteLittleEndian<T>(T value, Span<byte> destination, out int bytesWritten)
        where T : IBinaryInteger<T>
    {
        return value.TryWriteLittleEndian(destination, out bytesWritten);
    }
}
