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
    /// Gets the <see cref="double"/> nearest to a value less another one, times a power of two. Both must be finite, and
    /// <see cref="ExactUnits{T}.IsExact"/> true for the other type. <see cref="GetDistance"/> can be off by the last digit
    /// if the difference is just above the middle of two doubles.
    /// </summary>
    public static double GetNearestDifference<T>(Decimal64 value, T other, double scale)
        where T : struct, INumberBase<T>
    {
        _ = NumericsNumberHelper.TryReadDigits(value, out var digits, out var exponent);
        var multiplier = PowerOfTen(Math.Max(exponent, 0));
        var divisor = PowerOfTen(Math.Max(-exponent, 0));

        var units = new ExactUnits<T>([other]);
        var gap = (digits * multiplier * units.PerOne) - (units.Count(other) * divisor);
        var (nearest, power) = DivideScaled(gap, divisor * units.PerOne, isNearest: true);
        return double.ScaleB(nearest * scale, power);
    }

    /// <summary>Divides whole numbers, and takes the square root if asked.</summary>
    public static double Divide(BigInteger numerator, BigInteger denominator, bool squareRoot = false)
    {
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

    // Form a quotient with 60 to 62 significant bits, then let the conversion from long round it to
    // double. An even shift lets us take a square root without halving an odd exponent.
    private static (double Value, int Exponent) DivideScaled(
        BigInteger numerator, BigInteger denominator, bool isNearest = false)
    {
        if (numerator.IsZero)
        {
            return (0.0, 0);
        }

        var exponent = (int)(BigInteger.Abs(numerator).GetBitLength() - denominator.GetBitLength());
        var shift = 60 - (exponent & ~1);
        var (quotient, remainder) = shift >= 0
            ? BigInteger.DivRem(numerator << shift, denominator)
            : BigInteger.DivRem(numerator, denominator << -shift);
        var digits = (long)quotient;

        // A remainder puts the quotient past the middle of two doubles if the bits kept are exactly there. Setting the
        // last of them says so.
        if (isNearest && !remainder.IsZero)
        {
            digits += long.IsEvenInteger(digits) ? numerator.Sign : 0;
        }

        return (digits, -shift);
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
