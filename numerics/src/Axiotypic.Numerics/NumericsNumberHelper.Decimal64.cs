// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

// Every way of subtracting here gives the double nearest to the exact difference. Equal differences are then equal
// doubles, whichever way each pair of values takes, and a t-test finds no spread where there is none.
internal static partial class NumericsNumberHelper
{
    // Every whole number up to this converts to a double without rounding.
    private const long LargestExactInteger = 1L << 53;

    private const long LargestDecimal64Digits = 9_999_999_999_999_999;

    // The digits of 10³⁴ - 1.
    private static Int128 LargestDecimal128Digits => new(0x0001_ED09_BEAD_87C0, 0x378D_8E63_FFFF_FFFF);

    /// <summary>Gets the powers of ten that a <see cref="double"/> holds exactly. The next one, 10²³, rounds.</summary>
    private static ReadOnlySpan<double> ExactPowersOfTen =>
    [
        1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11,
        1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22,
    ];

    /// <summary>
    /// Gets the <see cref="double"/> nearest to a value less another one, times a power of two. If the other value is of a
    /// longer decimal type, the difference first rounds to the 34 digits of a <see cref="Decimal128"/>.
    /// </summary>
    /// <returns><see langword="false"/> if the other value is of the caller's own integer type and does not convert to
    /// <see cref="BigInteger"/>, or if one is not finite.</returns>
    internal static bool TryGetNearestDifference<T>(Decimal64 value, T other, double scale, out double difference)
        where T : struct, INumberBase<T>
    {
        bool isFound;

        if (IsDecimal64<T>())
        {
            isFound = TrySubtract(value, ConvertInputChecked<T, Decimal64>(other), out difference);
        }
        else if (ConvertsExactlyToDouble<T>() || ExactUnits<T>.IsIntegerType)
        {
            // An integer rounds only if it is larger than 2⁵³, and then never to less than that.
            var origin = ConvertInputChecked<T, double>(other);
            isFound = ConvertsExactlyToDouble<T>() || Math.Abs(origin) < LargestExactInteger
                ? TrySubtractDouble(value, origin, out difference)
                : TrySubtractLongInteger(value, other, origin, out difference);
        }
        else if (FitsDecimal128<T>())
        {
            var distance = value - ConvertToDecimal128(other);
            isFound = TryConvert(distance, out difference);

            if (!isFound && Decimal128.IsFinite(distance))
            {
                difference = ExactUnits.GetNearestDifference(Decimal64.Zero, -distance, scale);
                return true;
            }
        }
        else
        {
            difference = double.NaN;
            return false;
        }

        if (isFound)
        {
            difference *= scale;
            return true;
        }

        if (ExactUnits<T>.IsExact && Decimal64.IsFinite(value) && T.IsFinite(other))
        {
            difference = ExactUnits.GetNearestDifference(value, other, scale);
            return true;
        }

        return false;
    }

    /// <summary>Subtracts whole numbers of the smaller unit of two values.</summary>
    /// <returns><see langword="false"/> if the units are too far apart, if the difference is near an end of the range of a
    /// <see cref="double"/> or too close to the middle of two, or if a value is not finite.</returns>
    private static bool TrySubtract(Decimal64 x, Decimal64 y, out double difference)
    {
        difference = double.NaN;

        if (!TryReadDigits(x, out var digitsX, out var exponentX) || !TryReadDigits(y, out var digitsY, out var exponentY))
        {
            return false;
        }

        var exponent = Math.Min(exponentX, exponentY);

        // A long holds 10¹⁸, and an Int128 the product with 16 digits.
        if (Math.Max(exponentX, exponentY) - exponent > 18)
        {
            return false;
        }

        var count = Math.BigMul(digitsX, (long)ExactPowersOfTen[exponentX - exponent])
            - Math.BigMul(digitsY, (long)ExactPowersOfTen[exponentY - exponent]);

        if (Math.Abs(exponent) < ExactPowersOfTen.Length)
        {
            return TryMultiplyByPowerOfTen(count, exponent, out difference);
        }

        // Decimal64 does not round a difference of up to 16 digits.
        difference = Int128.Abs(count) <= LargestDecimal64Digits ? (double)(x - y) : double.NaN;
        return double.IsNormal(difference) || difference == 0.0;
    }

