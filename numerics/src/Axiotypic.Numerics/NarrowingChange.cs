// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Rounds a change computed in <see cref="double"/> to a narrower type, with the result that rounding the exact change
/// once would give.
/// </summary>
/// <remarks>
/// The exception is a value that cannot be read exactly, such as a decimal fraction in a caller's own type. The result
/// is then the approximate change rounded again, so it can be one unit in the last place away.
/// </remarks>
internal static class NarrowingChange
{
    // The approximation is within a few units in the last place, which is well inside this relative distance.
    private const double Margin = 1.0 / (1L << 48);

    // About twice the smallest normal double. Below that, a double holds fewer digits, or none.
    private const double SmallDifference = 4.5e-308;

    /// <summary>Converts the approximate change from one value to another.</summary>
    /// <param name="approximate">The change in double precision.</param>
    /// <param name="value">The later value.</param>
    /// <param name="earlier">The earlier value.</param>
    /// <param name="isRatio">Whether the change is divided by the earlier value.</param>
    public static TResult Round<T, TResult>(double approximate, T value, T earlier, bool isRatio)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        var result = TResult.CreateChecked(approximate);

        if (typeof(TResult) == typeof(double)
            || typeof(TResult) == typeof(NaFloat<double>)
            || !double.IsFinite(approximate))
        {
            return result;
        }

        // Close decimal values can have a difference too small for a double, although the ratio is not. The difference
        // between two doubles is exact when it is that small.
        var lostDigits = isRatio
            && T.Radix == 10
            && value != earlier
            && Math.Abs(approximate * double.CreateChecked(earlier)) < SmallDifference;

        // The change can also lie next to the point where the result type rounds the other way. The first rounding may
        // then have moved it onto or across that point.
        return lostDigits
            || TResult.CreateChecked(approximate * (1 - Margin)) != TResult.CreateChecked(approximate * (1 + Margin))
                ? TResult.CreateChecked(GetExact(approximate, value, earlier, isRatio))
                : result;
    }

    /// <summary>
    /// Gets a number that rounds to the same result as the exact change. Returns <paramref name="approximate"/> if the
    /// values cannot be read exactly.
    /// </summary>
    private static double GetExact<T>(double approximate, T value, T earlier, bool isRatio)
        where T : struct, INumberBase<T>
    {
        if (ExactUnits<T>.IsExact)
        {
            return Read(value, earlier);
        }

        // The conversion of a caller's own type to BigInteger may drop a fraction, so use it only for whole numbers.
        if (T.IsInteger(value)
            && T.IsInteger(earlier)
            && INumberConversion<T>.ToChecked(value, out BigInteger wholeValue)
            && INumberConversion<T>.ToChecked(earlier, out BigInteger wholeEarlier))
        {
            return Read(wholeValue, wholeEarlier);
        }

        // A double holds every NFloat, and the real part of every Complex, which is what a saturating conversion gives.
        // It may also hold every value of a caller's own binary type.
        if (T.Radix == 2
            && INumberConversion<T>.ToSaturating(value, out double doubleValue)
            && INumberConversion<T>.ToSaturating(earlier, out double doubleEarlier)
            && double.IsFinite(doubleValue)
            && double.IsFinite(doubleEarlier))
        {
            // Close values of a wider type can become the same double. The change between them is then far from the
            // approximate one.
            var change = Read(doubleValue, doubleEarlier);
            return Math.Abs(change - approximate) <= Math.Abs(approximate) * Margin ? change : approximate;
        }

        return approximate;

        double Read<TNumber>(TNumber to, TNumber from)
            where TNumber : struct, INumberBase<TNumber>
        {
            var units = new ExactUnits<TNumber>([to, from]);
            var origin = units.Count(from);
            return DivideToOdd(units.Count(to) - origin, isRatio ? origin : units.PerOne);
        }
    }

    /// <summary>
    /// Divides the change from one value to another by the earlier one, in whole numbers, and rounds the result once. The
    /// values can be outside the range of a <see cref="double"/>. They must be finite, the earlier one not zero, and
    /// <see cref="ExactUnits{T}.IsExact"/> true.
    /// </summary>
    public static TResult DivideExact<T, TResult>(T value, T earlier)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        var units = new ExactUnits<T>([value, earlier]);
        var from = units.Count(earlier);
        var difference = units.Count(value) - from;

        return TResult.CreateChecked(NumericsNumberHelper.IsNarrowerThanDouble<TResult>()
            ? DivideToOdd(difference, from)
            : ExactProductSum.FromFixedPoint(difference, 0).GetSum(ExactProductSum.FromFixedPoint(from, 0)));
    }

    /// <summary>
    /// Divides, and sets the last bit of a quotient that is not exact. Such a value is never halfway between two values
    /// of a narrower type, so rounding it again gives the same result as rounding the exact quotient.
    /// </summary>
    private static double DivideToOdd(BigInteger numerator, BigInteger denominator)
    {
        const int Bits = 53;
        var negative = numerator.Sign * denominator.Sign < 0;
        numerator = BigInteger.Abs(numerator);
        denominator = BigInteger.Abs(denominator);

        // The quotient has 53 or 54 bits before the last shift.
        var shift = Bits - (int)(numerator.GetBitLength() - denominator.GetBitLength());
        var (quotient, remainder) = shift >= 0
            ? BigInteger.DivRem(numerator << shift, denominator)
            : BigInteger.DivRem(numerator, denominator << -shift);
        var digits = (long)quotient;
        var isExact = remainder.IsZero;

        if (digits >= 1L << Bits)
        {
            isExact &= (digits & 1) == 0;
            digits >>= 1;
            shift--;
        }

        var magnitude = Math.ScaleB(isExact ? digits : digits | 1, -shift);
        return negative ? -magnitude : magnitude;
    }
}
