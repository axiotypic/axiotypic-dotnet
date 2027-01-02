// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// A number that converts to <see cref="double"/> and <typeparamref name="TOnly"/>, and from no other type. A caller's
/// own number may do the same, because <see cref="INumberBase{TSelf}"/> lets a conversion decline.
/// </summary>
internal readonly record struct OneWayNumber<TValue, TOnly>(TValue Value) : INumber<OneWayNumber<TValue, TOnly>>
    where TValue : struct, INumber<TValue>
{
    public static OneWayNumber<TValue, TOnly> One => new(TValue.One);
    public static OneWayNumber<TValue, TOnly> Zero => new(TValue.Zero);
    public static OneWayNumber<TValue, TOnly> AdditiveIdentity => Zero;
    public static OneWayNumber<TValue, TOnly> MultiplicativeIdentity => One;
    public static int Radix => TValue.Radix;

    public static OneWayNumber<TValue, TOnly> operator +(OneWayNumber<TValue, TOnly> left, OneWayNumber<TValue, TOnly> right) => new(left.Value + right.Value);
    public static OneWayNumber<TValue, TOnly> operator -(OneWayNumber<TValue, TOnly> left, OneWayNumber<TValue, TOnly> right) => new(left.Value - right.Value);
    public static OneWayNumber<TValue, TOnly> operator *(OneWayNumber<TValue, TOnly> left, OneWayNumber<TValue, TOnly> right) => new(left.Value * right.Value);
    public static OneWayNumber<TValue, TOnly> operator /(OneWayNumber<TValue, TOnly> left, OneWayNumber<TValue, TOnly> right) => new(left.Value / right.Value);
    public static OneWayNumber<TValue, TOnly> operator %(OneWayNumber<TValue, TOnly> left, OneWayNumber<TValue, TOnly> right) => new(left.Value % right.Value);
    public static OneWayNumber<TValue, TOnly> operator +(OneWayNumber<TValue, TOnly> value) => value;
    public static OneWayNumber<TValue, TOnly> operator -(OneWayNumber<TValue, TOnly> value) => new(-value.Value);
    public static OneWayNumber<TValue, TOnly> operator ++(OneWayNumber<TValue, TOnly> value) => new(value.Value + TValue.One);
    public static OneWayNumber<TValue, TOnly> operator --(OneWayNumber<TValue, TOnly> value) => new(value.Value - TValue.One);

    public static bool operator <(OneWayNumber<TValue, TOnly> left, OneWayNumber<TValue, TOnly> right) => left.Value < right.Value;
    public static bool operator >(OneWayNumber<TValue, TOnly> left, OneWayNumber<TValue, TOnly> right) => left.Value > right.Value;
    public static bool operator <=(OneWayNumber<TValue, TOnly> left, OneWayNumber<TValue, TOnly> right) => left.Value <= right.Value;
    public static bool operator >=(OneWayNumber<TValue, TOnly> left, OneWayNumber<TValue, TOnly> right) => left.Value >= right.Value;

    public int CompareTo(OneWayNumber<TValue, TOnly> other) => Value.CompareTo(other.Value);

    public int CompareTo(object? obj) => obj is OneWayNumber<TValue, TOnly> other ? CompareTo(other) : 1;

    public static OneWayNumber<TValue, TOnly> Abs(OneWayNumber<TValue, TOnly> value) => new(TValue.Abs(value.Value));
    public static bool IsCanonical(OneWayNumber<TValue, TOnly> value) => TValue.IsCanonical(value.Value);
    public static bool IsComplexNumber(OneWayNumber<TValue, TOnly> value) => TValue.IsComplexNumber(value.Value);
    public static bool IsEvenInteger(OneWayNumber<TValue, TOnly> value) => TValue.IsEvenInteger(value.Value);
    public static bool IsFinite(OneWayNumber<TValue, TOnly> value) => TValue.IsFinite(value.Value);
    public static bool IsImaginaryNumber(OneWayNumber<TValue, TOnly> value) => TValue.IsImaginaryNumber(value.Value);
    public static bool IsInfinity(OneWayNumber<TValue, TOnly> value) => TValue.IsInfinity(value.Value);
    public static bool IsInteger(OneWayNumber<TValue, TOnly> value) => TValue.IsInteger(value.Value);
    public static bool IsNaN(OneWayNumber<TValue, TOnly> value) => TValue.IsNaN(value.Value);
    public static bool IsNegative(OneWayNumber<TValue, TOnly> value) => TValue.IsNegative(value.Value);
    public static bool IsNegativeInfinity(OneWayNumber<TValue, TOnly> value) => TValue.IsNegativeInfinity(value.Value);
    public static bool IsNormal(OneWayNumber<TValue, TOnly> value) => TValue.IsNormal(value.Value);
    public static bool IsOddInteger(OneWayNumber<TValue, TOnly> value) => TValue.IsOddInteger(value.Value);
    public static bool IsPositive(OneWayNumber<TValue, TOnly> value) => TValue.IsPositive(value.Value);
    public static bool IsPositiveInfinity(OneWayNumber<TValue, TOnly> value) => TValue.IsPositiveInfinity(value.Value);
    public static bool IsRealNumber(OneWayNumber<TValue, TOnly> value) => TValue.IsRealNumber(value.Value);
    public static bool IsSubnormal(OneWayNumber<TValue, TOnly> value) => TValue.IsSubnormal(value.Value);
    public static bool IsZero(OneWayNumber<TValue, TOnly> value) => TValue.IsZero(value.Value);
    public static OneWayNumber<TValue, TOnly> MaxMagnitude(OneWayNumber<TValue, TOnly> x, OneWayNumber<TValue, TOnly> y) => new(TValue.MaxMagnitude(x.Value, y.Value));
    public static OneWayNumber<TValue, TOnly> MaxMagnitudeNumber(OneWayNumber<TValue, TOnly> x, OneWayNumber<TValue, TOnly> y) => new(TValue.MaxMagnitudeNumber(x.Value, y.Value));
    public static OneWayNumber<TValue, TOnly> MinMagnitude(OneWayNumber<TValue, TOnly> x, OneWayNumber<TValue, TOnly> y) => new(TValue.MinMagnitude(x.Value, y.Value));
    public static OneWayNumber<TValue, TOnly> MinMagnitudeNumber(OneWayNumber<TValue, TOnly> x, OneWayNumber<TValue, TOnly> y) => new(TValue.MinMagnitudeNumber(x.Value, y.Value));

    public static bool TryConvertToChecked<TOther>(OneWayNumber<TValue, TOnly> value, [MaybeNullWhen(false)] out TOther result)
        where TOther : INumberBase<TOther>
    {
        if (typeof(TOther) != typeof(double) && typeof(TOther) != typeof(TOnly))
        {
            result = default;
            return false;
        }

        result = TOther.CreateChecked(value.Value);
        return true;
    }

    public static bool TryConvertToSaturating<TOther>(OneWayNumber<TValue, TOnly> value, [MaybeNullWhen(false)] out TOther result)
        where TOther : INumberBase<TOther>
    {
        return TryConvertToChecked(value, out result);
    }

    public static bool TryConvertToTruncating<TOther>(OneWayNumber<TValue, TOnly> value, [MaybeNullWhen(false)] out TOther result)
        where TOther : INumberBase<TOther>
    {
        return TryConvertToChecked(value, out result);
    }

    public static bool TryConvertFromChecked<TOther>(TOther value, out OneWayNumber<TValue, TOnly> result)
        where TOther : INumberBase<TOther>
    {
        result = default;
        return false;
    }

    public static bool TryConvertFromSaturating<TOther>(TOther value, out OneWayNumber<TValue, TOnly> result)
        where TOther : INumberBase<TOther>
    {
        result = default;
        return false;
    }

    public static bool TryConvertFromTruncating<TOther>(TOther value, out OneWayNumber<TValue, TOnly> result)
        where TOther : INumberBase<TOther>
    {
        result = default;
        return false;
    }

    public static OneWayNumber<TValue, TOnly> Parse(string s, IFormatProvider? provider) => new(TValue.Parse(s, provider));
    public static OneWayNumber<TValue, TOnly> Parse(string s, NumberStyles style, IFormatProvider? provider) => new(TValue.Parse(s, style, provider));
    public static OneWayNumber<TValue, TOnly> Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => new(TValue.Parse(s, provider));
    public static OneWayNumber<TValue, TOnly> Parse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider) => new(TValue.Parse(s, style, provider));

    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider,
        out OneWayNumber<TValue, TOnly> result)
    {
        return TryParse(s.AsSpan(), NumberStyles.Float, provider, out result);
    }

    public static bool TryParse([NotNullWhen(true)] string? s, NumberStyles style, IFormatProvider? provider,
        out OneWayNumber<TValue, TOnly> result)
    {
        return TryParse(s.AsSpan(), style, provider, out result);
    }

    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out OneWayNumber<TValue, TOnly> result)
    {
        return TryParse(s, NumberStyles.Float, provider, out result);
    }

    public static bool TryParse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider,
        out OneWayNumber<TValue, TOnly> result)
    {
        var parsed = TValue.TryParse(s, style, provider, out var value);
        result = new(value);
        return parsed;
    }

    public string ToString(string? format, IFormatProvider? formatProvider) => Value.ToString(format, formatProvider);

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        Value.TryFormat(destination, out charsWritten, format, provider);
}
