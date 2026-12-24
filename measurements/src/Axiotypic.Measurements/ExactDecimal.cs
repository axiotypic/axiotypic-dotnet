// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Measurements;

// Input is a syntactically valid JSON number. Accumulate only significant digits,
// so excess precision cannot round into a domain or collapse two category codes.
internal static class ExactDecimal
{
    private static readonly UInt128 MaxCoefficient = (UInt128)decimal.MaxValue;

    internal static bool TryParse(ReadOnlySpan<byte> token, out decimal value)
    {
        value = default;
        bool negative = token[0] == '-';
        if (negative)
        {
            token = token[1..];
        }

        int exponentAt = token.IndexOfAny((byte)'e', (byte)'E');
        var digits = exponentAt < 0 ? token : token[..exponentAt];
        int last = digits.Length - 1;
        while (last >= 0 && digits[last] is (byte)'0' or (byte)'.')
        {
            last--;
        }

        if (last < 0)
        {
            return true;
        }

        int exponent = 0;
        if (exponentAt >= 0 && !int.TryParse(token[(exponentAt + 1)..], NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out exponent))
        {
            return false;
        }

        int point = digits.IndexOf((byte)'.');
        int fractionalDigits = point < 0 ? 0 : digits.Length - point - 1;
        // The discarded suffix can include the decimal point, as in 1200.00.
        int trailingZeros = digits.Length - last - 1 - (point > last ? 1 : 0);
        long scale = fractionalDigits - trailingZeros - (long)exponent;

        if (scale is < -28 or > 28)
        {
            return false;
        }

        UInt128 coefficient = 0;
        for (int i = 0; i <= last; i++)
        {
            if (digits[i] != '.')
            {
                coefficient = coefficient * 10 + (uint)(digits[i] - '0');
                if (coefficient > MaxCoefficient)
                {
                    return false;
                }
            }
        }

        while (scale < 0)
        {
            coefficient *= 10;
            if (coefficient > MaxCoefficient)
            {
                return false;
            }

            scale++;
        }

        value = new decimal(unchecked((int)coefficient), unchecked((int)(coefficient >> 32)),
            unchecked((int)(coefficient >> 64)), negative, (byte)scale);
        return true;
    }
}
