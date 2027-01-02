// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>Calculates with whole numbers of units, so that nothing rounds before the result.</summary>
internal static class ExactUnits
{
    private static readonly BigInteger[] s_powersOfTen =
        [.. Enumerable.Range(0, 64).Select(exponent => BigInteger.Pow(10, exponent))];

    /// <summary>Gets a power of ten. Most are in a table, because working one out can take longer than the division.</summary>
    public static BigInteger PowerOfTen(int exponent)
    {
        return exponent < s_powersOfTen.Length ? s_powersOfTen[exponent] : BigInteger.Pow(10, exponent);
    }

    /// <summary>
    /// Gets how far <paramref name="x"/> less <paramref name="y"/> is from <paramref name="difference"/>, rounded once.
    /// All must be finite, and <see cref="ExactUnits{T}.IsExact"/> true for both types.
    /// </summary>
    /// <returns>A value and the power of two to multiply it by, because the product can be too large for a
    /// <see cref="double"/>.</returns>
    public static (double Value, int Exponent) GetDistance<TX, TY>(TX x, TY y, double difference)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        var (gap, perOne) = GetGap(x, y);
        var tested = new ExactUnits<double>([difference]);
        return DivideScaled((gap * tested.PerOne) - (tested.Count(difference) * perOne), perOne * tested.PerOne);
    }

    /// <summary>
    /// Gets the <see cref="double"/> nearest to <paramref name="x"/> less <paramref name="y"/>, multiplied by
    /// <paramref name="scale"/>, which must be a power of two. It rounds once, so pairs with the same difference give
    /// the same answer. Both values must be finite, and <see cref="ExactUnits{T}.IsExact"/> true for both types.
    /// </summary>
    public static double Subtract<TX, TY>(TX x, TY y, double scale)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        var (gap, perOne) = GetGap(x, y);
        return RoundOnce(gap, perOne, scale);
    }

    /// <summary>
    /// Gets the same as <see cref="Subtract"/> for a <see cref="Decimal64"/>, which takes less time to read.
    /// </summary>
    public static double GetNearestDifference<T>(Decimal64 value, T other, double scale)
        where T : struct, INumberBase<T>
    {
        _ = NumericsNumberHelper.TryReadDigits(value, out var digits, out var exponent);
        var multiplier = PowerOfTen(Math.Max(exponent, 0));
        var divisor = PowerOfTen(Math.Max(-exponent, 0));

        var units = new ExactUnits<T>([other]);
        var gap = (digits * multiplier * units.PerOne) - (units.Count(other) * divisor);
        return RoundOnce(gap, divisor * units.PerOne, scale);
    }

    /// <summary>
    /// Divides by a positive whole number and rounds once. The square root, if asked for, is less exact, because it
    /// rounds the quotient first.
    /// </summary>
    public static double Divide(BigInteger numerator, BigInteger denominator, bool squareRoot = false)
    {
        // A scaled quotient rounds once on conversion to double. If restoring the exponent can make
        // it subnormal, round directly at subnormal spacing to avoid a second rounding.
        if (!squareRoot && denominator.GetBitLength() - BigInteger.Abs(numerator).GetBitLength() >= 1022)
        {
            return RoundOnce(numerator, denominator, 1.0);
        }

        var (value, exponent) = DivideScaled(numerator, denominator);
        return squareRoot ? Math.ScaleB(Math.Sqrt(value), exponent / 2) : Math.ScaleB(value, exponent);
    }

    /// <summary>
    /// Gets the exact difference as a number of units, and how many of them make one. Both must be finite, and
    /// <see cref="ExactUnits{T}.IsExact"/> true for both types.
    /// </summary>
    public static (BigInteger Gap, BigInteger PerOne) GetGap<TX, TY>(TX x, TY y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        if (typeof(TX) == typeof(TY))
        {
            var other = (TX)(object)y;
            var units = new ExactUnits<TX>([x, other]);
            return (units.Count(x) - units.Count(other), units.PerOne);
        }

        var unitX = new ExactUnits<TX>([x]);
        var unitY = new ExactUnits<TY>([y]);
        return ((unitX.Count(x) * unitY.PerOne) - (unitY.Count(y) * unitX.PerOne), unitX.PerOne * unitY.PerOne);
    }

    /// <summary>Adds two numbers that each have their own unit, as <see cref="GetGap"/> gives them.</summary>
    public static (BigInteger Gap, BigInteger PerOne) Add(
        (BigInteger Gap, BigInteger PerOne) x, (BigInteger Gap, BigInteger PerOne) y)
    {
        if (x.PerOne == y.PerOne)
        {
            return (x.Gap + y.Gap, x.PerOne);
        }

        // Use the largest unit that serves both. Otherwise it would get smaller with each number in a long sum.
        var shared = BigInteger.GreatestCommonDivisor(x.PerOne, y.PerOne);
        var scaleX = y.PerOne / shared;
        return ((x.Gap * scaleX) + (y.Gap * (x.PerOne / shared)), x.PerOne * scaleX);
    }

    /// <summary>Subtracts two numbers that each have their own unit.</summary>
    public static (BigInteger Gap, BigInteger PerOne) Subtract(
        (BigInteger Gap, BigInteger PerOne) x, (BigInteger Gap, BigInteger PerOne) y)
    {
        return Add(x, (-y.Gap, y.PerOne));
    }

    /// <summary>Compares two numbers that each have their own unit.</summary>
    public static int Compare((BigInteger Gap, BigInteger PerOne) x, (BigInteger Gap, BigInteger PerOne) y)
    {
        return x.PerOne == y.PerOne ? x.Gap.CompareTo(y.Gap) : (x.Gap * y.PerOne).CompareTo(y.Gap * x.PerOne);
    }

    /// <summary>
    /// Gets the <see cref="double"/> nearest to a number of units times <paramref name="scale"/>, a power of two.
    /// </summary>
    private static double RoundOnce(BigInteger gap, BigInteger perOne, double scale)
    {
        // Scale the count first. A result below the normal range has fewer bits than others, so scaling it afterward
        // would round it again.
        var scaled = ExactProductSum.FromFixedPoint(gap, -Math.ILogB(scale));
        return scaled.GetSum(ExactProductSum.FromFixedPoint(perOne, 0));
    }

    /// <summary>Divides by a positive whole number and rounds once.</summary>
    /// <returns>A value and the power of two to multiply it by.</returns>
    /// <remarks>
    /// This forms a quotient with 60 to 62 significant bits, then lets the conversion from long round it to double. An even
    /// shift lets the caller take a square root without halving an odd exponent.
    /// </remarks>
    public static (double Value, int Exponent) DivideScaled(BigInteger numerator, BigInteger denominator)
    {
        if (numerator.IsZero)
        {
            return (0.0, 0);
        }

        var exponent = (int)(BigInteger.Abs(numerator).GetBitLength() - denominator.GetBitLength());
        var shift = 60 - (exponent & ~1);
        var quotient = (long)BigInteger.DivRem(
            numerator << Math.Max(shift, 0), denominator << Math.Max(-shift, 0), out var rest);

        // An odd last bit stands for what is left over. Without it, a quotient just past the middle between two doubles
        // would round as if it were in the middle.
        if (!rest.IsZero && long.IsEvenInteger(quotient))
        {
            quotient += numerator.Sign;
        }

        return (quotient, -shift);
    }
}

