// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
#pragma warning disable IDE0005 // Some of the projects that link this file import the namespace everywhere.
using System.Globalization;
#pragma warning restore IDE0005
using System.Numerics;

namespace Axiotypic.TestNumbers;

/// <summary>
/// A number whose checked conversion works for 0 and 1, declines 3 and throws for any other value, as
/// <see cref="INumberBase{TSelf}.TryConvertToChecked{TOther}"/> allows. No number in .NET does either for a double.
/// </summary>
/// <param name="Value">The value.</param>
/// <param name="OnConversion">Called at the start of each checked conversion, for a test that counts or cancels.</param>
internal readonly record struct UnconvertibleNumber(int Value, Action? OnConversion = null) : INumberBase<UnconvertibleNumber>
{
    public static UnconvertibleNumber One => new(1);
    public static UnconvertibleNumber Zero => new(0);
    public static UnconvertibleNumber AdditiveIdentity => Zero;
    public static UnconvertibleNumber MultiplicativeIdentity => One;
    public static int Radix => 2;

    public static UnconvertibleNumber operator +(UnconvertibleNumber left, UnconvertibleNumber right) => new(left.Value + right.Value);
    public static UnconvertibleNumber operator -(UnconvertibleNumber left, UnconvertibleNumber right) => new(left.Value - right.Value);
    public static UnconvertibleNumber operator *(UnconvertibleNumber left, UnconvertibleNumber right) => new(left.Value * right.Value);
    public static UnconvertibleNumber operator /(UnconvertibleNumber left, UnconvertibleNumber right) => new(left.Value / right.Value);
    public static UnconvertibleNumber operator +(UnconvertibleNumber value) => value;
    public static UnconvertibleNumber operator -(UnconvertibleNumber value) => new(-value.Value);
    public static UnconvertibleNumber operator ++(UnconvertibleNumber value) => new(value.Value + 1);
    public static UnconvertibleNumber operator --(UnconvertibleNumber value) => new(value.Value - 1);

    public static UnconvertibleNumber Abs(UnconvertibleNumber value) => new(Math.Abs(value.Value));
    public static bool IsCanonical(UnconvertibleNumber value) => true;
    public static bool IsComplexNumber(UnconvertibleNumber value) => false;
    public static bool IsEvenInteger(UnconvertibleNumber value) => int.IsEvenInteger(value.Value);
    public static bool IsFinite(UnconvertibleNumber value) => true;
    public static bool IsImaginaryNumber(UnconvertibleNumber value) => false;
    public static bool IsInfinity(UnconvertibleNumber value) => false;
    public static bool IsInteger(UnconvertibleNumber value) => true;
    public static bool IsNaN(UnconvertibleNumber value) => false;
    public static bool IsNegative(UnconvertibleNumber value) => value.Value < 0;
    public static bool IsNegativeInfinity(UnconvertibleNumber value) => false;
    public static bool IsNormal(UnconvertibleNumber value) => value.Value != 0;
    public static bool IsOddInteger(UnconvertibleNumber value) => int.IsOddInteger(value.Value);
    public static bool IsPositive(UnconvertibleNumber value) => value.Value >= 0;
    public static bool IsPositiveInfinity(UnconvertibleNumber value) => false;
    public static bool IsRealNumber(UnconvertibleNumber value) => true;
    public static bool IsSubnormal(UnconvertibleNumber value) => false;
    public static bool IsZero(UnconvertibleNumber value) => value.Value == 0;
    public static UnconvertibleNumber MaxMagnitude(UnconvertibleNumber x, UnconvertibleNumber y) => new(int.MaxMagnitude(x.Value, y.Value));
    public static UnconvertibleNumber MaxMagnitudeNumber(UnconvertibleNumber x, UnconvertibleNumber y) => new(int.MaxMagnitude(x.Value, y.Value));
    public static UnconvertibleNumber MinMagnitude(UnconvertibleNumber x, UnconvertibleNumber y) => new(int.MinMagnitude(x.Value, y.Value));
    public static UnconvertibleNumber MinMagnitudeNumber(UnconvertibleNumber x, UnconvertibleNumber y) => new(int.MinMagnitude(x.Value, y.Value));

    public static bool TryConvertToChecked<TOther>(UnconvertibleNumber value, [MaybeNullWhen(false)] out TOther result)
        where TOther : INumberBase<TOther>
    {
        value.OnConversion?.Invoke();
        if (value.Value == 3)
        {
            result = default;
            return false;
        }

        return value.Value is 0 or 1
            ? TryConvertToTruncating(value, out result)
            : throw new OverflowException("The value does not fit.");
    }

    public static bool TryConvertToSaturating<TOther>(UnconvertibleNumber value, [MaybeNullWhen(false)] out TOther result)
        where TOther : INumberBase<TOther>
    {
        result = TOther.CreateTruncating(value.Value);
        return true;
    }

    public static bool TryConvertToTruncating<TOther>(UnconvertibleNumber value, [MaybeNullWhen(false)] out TOther result)
        where TOther : INumberBase<TOther>
    {
        result = TOther.CreateTruncating(value.Value);
        return true;
    }

    public static bool TryConvertFromChecked<TOther>(TOther value, out UnconvertibleNumber result) where TOther : INumberBase<TOther>
    {
        result = default;
        return false;
    }

    public static bool TryConvertFromSaturating<TOther>(TOther value, out UnconvertibleNumber result) where TOther : INumberBase<TOther>
    {
        result = default;
        return false;
    }

    public static bool TryConvertFromTruncating<TOther>(TOther value, out UnconvertibleNumber result) where TOther : INumberBase<TOther>
    {
        result = default;
        return false;
    }

    public static UnconvertibleNumber Parse(string s, IFormatProvider? provider) => new(int.Parse(s, provider));
    public static UnconvertibleNumber Parse(string s, NumberStyles style, IFormatProvider? provider) => new(int.Parse(s, style, provider));
    public static UnconvertibleNumber Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => new(int.Parse(s, provider));
    public static UnconvertibleNumber Parse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider) => new(int.Parse(s, style, provider));

    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider,
        out UnconvertibleNumber result)
    {
        var parsed = int.TryParse(s, provider, out var value);
        result = new(value);
        return parsed;
    }

    public static bool TryParse([NotNullWhen(true)] string? s, NumberStyles style, IFormatProvider? provider,
        out UnconvertibleNumber result)
    {
        var parsed = int.TryParse(s, style, provider, out var value);
        result = new(value);
        return parsed;
    }

    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider,
        out UnconvertibleNumber result)
    {
        var parsed = int.TryParse(s, provider, out var value);
        result = new(value);
        return parsed;
    }

    public static bool TryParse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider,
        out UnconvertibleNumber result)
    {
        var parsed = int.TryParse(s, style, provider, out var value);
        result = new(value);
        return parsed;
    }

    public string ToString(string? format, IFormatProvider? formatProvider) => Value.ToString(format, formatProvider);

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        Value.TryFormat(destination, out charsWritten, format, provider);
}
