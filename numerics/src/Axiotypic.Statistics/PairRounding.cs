// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Decides whether the differences within pairs vary only because the values were rounded to their types. Everything here is
/// exact, so the order of the pairs cannot matter.
/// </summary>
internal static class PairRounding
{
    /// <summary>
    /// Gets whether one difference would fit every pair, if each value stands for any number that its type rounds to it.
    /// One does for thirds, and for decimals paired with the nearest doubles. A whole number stands only for itself, if its
    /// type can hold thousandths at that size. Every value must be finite, and <see cref="ExactUnits{T}.IsExact"/> true for
    /// both types.
    /// </summary>
    public static bool CanExplainSpread<TX, TY>(ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        // Subtracting one number from every value cannot give them a spread, whatever it rounded.
        if (HasOneValue(x) || HasOneValue(y))
        {
            return false;
        }

        // The middle between two values rounds to one of them, so a range leaves out its ends. An exact pair has only one
        // difference, and that counts.
        var (low, high) = GetDifferences(x[0], y[0]);
        var excludesLow = ExactUnits.Compare(low, high) != 0;
        var excludesHigh = excludesLow;

        for (var i = 1; i < x.Length; i++)
        {
            var (nextLow, nextHigh) = GetDifferences(x[i], y[i]);
            var isRange = ExactUnits.Compare(nextLow, nextHigh) != 0;
            var lowOrder = ExactUnits.Compare(nextLow, low);
            var highOrder = ExactUnits.Compare(nextHigh, high);
            (low, excludesLow) = lowOrder > 0 ? (nextLow, isRange) : (low, excludesLow || (lowOrder == 0 && isRange));
            (high, excludesHigh) = highOrder < 0 ? (nextHigh, isRange) : (high, excludesHigh || (highOrder == 0 && isRange));

            var order = ExactUnits.Compare(low, high);

            if (order > 0 || (order == 0 && (excludesLow || excludesHigh)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasOneValue<T>(ReadOnlySpan<T> values)
        where T : struct, INumberBase<T>
    {
        foreach (var item in values)
        {
            if (item != values[0])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the ends of the range of differences that a pair can stand for.</summary>
    private static ((BigInteger Gap, BigInteger PerOne) Low, (BigInteger Gap, BigInteger PerOne) High)
        GetDifferences<TX, TY>(TX x, TY y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        var difference = ExactUnits.GetGap(x, y);
        var (belowX, aboveX) = GetRounding(x);
        var (belowY, aboveY) = GetRounding(y);

        return (
            ExactUnits.Subtract(ExactUnits.Subtract(difference, belowX), aboveY),
            ExactUnits.Add(ExactUnits.Add(difference, aboveX), belowY));
    }

    /// <summary>
    /// Gets how far below and above a value a number can be and still round to it. Whole numbers count as exact, apart from
    /// large ones.
    /// </summary>
    private static ((BigInteger Gap, BigInteger PerOne) Below, (BigInteger Gap, BigInteger PerOne) Above) GetRounding<T>(T value)
        where T : struct, INumberBase<T>
    {
        if (ExactUnits<T>.IsIntegerType)
        {
            return ((0, 1), (0, 1));
        }

        // The magnitude is a whole number of units, and a unit is a power of ten or two. The unit is the smallest for which
        // the type can hold that number of them.
        var (count, largest, exponent, smallest) = Read(value);
        var (radix, thousandth) = NumericsNumberHelper.IsComputedInDouble<T>() ? (2, -10) : (10, -3);

        // A number that rounds to a whole one is nearly always whole itself. That is less certain for a large one, because its
        // type has little or no room for a fraction.
        if (T.IsInteger(value) && exponent <= thousandth)
        {
            return ((0, 1), (0, 1));
        }

        // Measure in halves of the next smaller unit. Just below the smallest count of a unit, the type holds more digits, so a
        // number there is closer to its neighbors.
        var away = (BigInteger)radix;
        var towardZero = exponent == smallest ? away : BigInteger.Min(away, (2 * ((radix * count) - largest)) - 1);
        var places = Math.Abs(exponent - 1);
        var power = radix == 2 ? BigInteger.One << places : ExactUnits.PowerOfTen(places);
        var (multiplier, perOne) = exponent > 0 ? (power, (BigInteger)2) : (BigInteger.One, 2 * power);
        var (near, far) = ((towardZero * multiplier, perOne), (away * multiplier, perOne));
        return T.IsNegative(value) ? (far, near) : (near, far);
    }

    /// <summary>
    /// Reads the magnitude of a value as a number of units. Gets the largest number that the type can hold, the power of the
    /// unit, and the smallest power that the type has.
    /// </summary>
    private static (BigInteger Count, BigInteger Largest, int Exponent, int Smallest) Read<T>(T value)
        where T : struct, INumberBase<T>
    {
        if (typeof(T) == typeof(decimal))
        {
            const int Places = 28;
            var largest = (BigInteger)decimal.MaxValue;
            var count = BigInteger.Abs(new ExactUnits<T>([value]).Count(value));
            var exponent = -Places;

            for (; count > largest; exponent++)
            {
                count /= 10;
            }

            return (count, largest, exponent, -Places);
        }

        if (NumericsNumberHelper.IsDecimalFloatingPoint<T>())
        {
            var (digits, smallest) = NumericsNumberHelper.IsDecimal32<T>() ? (7, -101)
                : NumericsNumberHelper.IsDecimal64<T>() ? (16, -398)
                : (34, -6176);
            var magnitude = Decimal128.Abs(NumericsNumberHelper.ConvertToDecimal128(value));
            var exponent = T.IsZero(value) ? smallest : Math.Max(Decimal128.ILogB(magnitude) + 1 - digits, smallest);
            var count = Int128.CreateChecked(Decimal128.ScaleB(magnitude, -exponent));
            return (count, ExactUnits.PowerOfTen(digits) - 1, exponent, smallest);
        }
        else
        {
            var (bits, smallest) = Is<double>() ? (53, -1074)
                : Is<float>() ? (24, -149)
                : Is<BFloat16>() ? (8, -133)
                : (11, -24);
            var magnitude = Math.Abs(NumericsNumberHelper.ConvertInputChecked<T, double>(value));
            var exponent = T.IsZero(value) ? smallest : Math.Max(Math.ILogB(magnitude) + 1 - bits, smallest);
            return ((BigInteger)Math.ScaleB(magnitude, -exponent), (1L << bits) - 1, exponent, smallest);
        }

        static bool Is<TFloat>()
            where TFloat : struct, IBinaryFloatingPointIeee754<TFloat>, IMinMaxValue<TFloat>
        {
            return typeof(T) == typeof(TFloat) || typeof(T) == typeof(NaFloat<TFloat>);
        }
    }
}
