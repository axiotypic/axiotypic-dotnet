// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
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

    /// <summary>Gets a point of one scrambled copy of the sequence, moved by half of the smallest step so that no coordinate is
    /// zero.</summary>
    /// <param name="index">The point, from zero.</param>
    /// <param name="dimensions">The number of coordinates.</param>
    /// <param name="scramble">Which copy, or zero for the sequence itself. Runs of one sequence almost repeat each other, with
    /// a small shift. Different copies do not, and each fills the cube as evenly as the sequence.</param>
    internal static double[] GetPoint(uint index, int dimensions, uint scramble)
    {
        var point = new double[dimensions];
        for (var axis = 0; axis < dimensions; axis++)
        {
            var value = 0u;
            for (var rest = index; rest != 0; rest &= rest - 1)
            {
                value ^= s_directions[axis][BitOperations.TrailingZeroCount(rest)];
            }

            if (scramble != 0)
            {
                value = Scramble(value, Hash((scramble * LargestDimension) + (uint)axis));
            }

            point[axis] = Math.ScaleB(value + 0.5, -Bits);
        }

        return point;
    }

    // Permute the digits of a coordinate so that each choice depends only on the digits above it. That is Owen's scrambling, with
    // the hash of Laine and Karras in the form of Burley (2020), https://jcgt.org/published/0009/04/01/.
    private static uint Scramble(uint value, uint seed)
    {
        value = Reverse(value) + seed;
        value ^= value * 0x6c50b47cu;
        value ^= value * 0xb82f1e52u;
        value ^= value * 0xc7afe638u;
        value ^= value * 0x8d22f6e6u;
        return Reverse(value);
    }

    private static uint Reverse(uint value)
    {
        value = (value >> 1 & 0x55555555u) | ((value & 0x55555555u) << 1);
        value = (value >> 2 & 0x33333333u) | ((value & 0x33333333u) << 2);
        value = (value >> 4 & 0x0f0f0f0fu) | ((value & 0x0f0f0f0fu) << 4);
        return BinaryPrimitives.ReverseEndianness(value);
    }

    // The finalizer of MurmurHash3, so that neighboring copies and axes get unrelated seeds.
    private static uint Hash(uint value)
    {
        value ^= value >> 16;
        value *= 0x85ebca6bu;
        value ^= value >> 13;
        value *= 0xc2b2ae35u;
        return value ^ (value >> 16);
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
