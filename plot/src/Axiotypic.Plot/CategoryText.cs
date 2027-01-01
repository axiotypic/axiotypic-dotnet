// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Writes the key of a category that has no value label, in the invariant culture.</summary>
internal static class CategoryText
{
    /// <summary>Writes a declared category as its source spells it, such as 1.00 or -0.</summary>
    public static string Declare(object? category) => Convert.ToString(category, CultureInfo.InvariantCulture) ?? "";

    /// <summary>Writes a category that no source declares, with the same text for equal numbers of one type.</summary>
    /// <remarks>The text has no trailing zeros after the decimal point and no sign on a zero.</remarks>
    public static string Infer(object category) => category switch
    {
        // The divisor has as many decimals as a decimal can hold, so the exact quotient keeps only those that it needs.
        decimal number => Declare(number / 1.0000000000000000000000000000m),
        double number => WriteBinary(number),
        float number => WriteBinary(number),
        Half number => WriteBinary(number),
        BFloat16 number => WriteBinary(number),
        NFloat number => WriteBinary(number),
        Decimal32 number => DecimalText<Decimal32>.Write(number),
        Decimal64 number => DecimalText<Decimal64>.Write(number),
        Decimal128 number => DecimalText<Decimal128>.Write(number),
        NaFloat<double> number => Infer((double)number),
        NaFloat<float> number => Infer((float)number),
        NaFloat<Half> number => Infer((Half)number),
        NaFloat<BFloat16> number => Infer((BFloat16)number),
        NaFloat<NFloat> number => Infer((NFloat)number),
        NaFloat<Decimal32> number => Infer((Decimal32)number),
        NaFloat<Decimal64> number => Infer((Decimal64)number),
        NaFloat<Decimal128> number => Infer((Decimal128)number),
        _ => Declare(category),
    };

    private static string WriteBinary<T>(T number)
        where T : IBinaryFloatingPointIeee754<T> => T.IsZero(number) ? "0" : Declare(number);

    /// <summary>Writes the decimal types of IEEE 754, which can hold one number with several exponents.</summary>
    private static class DecimalText<T>
        where T : IFloatingPointIeee754<T>
    {
        // One with as many digits as the type can hold. Adding the smallest number rounds it back to one and fills in the zeros.
        private static readonly T _paddedOne = T.One + T.Epsilon;

        // Ten to the number of those digits.
        private static readonly T _limit = T.One / (T.One - T.BitDecrement(T.One));

        public static string Write(T number)
        {
            if (T.IsZero(number))
            {
                return "0";
            }

            // The quotient has the fewest digits, so 100 becomes 1E+02. Adding zero restores 100 where it fits.
            var reduced = number / _paddedOne;
            var text = Declare(T.Abs(reduced) < _limit ? reduced + T.Zero : reduced);

            // At the largest exponents a number has no shorter form, as in 1.000000E+96.
            var end = text.IndexOf('E', StringComparison.Ordinal);
            return end < 0 || !text.Contains('.', StringComparison.Ordinal) ? text
                : string.Concat(text.AsSpan(0, end).TrimEnd('0').TrimEnd('.'), text.AsSpan(end));
        }
    }
}
