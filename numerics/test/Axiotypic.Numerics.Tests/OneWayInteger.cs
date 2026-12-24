// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// A whole number of any size that converts to <see cref="double"/> and <typeparamref name="TOnly"/>, and from no other
/// type. A caller's own number may do the same, because <see cref="INumberBase{TSelf}"/> lets a conversion decline.
/// </summary>
internal readonly record struct OneWayInteger<TOnly>(BigInteger Value) : INumberBase<OneWayInteger<TOnly>>
{
    public static OneWayInteger<TOnly> One => new(1);
    public static OneWayInteger<TOnly> Zero => new(0);
    public static OneWayInteger<TOnly> AdditiveIdentity => Zero;
    public static OneWayInteger<TOnly> MultiplicativeIdentity => One;
    public static int Radix => 2;

    public static OneWayInteger<TOnly> operator +(OneWayInteger<TOnly> left, OneWayInteger<TOnly> right) => new(left.Value + right.Value);
    public static OneWayInteger<TOnly> operator -(OneWayInteger<TOnly> left, OneWayInteger<TOnly> right) => new(left.Value - right.Value);
    public static OneWayInteger<TOnly> operator *(OneWayInteger<TOnly> left, OneWayInteger<TOnly> right) => new(left.Value * right.Value);
    public static OneWayInteger<TOnly> operator /(OneWayInteger<TOnly> left, OneWayInteger<TOnly> right) => new(left.Value / right.Value);
    public static OneWayInteger<TOnly> operator +(OneWayInteger<TOnly> value) => value;
    public static OneWayInteger<TOnly> operator -(OneWayInteger<TOnly> value) => new(-value.Value);
    public static OneWayInteger<TOnly> operator ++(OneWayInteger<TOnly> value) => new(value.Value + 1);
    public static OneWayInteger<TOnly> operator --(OneWayInteger<TOnly> value) => new(value.Value - 1);

    public static OneWayInteger<TOnly> Abs(OneWayInteger<TOnly> value) => new(BigInteger.Abs(value.Value));
    public static bool IsCanonical(OneWayInteger<TOnly> value) => true;
    public static bool IsComplexNumber(OneWayInteger<TOnly> value) => false;
    public static bool IsEvenInteger(OneWayInteger<TOnly> value) => BigInteger.IsEvenInteger(value.Value);
    public static bool IsFinite(OneWayInteger<TOnly> value) => true;
    public static bool IsImaginaryNumber(OneWayInteger<TOnly> value) => false;
    public static bool IsInfinity(OneWayInteger<TOnly> value) => false;
    public static bool IsInteger(OneWayInteger<TOnly> value) => true;
    public static bool IsNaN(OneWayInteger<TOnly> value) => false;
    public static bool IsNegative(OneWayInteger<TOnly> value) => BigInteger.IsNegative(value.Value);
    public static bool IsNegativeInfinity(OneWayInteger<TOnly> value) => false;
    public static bool IsNormal(OneWayInteger<TOnly> value) => !value.Value.IsZero;
    public static bool IsOddInteger(OneWayInteger<TOnly> value) => BigInteger.IsOddInteger(value.Value);
    public static bool IsPositive(OneWayInteger<TOnly> value) => BigInteger.IsPositive(value.Value);
    public static bool IsPositiveInfinity(OneWayInteger<TOnly> value) => false;
    public static bool IsRealNumber(OneWayInteger<TOnly> value) => true;
    public static bool IsSubnormal(OneWayInteger<TOnly> value) => false;
    public static bool IsZero(OneWayInteger<TOnly> value) => value.Value.IsZero;
    public static OneWayInteger<TOnly> MaxMagnitude(OneWayInteger<TOnly> x, OneWayInteger<TOnly> y) => new(BigInteger.MaxMagnitude(x.Value, y.Value));
    public static OneWayInteger<TOnly> MaxMagnitudeNumber(OneWayInteger<TOnly> x, OneWayInteger<TOnly> y) => MaxMagnitude(x, y);
    public static OneWayInteger<TOnly> MinMagnitude(OneWayInteger<TOnly> x, OneWayInteger<TOnly> y) => new(BigInteger.MinMagnitude(x.Value, y.Value));
    public static OneWayInteger<TOnly> MinMagnitudeNumber(OneWayInteger<TOnly> x, OneWayInteger<TOnly> y) => MinMagnitude(x, y);

    public static bool TryConvertToChecked<TOther>(OneWayInteger<TOnly> value, [MaybeNullWhen(false)] out TOther result)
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

    public static bool TryConvertToSaturating<TOther>(OneWayInteger<TOnly> value, [MaybeNullWhen(false)] out TOther result)
        where TOther : INumberBase<TOther>
    {
        return TryConvertToChecked(value, out result);
    }

    public static bool TryConvertToTruncating<TOther>(OneWayInteger<TOnly> value, [MaybeNullWhen(false)] out TOther result)
        where TOther : INumberBase<TOther>
    {
        return TryConvertToChecked(value, out result);
    }

    public static bool TryConvertFromChecked<TOther>(TOther value, out OneWayInteger<TOnly> result)
        where TOther : INumberBase<TOther>
    {
        result = default;
        return false;
    }

    public static bool TryConvertFromSaturating<TOther>(TOther value, out OneWayInteger<TOnly> result)
        where TOther : INumberBase<TOther>
    {
        result = default;
        return false;
    }

    public static bool TryConvertFromTruncating<TOther>(TOther value, out OneWayInteger<TOnly> result)
        where TOther : INumberBase<TOther>
    {
        result = default;
        return false;
    }

    public static OneWayInteger<TOnly> Parse(string s, IFormatProvider? provider) => new(BigInteger.Parse(s, provider));
    public static OneWayInteger<TOnly> Parse(string s, NumberStyles style, IFormatProvider? provider) => new(BigInteger.Parse(s, style, provider));
    public static OneWayInteger<TOnly> Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => new(BigInteger.Parse(s, provider));
    public static OneWayInteger<TOnly> Parse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider) => new(BigInteger.Parse(s, style, provider));

    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider,
        out OneWayInteger<TOnly> result)
    {
        return TryParse(s.AsSpan(), NumberStyles.Integer, provider, out result);
    }

    public static bool TryParse([NotNullWhen(true)] string? s, NumberStyles style, IFormatProvider? provider,
        out OneWayInteger<TOnly> result)
    {
        return TryParse(s.AsSpan(), style, provider, out result);
    }

    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out OneWayInteger<TOnly> result)
    {
        return TryParse(s, NumberStyles.Integer, provider, out result);
    }

    public static bool TryParse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider,
        out OneWayInteger<TOnly> result)
    {
        var parsed = BigInteger.TryParse(s, style, provider, out var value);
        result = new(value);
        return parsed;
    }

    public string ToString(string? format, IFormatProvider? formatProvider) => Value.ToString(format, formatProvider);

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        Value.TryFormat(destination, out charsWritten, format, provider);
}
