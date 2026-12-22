// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json.Serialization;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics;

/// <summary>
/// Represents an instant as the whole number of milliseconds since the Unix epoch (1970-01-01T00:00:00Z).
/// </summary>
[JsonConverter(typeof(JsonDateTime64NumberConverter))]
public readonly record struct DateTime64 : IBinaryInteger<DateTime64>, IMinMaxValue<DateTime64>
{
    internal const long MinMilliseconds = -62135596800000L;
    internal const long MaxMilliseconds = 253402300799999L;

    /// <summary>Gets the minimum representable <see cref="DateTime64"/> value (year 0001 UTC).</summary>
    public static DateTime64 MinValue { get; } = new(MinMilliseconds);

    /// <summary>Gets the maximum representable <see cref="DateTime64"/> value (year 9999 UTC).</summary>
    public static DateTime64 MaxValue { get; } = new(MaxMilliseconds);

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

    /// <summary>Gets the date component (in UTC) of this value.</summary>
    public DateTime Date => DateTimeOffset.FromUnixTimeMilliseconds(TotalMilliseconds).Date;

    /// <summary>
    /// Gets the local <see cref="System.DateTime"/> representation of this value, with
    /// <see cref="DateTimeKind.Local"/>. Use <see cref="UtcDateTime"/> for the UTC time.
    /// </summary>
    public DateTime DateTime => DateTimeOffset.FromUnixTimeMilliseconds(TotalMilliseconds).LocalDateTime;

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
    public static DateTime64 Now => DateTimeOffset.Now;

    /// <summary>Gets a <see cref="DateTime64"/> representing the current instant.</summary>
    public static DateTime64 UtcNow => DateTimeOffset.UtcNow;

    /// <summary>Creates a <see cref="DateTime64"/> from the specified number of milliseconds since the Unix epoch.</summary>
    public static DateTime64 FromUnixTimeMilliseconds(long milliseconds)
    {
        return new(milliseconds);
    }

    /// <summary>Creates a <see cref="DateTime64"/> from the specified number of seconds since the Unix epoch.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside the supported range.</exception>
    /// <exception cref="OverflowException">The number of milliseconds does not fit in a <see cref="long"/>.</exception>
    public static DateTime64 FromUnixTimeSeconds(long seconds)
    {
        return new(checked(seconds * 1000));
    }

    /// <summary>Gets the value 1 (1 millisecond after the Unix epoch).</summary>
    public static DateTime64 One { get; } = new(1L);

    static int INumberBase<DateTime64>.Radix { get; } = 2;

    /// <summary>Gets the value 0 (the Unix epoch).</summary>
    public static DateTime64 Zero { get; } = new(0L);

    static DateTime64 IAdditiveIdentity<DateTime64, DateTime64>.AdditiveIdentity => Zero;

    static DateTime64 IMultiplicativeIdentity<DateTime64, DateTime64>.MultiplicativeIdentity => One;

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

    /// <inheritdoc/>
    public static DateTime64 Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return FromResult(long.Parse(s, provider));
    }

    /// <inheritdoc/>
    public static DateTime64 Parse(string s, IFormatProvider? provider)
    {
        return FromResult(long.Parse(s, provider));
    }

    static bool INumberBase<DateTime64>.TryConvertFromChecked<TOther>(TOther value, out DateTime64 result)
    {
        if (NumericsNumberHelper.TryConvertToInt64Checked(value, out var ms))
        {
            result = FromResult(ms);
            return true;
        }

        result = default;
        return false;
    }

    static bool INumberBase<DateTime64>.TryConvertFromSaturating<TOther>(TOther value, out DateTime64 result)
    {
        if (NumericsNumberHelper.TryConvertToInt64Saturating(value, out var ms))
        {
            result = new DateTime64(Math.Clamp(ms, MinMilliseconds, MaxMilliseconds));
            return true;
        }

        result = default;
        return false;
    }

    static bool INumberBase<DateTime64>.TryConvertFromTruncating<TOther>(TOther value, out DateTime64 result)
    {
        if (NumericsNumberHelper.TryConvertToInt64Truncating(value, out var ms))
        {
            result = new DateTime64(Math.Clamp(ms, MinMilliseconds, MaxMilliseconds));
            return true;
        }

        result = default;
        return false;
    }

    static bool INumberBase<DateTime64>.TryConvertToChecked<TOther>(DateTime64 value, out TOther result)
    {
        return TryConvertInt64ToChecked(value.TotalMilliseconds, out result);
    }

    static bool INumberBase<DateTime64>.TryConvertToSaturating<TOther>(DateTime64 value, out TOther result)
    {
        return TryConvertInt64ToSaturating(value.TotalMilliseconds, out result);
    }

    static bool INumberBase<DateTime64>.TryConvertToTruncating<TOther>(DateTime64 value, out TOther result)
    {
        return TryConvertInt64ToTruncating(value.TotalMilliseconds, out result);
    }

    // Mirrors the BCL's CreateChecked: one side of each pair of types implements the conversion.
    private static bool TryConvertInt64ToChecked<TOther>(long value, out TOther result)
        where TOther : INumberBase<TOther>
    {
        if (typeof(TOther) == typeof(long))
        {
            result = (TOther)(object)value;
            return true;
        }

        return TOther.TryConvertFromChecked(value, out result!) || InvokeTryConvertToChecked<long, TOther>(value, out result!);
    }

    private static bool InvokeTryConvertToChecked<TSource, TOther>(TSource value, out TOther result)
        where TSource : INumberBase<TSource>
        where TOther : INumberBase<TOther>
    {
        return TSource.TryConvertToChecked(value, out result!);
    }

    // Mirrors the BCL's CreateSaturating: one side of each pair of types implements the conversion.
    private static bool TryConvertInt64ToSaturating<TOther>(long value, out TOther result)
        where TOther : INumberBase<TOther>
    {
        if (typeof(TOther) == typeof(long))
        {
            result = (TOther)(object)value;
            return true;
        }

        return TOther.TryConvertFromSaturating(value, out result!) || InvokeTryConvertToSaturating<long, TOther>(value, out result!);
    }

    private static bool InvokeTryConvertToSaturating<TSource, TOther>(TSource value, out TOther result)
        where TSource : INumberBase<TSource>
        where TOther : INumberBase<TOther>
    {
        return TSource.TryConvertToSaturating(value, out result!);
    }

    // Mirrors the BCL's CreateTruncating: one side of each pair of types implements the conversion.
    private static bool TryConvertInt64ToTruncating<TOther>(long value, out TOther result)
        where TOther : INumberBase<TOther>
    {
        if (typeof(TOther) == typeof(long))
        {
            result = (TOther)(object)value;
            return true;
        }

        return TOther.TryConvertFromTruncating(value, out result!) || InvokeTryConvertToTruncating<long, TOther>(value, out result!);
    }

    private static bool InvokeTryConvertToTruncating<TSource, TOther>(TSource value, out TOther result)
        where TSource : INumberBase<TSource>
        where TOther : INumberBase<TOther>
    {
        return TSource.TryConvertToTruncating(value, out result!);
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
        if (long.TryParse(s, style, provider, out var ms) && ms is >= MinMilliseconds and <= MaxMilliseconds)
        {
            result = new DateTime64(ms);
            return true;
        }

        result = default;
        return false;
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out DateTime64 result)
    {
        if (long.TryParse(s, NumberStyles.Integer, provider, out var ms) && ms is >= MinMilliseconds and <= MaxMilliseconds)
        {
            result = new DateTime64(ms);
            return true;
        }

        result = default;
        return false;
    }

    /// <inheritdoc/>
    public static bool TryParse(string? s, IFormatProvider? provider, out DateTime64 result)
    {
        if (long.TryParse(s, NumberStyles.Integer, provider, out var ms) && ms is >= MinMilliseconds and <= MaxMilliseconds)
        {
            result = new DateTime64(ms);
            return true;
        }

        result = default;
        return false;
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

    /// <summary>
    /// Returns the millisecond count as text for the current culture. Without this the record's own
    /// text is used, which lists every property and formats the dates for the current culture.
    /// </summary>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return TotalMilliseconds.ToString(format, formatProvider);
    }

    /// <inheritdoc/>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        return TotalMilliseconds.TryFormat(destination, out charsWritten, format, provider);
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
            : ThrowHelper.ThrowArgumentException<int>($"Object must be of type {nameof(DateTime64)}.");
    }

    /// <inheritdoc/>
    public int CompareTo(DateTime64 other)
    {
        return TotalMilliseconds.CompareTo(other.TotalMilliseconds);
    }

    // Parsing and arithmetic overflow as they do for other number types. The constructor reports a bad argument
    // instead, which would name a parameter that the caller did not pass.
    private static DateTime64 FromResult(long milliseconds)
    {
        return milliseconds is < MinMilliseconds or > MaxMilliseconds
            ? throw new OverflowException("The value is outside the range of DateTime64.")
            : new DateTime64(milliseconds);
    }

    /// <summary>Returns a new value that is the sum of this value and <paramref name="value"/>.</summary>
    /// <exception cref="OverflowException">The sum is outside the supported range.</exception>
    public DateTime64 Add(DateTime64 value)
    {
        return FromResult(TotalMilliseconds + value.TotalMilliseconds);
    }

    private DateTime64 Divide(DateTime64 value)
    {
        return new(TotalMilliseconds / value.TotalMilliseconds);
    }

    private DateTime64 Multiply(DateTime64 value)
    {
        return FromResult(checked(TotalMilliseconds * value.TotalMilliseconds));
    }

    private DateTime64 Subtract(DateTime64 value)
    {
        return FromResult(TotalMilliseconds - value.TotalMilliseconds);
    }

    static DateTime64 IUnaryPlusOperators<DateTime64, DateTime64>.operator +(DateTime64 value)
    {
        return value;
    }

    static DateTime64 IAdditionOperators<DateTime64, DateTime64, DateTime64>.operator +(DateTime64 left, DateTime64 right)
    {
        return left.Add(right);
    }

    static DateTime64 IUnaryNegationOperators<DateTime64, DateTime64>.operator -(DateTime64 value)
    {
        return FromResult(-value.TotalMilliseconds);
    }

    static DateTime64 ISubtractionOperators<DateTime64, DateTime64, DateTime64>.operator -(DateTime64 left, DateTime64 right)
    {
        return left.Subtract(right);
    }

    static DateTime64 IIncrementOperators<DateTime64>.operator ++(DateTime64 value)
    {
        return value.Add(One);
    }

    static DateTime64 IDecrementOperators<DateTime64>.operator --(DateTime64 value)
    {
        return value.Subtract(One);
    }

    static DateTime64 IMultiplyOperators<DateTime64, DateTime64, DateTime64>.operator *(DateTime64 left, DateTime64 right)
    {
        return left.Multiply(right);
    }

    static DateTime64 IDivisionOperators<DateTime64, DateTime64, DateTime64>.operator /(DateTime64 left, DateTime64 right)
    {
        return left.Divide(right);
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

    /// <summary>Returns the remainder when dividing one <see cref="DateTime64"/>'s milliseconds by another's.</summary>
    public static DateTime64 operator %(DateTime64 left, DateTime64 right)
    {
        return Remainder(left, right);
    }

    /// <summary>Returns the remainder when dividing one <see cref="DateTime64"/>'s milliseconds by another's.</summary>
    public static DateTime64 Remainder(DateTime64 left, DateTime64 right)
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
    public static implicit operator DateTime64(DateTimeOffset value)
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