    /// <summary>
    /// Subtracts a <see cref="double"/>, without converting it to a decimal type, which is slow.
    /// </summary>
    /// <returns><see langword="false"/> if the last digit of the value does not stand for a power of ten between 10⁻⁴⁴
    /// and 10²², if one is not finite, or if the difference is too close to the middle of two doubles.</returns>
    private static bool TrySubtractDouble(Decimal64 value, double origin, out double difference)
    {
        difference = double.NaN;

        if (!TryReadDigits(value, out var digits, out var exponent) || exponent is < -44 or > 22)
        {
            return false;
        }

        // A double holds all but the last bit of the digits.
        var high = (double)digits;
        var low = (double)(digits - (long)high);

        if (exponent < -22)
        {
            return TrySubtractFromSmall(high, low, ExactPowersOfTen[-22 - exponent], origin, out difference);
        }

        var power = ExactPowersOfTen[Math.Abs(exponent)];
        var rounded = (double)value;
        var distance = rounded - origin;

        if (exponent < 0 && 4.0 * Math.Abs(distance) * power / (1L << -exponent) <= Math.Abs(origin))
        {
            // The origin times the power has up to 106 bits. It is so close to the digits that the fused operation leaves
            // at most 53 of them, and does not round. Only the division does.
            difference = (Math.FusedMultiplyAdd(-origin, power, high) + low) / power;
            return true;
        }

        // The same operation is exact with the double nearest to the value. This gives what that conversion rounded off.
        var error = exponent < 0
            ? (Math.FusedMultiplyAdd(-rounded, power, high) + low) / power
            : Math.FusedMultiplyAdd(high, power, -rounded) + (low * power);

        // Knuth's two-sum gives what the subtraction rounded off. The value is less than 10³⁹, so nothing overflows.
        var subtracted = distance - rounded;
        var rest = rounded - (distance - subtracted) - (origin + subtracted);
        var correction = rest + error;

        // Only the division and the last sum can have rounded, each by at most half of the last bit. If both ends of what
        // that leaves in doubt give the same difference, it is the nearest.
        var isExact = error == 0.0 || (exponent >= 0 && rest == 0.0);
        var doubt = isExact ? 0.0 : (Math.Abs(error) + Math.Abs(correction)) * (1.0 / (1L << 52));
        difference = distance + (correction - doubt);
        return difference == distance + (correction + doubt);
    }

    /// <summary>
    /// Subtracts a <see cref="double"/> from the digits <paramref name="high"/> + <paramref name="low"/>, divided by 10²² and
    /// by <paramref name="power"/>. A <see cref="double"/> holds both of these powers of ten, but may not hold their product.
    /// </summary>
    /// <returns><see langword="false"/> if the difference is too close to the middle of two doubles, or if the origin is not
    /// finite.</returns>
    private static bool TrySubtractFromSmall(double high, double low, double power, double origin, out double difference)
    {
        // Get the digits divided by 10²², and the origin times the power, each with what it rounded off.
        var value = high / 1e22;
        var valueRest = (Math.FusedMultiplyAdd(-value, 1e22, high) + low) / 1e22;
        var product = origin * power;
        var productRest = Math.FusedMultiplyAdd(origin, power, -product);

        // Subtract them with Knuth's two-sum, and divide by the power.
        var distance = value - product;
        var subtracted = distance - value;
        var rest = value - (distance - subtracted) - (product + subtracted) + (valueRest - productRest);
        var quotient = distance / power;
        var quotientRest = Math.FusedMultiplyAdd(-quotient, power, distance);
        var correction = (quotientRest + rest) / power;

        // The two-sum and the fused operations are exact. At most seven others round, each by up to half of the last bit of
        // one of these numbers.
        var doubt = (Math.Abs(valueRest) + Math.Abs(productRest) + Math.Abs(rest) + Math.Abs(quotientRest)) / power
            * (1.0 / (1L << 50));
        difference = quotient + (correction - doubt);
        return difference == quotient + (correction + doubt);
    }

    /// <summary>Subtracts an integer that a <see cref="double"/> may have to round.</summary>
    /// <returns><see langword="false"/> if the difference can be too large for an <see cref="Int128"/> or is too close to
    /// the middle of two doubles, or if one is not finite.</returns>
    private static bool TrySubtractLongInteger<T>(Decimal64 value, T integer, double rounded, out double difference)
        where T : struct, INumberBase<T>
    {
        // Leave room for the rounding of the integer. An Int128 holds more than 10³⁸.
        const double Limit = 1e37;

        difference = double.NaN;

        if (!TryReadDigits(value, out var digits, out var exponent) || Math.Abs(exponent) >= ExactPowersOfTen.Length)
        {
            return false;
        }

        var multiplier = ExactPowersOfTen[Math.Max(exponent, 0)];
        var perOne = ExactPowersOfTen[Math.Max(-exponent, 0)];

        return Math.Abs(digits) * multiplier < Limit
            && Math.Abs(rounded) * perOne < Limit
            && INumberConversion<T>.ToChecked(integer, out Int128 whole)
            && TryMultiplyByPowerOfTen(
                (digits * (Int128)multiplier) - (whole * (Int128)perOne), Math.Min(exponent, 0), out difference);
    }