/// <summary>
/// Reads finite values as whole numbers of a unit small enough for all of them. Use it only if <see cref="IsExact"/> is
/// true, or if rounding a value to <see cref="double"/> first does no harm.
/// </summary>
internal readonly struct ExactUnits<T>
    where T : struct, INumberBase<T>
{
    private const decimal DecimalScale = 1e28m;

    // A unit is 2 to the power of minus this, or 10 for a decimal floating-point type.
    private readonly int _places;

    public ExactUnits(ReadOnlySpan<T> values)
    {
        if (typeof(T) == typeof(decimal))
        {
            PerOne = (BigInteger)DecimalScale;
            return;
        }

        if (IsDecimalFloatingPoint)
        {
            foreach (var item in values)
            {
                _places = Math.Max(_places, -ReadDecimal(item).Exponent);
            }

            PerOne = ExactUnits.PowerOfTen(_places);
            return;
        }

        if (!IsIntegerType)
        {
            foreach (var item in values)
            {
                _places = Math.Max(_places, FractionBits(double.CreateChecked(item)));
            }
        }

        PerOne = BigInteger.One << _places;
    }

    public BigInteger PerOne { get; }

    // An integer can have more digits than a double, so read it directly.
    public static bool IsIntegerType { get; } = NumericsNumberHelper.IsIntegerType<T>();

    // Whether Count reads every value without rounding. The caller's own integer may not convert to BigInteger.
    public static bool IsExact { get; } = IsIntegerType
        ? INumberConversion<T>.ToChecked(T.Zero, out BigInteger _)
        : typeof(T) == typeof(decimal) || IsDecimalFloatingPoint || NumericsNumberHelper.IsComputedInDouble<T>();

    // Reading one of these through a double would round its fraction, and merge values that differ only in the last
    // of their digits.
    private static bool IsDecimalFloatingPoint => NumericsNumberHelper.IsDecimalFloatingPoint<T>();

    public BigInteger Count(T item)
    {
        if (typeof(T) == typeof(decimal))
        {
            var number = decimal.CreateChecked(item);
            var whole = decimal.Truncate(number);
            return ((BigInteger)whole * PerOne) + (BigInteger)((number - whole) * DecimalScale);
        }

        if (IsDecimalFloatingPoint)
        {
            var (digits, exponent) = ReadDecimal(item);
            return digits * ExactUnits.PowerOfTen(_places + exponent);
        }

        if (IsIntegerType)
        {
            return BigInteger.CreateChecked(item);
        }

        // Move only this value's fractional bits into the integer part in double precision. Applying
        // the whole column's shift to a large value could overflow before conversion to BigInteger.
        var value = double.CreateChecked(item);
        var bits = FractionBits(value);
        return (BigInteger)Math.ScaleB(value, bits) << (_places - bits);
    }

    // Get a whole number and the power of ten to multiply it by. Decimal128 holds every value of the narrower types.
    // BigInteger does not convert from it, but Int128 does, and has room for all its 34 digits. The first of them
    // has the exponent that ILogB gives, and the last is 33 places lower.
    private static (BigInteger Digits, int Exponent) ReadDecimal(T item)
    {
        if (NumericsNumberHelper.IsDecimal64<T>())
        {
            // The bits of this type give the same number in much less time.
            _ = NumericsNumberHelper.TryReadDigits(
                NumericsNumberHelper.ConvertInputChecked<T, Decimal64>(item), out var digits, out var power);
            return (digits, digits == 0L ? 0 : power);
        }

        var value = Decimal128.CreateChecked(item);
        if (value == Decimal128.Zero)
        {
            return (BigInteger.Zero, 0);
        }

        var exponent = Decimal128.ILogB(value) - 33;
        return (Int128.CreateChecked(Decimal128.ScaleB(value, -exponent)), exponent);
    }

    private static int FractionBits(double value)
    {
        return double.IsInteger(value) ? 0 : Math.Min(1074, 52 - Math.ILogB(value));
    }
}
