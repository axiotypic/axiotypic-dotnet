// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>Makes decimal numbers from their digits and a power of ten, in a number type and as exact fractions.</summary>
internal static class DecimalNumbers
{
    public static T ParseDecimal<T>(BigInteger digits, int exponent)
        where T : struct, INumberBase<T>
    {
        return T.Parse(
            string.Create(CultureInfo.InvariantCulture, $"{digits}E{exponent}"),
            NumberStyles.Float,
            CultureInfo.InvariantCulture);
    }

    public static ExactFraction PowerOfTen(int exponent)
    {
        var power = BigInteger.Pow(10, Math.Abs(exponent));
        return exponent < 0 ? new(1, power) : new(power, 1);
    }
}
