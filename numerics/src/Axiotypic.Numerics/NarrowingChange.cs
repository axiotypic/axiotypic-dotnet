// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Rounds a change computed in <see cref="double"/> to a narrower type, with the result that rounding the exact change
/// once would give.
/// </summary>
internal static class NarrowingChange
{
    // The approximation is within a few units in the last place, which is well inside this relative distance.
    private const double Margin = 1.0 / (1L << 48);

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
            || !double.IsFinite(approximate)
            || TResult.CreateChecked(approximate * (1 - Margin)) == TResult.CreateChecked(approximate * (1 + Margin)))
        {
            return result;
        }

        // The change lies next to the point where the result type rounds the other way, and the first rounding may have
        // moved it onto or across that point.
        var from = Count(earlier);
        var difference = Count(value) - from;
        return TResult.CreateChecked(DivideToOdd(difference, isRatio ? from : UnitsPerOne<T>()));
    }

    /// <summary>
    /// Divides the change from one value to another by the earlier one, in whole numbers. The values can be outside the
    /// range of a <see cref="double"/>. They must be finite, the earlier one not zero, and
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
            : ExactUnits.Divide(from.Sign * difference, BigInteger.Abs(from)));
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

    // Every type counts in a unit small enough to make each of its values a whole number.
    private static BigInteger Count<T>(T item)
        where T : struct, INumberBase<T>
    {
        if (typeof(T) == typeof(decimal))
        {
            var number = decimal.CreateChecked(item);
            var whole = decimal.Truncate(number);
            return ((BigInteger)whole * UnitsPerOne<T>()) + (BigInteger)((number - whole) * 1e28m);
        }

        return NumericsNumberHelper.IsComputedInDouble<T>()
            ? ExactDouble.InSubnormalUnits(double.CreateChecked(item))
            : BigInteger.CreateChecked(item);
    }

    private static BigInteger UnitsPerOne<T>()
    {
        return typeof(T) == typeof(decimal) ? BigInteger.Pow(10, 28)
            : NumericsNumberHelper.IsComputedInDouble<T>() ? BigInteger.One << -ExactDouble.SubnormalExponent
            : BigInteger.One;
    }
}