    /// <summary>
    /// Gets the <see cref="double"/> nearest to a difference. The conversion that .NET provides rounds some whole numbers
    /// exactly in the middle of two doubles the wrong way if they end in zeros after the decimal point. Equal differences
    /// could then give different doubles.
    /// </summary>
    /// <returns><see langword="false"/> if the difference is too close to the middle of two doubles, if it is near an end of
    /// the range of a <see cref="double"/>, or if it is not finite.</returns>
    private static bool TryConvert(Decimal128 difference, out double nearest)
    {
        if (TryReadDigits(difference, out var digits, out var exponent) && Math.Abs(exponent) < ExactPowersOfTen.Length)
        {
            return TryMultiplyByPowerOfTen(digits, exponent, out nearest);
        }

        // A whole number with so many decimal places would have more digits than the type, so .NET gives the nearest.
        nearest = (double)difference;
        return double.IsNormal(nearest);
    }

    /// <summary>
    /// Gets the <see cref="double"/> nearest to a whole number of up to 10³⁸ times a power of ten from 10⁻²² to 10²².
    /// </summary>
    /// <returns><see langword="false"/> if the product is too close to the middle of two doubles.</returns>
    private static bool TryMultiplyByPowerOfTen(Int128 number, int exponent, out double product)
    {
        var power = ExactPowersOfTen[Math.Abs(exponent)];

        if (Int128.Abs(number) <= LargestExactInteger)
        {
            // Both are exact, so only this rounds.
            product = exponent < 0 ? (long)number / power : (long)number * power;
            return true;
        }

        var high = (double)number;

        if (exponent == 0)
        {
            product = high;
            return true;
        }

        // The fused operation gets what the division or product before it rounded off.
        var low = (double)(number - (Int128)high);
        double rest;

        if (exponent < 0)
        {
            product = high / power;
            rest = (Math.FusedMultiplyAdd(-product, power, high) + low) / power;
            low /= power;
        }
        else
        {
            product = high * power;
            low *= power;
            rest = Math.FusedMultiplyAdd(high, power, -product) + low;
        }

        // The fused operation is exact. At most three others round, each by up to half of the last bit. If both ends of what
        // that leaves in doubt give the same double, it is the nearest.
        var doubt = (Math.Abs(rest) + Math.Abs(low)) * (1.0 / (1L << 51));
        var lower = product + (rest - doubt);
        product += rest + doubt;
        return lower == product;
    }

    /// <summary>Reads a finite value as a whole number of up to 16 digits and the power of ten to multiply it by.</summary>
    internal static bool TryReadDigits(Decimal64 value, out long digits, out int exponent)
    {
        // IEEE 754-2019 describes these bits in section 3.5.2. If the two after the sign are both set, the whole number has
        // 54 bits and its first three are left out. If the two after those are set too, the value is not finite.
        var bits = Decimal64.EncodeBinary(value);
        var isShort = (bits & (3UL << 61)) != 3UL << 61;
        digits = (long)(isShort ? bits & ((1UL << 53) - 1) : (bits & ((1UL << 51) - 1)) | (1UL << 53));
        exponent = (int)(bits >> (isShort ? 53 : 51) & 0x3FF) - 398;

        // More digits than the type holds stand for zero.
        digits = digits > LargestDecimal64Digits ? 0L : Decimal64.IsNegative(value) ? -digits : digits;
        return (bits & (15UL << 59)) != 15UL << 59;
    }

    /// <summary>Reads a finite value as a whole number of up to 34 digits and the power of ten to multiply it by.</summary>
    internal static bool TryReadDigits(Decimal128 value, out Int128 digits, out int exponent)
    {
        // These bits are like those of a Decimal64, but a whole number that needs more than 113 of them always has more
        // digits than the type holds.
        var bits = Decimal128.EncodeBinary(value);
        var isShort = (bits >> 125 & 3) != 3;
        digits = (Int128)(bits & ((UInt128.One << 113) - UInt128.One));
        exponent = (int)(bits >> 113 & 0x3FFF) - 6176;
        digits = !isShort || digits > LargestDecimal128Digits ? 0 : Decimal128.IsNegative(value) ? -digits : digits;
        return (bits >> 123 & 15) != 15;
    }

    /// <summary>
    /// Gets the same as <see cref="GetDistance"/> for a <see cref="Decimal32"/> or <see cref="Decimal64"/>, with or
    /// without NA.
    /// </summary>
    private static double GetNarrowDecimalDistance<T>(T item, double origin, double scale)
        where T : struct, INumberBase<T>
    {
        if (IsDecimal64<T>()
            && TryGetNearestDifference(ConvertInputChecked<T, Decimal64>(item), origin, scale, out var difference))
        {
            return difference;
        }

        return SubtractInDecimal128(item, origin) * scale;
    }
}
