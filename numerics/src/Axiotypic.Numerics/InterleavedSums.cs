// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Axiotypic.Numerics;

/// <summary>Adds doubles in an order that does not depend on the processor's vector width.</summary>
/// <remarks>
/// Each block of <see cref="Lanes"/> values adds one value to each of as many running sums. The sums combine
/// in a fixed tree, and the values after the last whole block follow from left to right. The 256-bit, 128-bit
/// and scalar paths give the same bits. A span shorter than one block is added from left to right.
/// </remarks>
internal static class InterleavedSums
{
    /// <summary>The number of running sums, and so the length of a block.</summary>
    public const int Lanes = 8;

    /// <summary>Holds one value for each lane.</summary>
    [InlineArray(Lanes)]
    internal struct Block
    {
        private double _element;
    }

    /// <summary>Returns the sum of the values.</summary>
    public static double Sum(ReadOnlySpan<double> values)
    {
        var blocks = values.Length - (values.Length % Lanes);
        var total = blocks == 0 ? 0.0 : SumBlocks(values[..blocks]);

        return total + SumFromLeft(values[blocks..]);
    }

    /// <summary>Returns the sum of the values, added from left to right, as the values after the blocks are.</summary>
    public static double SumFromLeft(ReadOnlySpan<double> values)
    {
        var sum = 0.0;
        foreach (var value in values)
        {
            sum += value;
        }

        return sum;
    }

    /// <summary>
    /// Returns the sum and the sum of squares of the deviations <c>(value - center) * scale</c>.
    /// </summary>
    /// <remarks>A scale of one leaves each deviation as subtracted, and a power of two scales it exactly unless
    /// it overflows or becomes subnormal.</remarks>
    public static (double Sum, double Squares) Deviations(ReadOnlySpan<double> values, double center, double scale)
    {
        var blocks = values.Length - (values.Length % Lanes);
        var (sum, squares) = blocks == 0 ? (0.0, 0.0) : DeviationBlocks(values[..blocks], center, scale);

        var tailSum = 0.0;
        var tailSquares = 0.0;
        foreach (var value in values[blocks..])
        {
            var deviation = (value - center) * scale;
            tailSum += deviation;
            tailSquares += deviation * deviation;
        }

        return (sum + tailSum, squares + tailSquares);
    }

    private static double SumBlocks(ReadOnlySpan<double> values)
    {
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<double> low = default, high = default;
            for (var i = 0; i < values.Length; i += Lanes)
            {
                low += Vector256.Create(values.Slice(i, 4));
                high += Vector256.Create(values.Slice(i + 4, 4));
            }

            return Combine(low, high);
        }

        if (Vector128.IsHardwareAccelerated)
        {
            Vector128<double> first = default, second = default, third = default, fourth = default;
            for (var i = 0; i < values.Length; i += Lanes)
            {
                first += Vector128.Create(values.Slice(i, 2));
                second += Vector128.Create(values.Slice(i + 2, 2));
                third += Vector128.Create(values.Slice(i + 4, 2));
                fourth += Vector128.Create(values.Slice(i + 6, 2));
            }

            return Combine(first, second, third, fourth);
        }

        Span<double> sums = stackalloc double[Lanes];
        sums.Clear();
        for (var i = 0; i < values.Length; i += Lanes)
        {
            for (var lane = 0; lane < Lanes; lane++)
            {
                sums[lane] += values[i + lane];
            }
        }

        return Combine(sums);
    }

    private static (double Sum, double Squares) DeviationBlocks(ReadOnlySpan<double> values, double center, double scale)
    {
        if (Vector256.IsHardwareAccelerated)
        {
            var c = Vector256.Create(center);
            var s = Vector256.Create(scale);
            Vector256<double> lowSum = default, highSum = default, lowSquares = default, highSquares = default;
            for (var i = 0; i < values.Length; i += Lanes)
            {
                var low = (Vector256.Create(values.Slice(i, 4)) - c) * s;
                var high = (Vector256.Create(values.Slice(i + 4, 4)) - c) * s;
                lowSum += low;
                highSum += high;
                lowSquares += low * low;
                highSquares += high * high;
            }

            return (Combine(lowSum, highSum), Combine(lowSquares, highSquares));
        }

        if (Vector128.IsHardwareAccelerated)
        {
            var c = Vector128.Create(center);
            var s = Vector128.Create(scale);
            Vector128<double> sum0 = default, sum1 = default, sum2 = default, sum3 = default;
            Vector128<double> squares0 = default, squares1 = default, squares2 = default, squares3 = default;
            for (var i = 0; i < values.Length; i += Lanes)
            {
                var d0 = (Vector128.Create(values.Slice(i, 2)) - c) * s;
                var d1 = (Vector128.Create(values.Slice(i + 2, 2)) - c) * s;
                var d2 = (Vector128.Create(values.Slice(i + 4, 2)) - c) * s;
                var d3 = (Vector128.Create(values.Slice(i + 6, 2)) - c) * s;
                sum0 += d0;
                sum1 += d1;
                sum2 += d2;
                sum3 += d3;
                squares0 += d0 * d0;
                squares1 += d1 * d1;
                squares2 += d2 * d2;
                squares3 += d3 * d3;
            }

            return (Combine(sum0, sum1, sum2, sum3), Combine(squares0, squares1, squares2, squares3));
        }

        Span<double> sums = stackalloc double[Lanes];
        Span<double> squares = stackalloc double[Lanes];
        sums.Clear();
        squares.Clear();
        for (var i = 0; i < values.Length; i += Lanes)
        {
            for (var lane = 0; lane < Lanes; lane++)
            {
                var deviation = (values[i + lane] - center) * scale;
                sums[lane] += deviation;
                squares[lane] += deviation * deviation;
            }
        }

        return (Combine(sums), Combine(squares));
    }

    // Each path pairs lane j with lane j + 4, then with lane j + 2, then with lane j + 1.
    private static double Combine(Vector256<double> low, Vector256<double> high)
    {
        var pairs = low + high;
        var halves = pairs.GetLower() + pairs.GetUpper();
        return halves.ToScalar() + halves.GetElement(1);
    }

    private static double Combine(
        Vector128<double> first, Vector128<double> second, Vector128<double> third, Vector128<double> fourth)
    {
        var halves = (first + third) + (second + fourth);
        return halves.ToScalar() + halves.GetElement(1);
    }

    private static double Combine(ReadOnlySpan<double> lanes)
    {
        return Combine(lanes[0], lanes[1], lanes[2], lanes[3], lanes[4], lanes[5], lanes[6], lanes[7]);
    }

    /// <summary>Combines the running sums of the lanes, in order, as every path does.</summary>
    public static double Combine(
        double lane0, double lane1, double lane2, double lane3, double lane4, double lane5, double lane6, double lane7)
    {
        return ((lane0 + lane4) + (lane2 + lane6)) + ((lane1 + lane5) + (lane3 + lane7));
    }
}
