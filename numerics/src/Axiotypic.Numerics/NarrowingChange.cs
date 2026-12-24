// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Rounds a change computed in <see cref="double"/> to a narrower type, with the result that rounding the exact change
/// once would give.
/// </summary>
/// <remarks>
/// The exception is a value that cannot be read exactly, such as a fraction in a caller's own type. The result is then
/// the approximate change rounded again, so it can be one unit in the last place away.
/// </remarks>
internal static class NarrowingChange
{
    // The approximation is within a few units in the last place, which is well inside this relative distance.
    private const double Margin = 1.0 / (1L << 48);

    // Decimal32 values round when they become doubles, and the change between two of them can be 10⁷ times as small as
    // they are. The rounding is then up to 10⁷ / 2⁵², or 2.2e-9, of the change.
    private const double Decimal32Margin = 1.0 / (1L << 28);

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
        var margin = typeof(T) == typeof(Decimal32) || typeof(T) == typeof(NaFloat<Decimal32>)
            ? Decimal32Margin
            : Margin;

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
            || TResult.CreateChecked(approximate * (1 - margin)) != TResult.CreateChecked(approximate * (1 + margin))
                ? RoundExact(value, earlier, isRatio, result)
                : result;
    }

    /// <summary>
    /// Rounds the exact change once. Returns <paramref name="approximate"/> if the values cannot be read exactly.
    /// </summary>
    private static TResult RoundExact<T, TResult>(T value, T earlier, bool isRatio, TResult approximate)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        if (ExactUnits<T>.IsExact)
        {
            var units = new ExactUnits<T>([value, earlier]);
            return Divide(units.Count(value), units.Count(earlier), units.PerOne);
        }

        // The conversion of a caller's own type to BigInteger may drop a fraction, so use it only for whole numbers.
        return T.IsInteger(value)
            && T.IsInteger(earlier)
            && INumberConversion<T>.ToChecked(value, out BigInteger wholeValue)
            && INumberConversion<T>.ToChecked(earlier, out BigInteger wholeEarlier)
                ? Divide(wholeValue, wholeEarlier, BigInteger.One)
                : approximate;

        TResult Divide(BigInteger to, BigInteger from, BigInteger perOne)
        {
            return TResult.CreateChecked(DivideToOdd(to - from, isRatio ? from : perOne));
        }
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
