// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using Apache.Arrow;
using Apache.Arrow.Types;

namespace Axiotypic.DataFrames.Arrow;

internal static class DecimalValues
{
    private static readonly Int128[] s_powers = PowersOfTen();

    internal static decimal Read(IArrowArray array, int index)
    {
        var decimals = (Decimal128Array)array;
        var coefficient = BinaryPrimitives.ReadInt128LittleEndian(decimals.GetBytes(index));
        var magnitude = Int128.Abs(coefficient);
        if (magnitude >= s_powers[decimals.Precision])
        {
            throw new InvalidDataException("The coefficient exceeds the declared decimal precision.");
        }

        // A common Arrow scale can add trailing zeros beyond the 96 bits of a .NET decimal.
        int scale = decimals.Scale;
        while (scale > 0 && (scale > 28 || magnitude >> 96 != 0) && magnitude % 10 == 0)
        {
            magnitude /= 10;
            scale--;
        }

        if (scale < 0)
        {
            magnitude = checked(magnitude * s_powers[-scale]);
            scale = 0;
        }

        if (scale > 28 || magnitude >> 96 != 0)
        {
            throw new InvalidDataException("The value does not fit a .NET decimal exactly.");
        }

        return new decimal((int)magnitude, (int)(magnitude >> 32), (int)(magnitude >> 64), coefficient < 0, (byte)scale);
    }

    internal static ValueWriter<decimal> Writer(IEnumerable<decimal> values)
    {
        int scale = 0;
        decimal largest = 0;
        foreach (var value in values)
        {
            scale = Math.Max(scale, value.Scale);
            largest = Math.Max(largest, decimal.Abs(value));
        }

        // Preserve trailing zeros when they fit. If a large integer needs the space,
        // reduce the scale only where doing so leaves every value unchanged.
        while (scale > 0 && (Int128)largest >= s_powers[38 - scale])
        {
            scale--;
        }

        return ValueWriter.Fixed<decimal, Int128>(new Decimal128Type(38, scale), value =>
        {
            Span<int> bits = stackalloc int[4];
            decimal.GetBits(value, bits);
            Int128 coefficient = (uint)bits[0] | ((Int128)(uint)bits[1] << 32) | ((Int128)(uint)bits[2] << 64);
            if (scale >= value.Scale)
            {
                coefficient *= s_powers[scale - value.Scale];
            }
            else
            {
                var divisor = s_powers[value.Scale - scale];
                if (coefficient % divisor != 0)
                {
                    throw new InvalidDataException("The common scale needs more than 38 digits.");
                }

                coefficient /= divisor;
            }

            return value < 0 ? -coefficient : coefficient;
        });
    }

    private static Int128[] PowersOfTen()
    {
        var result = new Int128[39];
        result[0] = 1;
        for (int i = 1; i < result.Length; i++)
        {
            result[i] = result[i - 1] * 10;
        }

        return result;
    }
}
