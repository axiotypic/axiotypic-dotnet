// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

internal static partial class NumericsNumberHelper
{
    /// <summary>Gets the powers of ten that a <see cref="double"/> holds exactly. The next one, 10²³, rounds.</summary>
    private static ReadOnlySpan<double> ExactPowersOfTen =>
    [
        1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11,
        1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22,
    ];

    /// <summary>
    /// Gets what is left of a finite value after subtracting <paramref name="rounded"/>, the <see cref="double"/> nearest
    /// to it. This takes a small part of the time of a conversion from <see cref="double"/> to a decimal type.
    /// </summary>
    /// <returns><see langword="false"/> if the last digit of the value does not stand for a power of ten between 10⁻²²
    /// and 10²², or if the value is not finite.</returns>
    internal static bool TryGetRoundingError(Decimal64 value, double rounded, out double error)
    {
        const long LargestDigits = 9_999_999_999_999_999;

        // The value is a whole number of up to 16 digits times a power of ten. IEEE 754-2019 describes these bits in
        // section 3.5.2. If the two after the sign are both set, the whole number has 54 bits and its first three are
        // left out. NaN and infinity then have an exponent far above 22.
        var bits = Decimal64.EncodeBinary(value);
        var isShort = (bits & (3UL << 61)) != 3UL << 61;
        var digits = (long)(isShort ? bits & ((1UL << 53) - 1) : (bits & ((1UL << 51) - 1)) | (1UL << 53));
        var exponent = (int)(bits >> (isShort ? 53 : 51) & 0x3FF) - 398;
        error = 0.0;

        // More digits than the type holds stand for zero.
        if (Math.Abs(exponent) >= ExactPowersOfTen.Length || digits > LargestDigits)
        {
            return false;
        }

        digits = Decimal64.IsNegative(value) ? -digits : digits;

        // A double holds all but the last bit of the digits.
        var high = (double)digits;
        var low = (double)(digits - (long)high);
        var power = ExactPowersOfTen[Math.Abs(exponent)];

        // The product with the power has up to 106 bits. It is so close to what it is subtracted from that the fused
        // operation leaves few of them, and does not round.
        error = exponent < 0
            ? (Math.FusedMultiplyAdd(-rounded, power, high) + low) / power
            : Math.FusedMultiplyAdd(high, power, -rounded) + (low * power);
        return true;
    }

    /// <summary>
    /// Gets the same as <see cref="GetDistance"/> for a <see cref="Decimal32"/> or <see cref="Decimal64"/>, with or
    /// without NA.
    /// </summary>
    private static double GetNarrowDecimalDistance<T>(T item, double origin, double scale)
        where T : struct, INumberBase<T>
    {
        if (IsDecimal64<T>() && double.IsFinite(origin))
        {
            var value = ConvertInputChecked<T, Decimal64>(item);
            var rounded = (double)value;

            if (TryGetRoundingError(value, rounded, out var error))
            {
                // Knuth's two-sum gives what the subtraction of the doubles rounds off. The value is less than 10³⁹, so
                // the difference cannot overflow.
                var difference = rounded - origin;
                var subtracted = difference - rounded;
                var rest = rounded - (difference - subtracted) - (origin + subtracted);
                return (difference + (rest + error)) * scale;
            }
        }

        var distance = SubtractInDecimal128(item, origin) * scale;

        // Finite values of opposite signs can be too far apart for a double unless they are scaled first.
        return double.IsInfinity(distance) ? SubtractInDecimal128(item, origin, scale) : distance;
    }
}
