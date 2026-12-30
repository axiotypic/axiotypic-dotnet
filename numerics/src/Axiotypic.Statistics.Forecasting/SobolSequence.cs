// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Points that fill a cube of up to six dimensions evenly.</summary>
/// <remarks>
/// Each run of 2^k points that starts at a multiple of 2^k has one point in each of 2^k equal parts of every axis. The
/// direction numbers are those of Joe and Kuo (2008), https://doi.org/10.1137/070709359.
/// </remarks>
internal static class SobolSequence
{
    internal const int LargestDimension = 6;
    private const int Bits = 32;

    // For each axis after the first: the degree of its polynomial, the inner coefficients and the first direction numbers.
    private static readonly (int Degree, uint Coefficients, uint[] Start)[] s_polynomials =
    [
        (1, 0, [1]),
        (2, 1, [1, 3]),
        (3, 1, [1, 3, 1]),
        (3, 2, [1, 1, 1]),
        (4, 1, [1, 1, 3, 3]),
    ];

    private static readonly uint[][] s_directions = CreateDirections();

    /// <summary>Gets a point, moved by half of the smallest step so that no coordinate is zero.</summary>
    internal static double[] GetPoint(uint index, int dimensions)
    {
        var point = new double[dimensions];
        for (var axis = 0; axis < dimensions; axis++)
        {
            var value = 0u;
            for (var rest = index; rest != 0; rest &= rest - 1)
            {
                value ^= s_directions[axis][BitOperations.TrailingZeroCount(rest)];
            }

            point[axis] = Math.ScaleB(value + 0.5, -Bits);
        }

        return point;
    }

    private static uint[][] CreateDirections()
    {
        var directions = new uint[LargestDimension][];
        directions[0] = new uint[Bits];
        for (var bit = 0; bit < Bits; bit++)
        {
            directions[0][bit] = 1u << (Bits - 1 - bit);
        }

        for (var axis = 1; axis < LargestDimension; axis++)
        {
            var (degree, coefficients, start) = s_polynomials[axis - 1];
            var values = directions[axis] = new uint[Bits];
            for (var bit = 0; bit < Bits; bit++)
            {
                if (bit < degree)
                {
                    values[bit] = start[bit] << (Bits - 1 - bit);
                    continue;
                }

                values[bit] = values[bit - degree] ^ (values[bit - degree] >> degree);
                for (var k = 1; k < degree; k++)
                {
                    values[bit] ^= ((coefficients >> (degree - 1 - k)) & 1) * values[bit - k];
                }
            }
        }

        return directions;
    }
}
