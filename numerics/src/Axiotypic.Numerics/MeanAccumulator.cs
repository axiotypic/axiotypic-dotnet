// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>Finds the mean of values read once, even when their sum is too large for a <see cref="double"/>.</summary>
/// <remarks>
/// An instance adds values from left to right, which keeps the rounding of samples of integers too long to add
/// exactly. The static methods for doubles add in the order of <see cref="InterleavedSums.Sum(ReadOnlySpan{double})"/>,
/// so a sequence has the same mean as a span of the same values.
/// </remarks>
internal struct MeanAccumulator
{
    // Two to the power of 64 is more values than can be read, so the reduced sum cannot overflow.
    private const double Reduction = 1.0 / (1UL << 32) / (1UL << 32);

    private double _sum;
    private double _reducedSum;

    /// <summary>Gets the number of values added.</summary>
    public long Count { get; private set; }

    public void Add(double value)
    {
        Count++;
        _sum += value;
        _reducedSum += value * Reduction;
    }

    public readonly double GetMean()
    {
        return GetMean(_sum, _reducedSum, Count);
    }

    /// <summary>Returns the mean of doubles, or <see cref="double.NaN"/> if any is NaN.</summary>
    public static double Mean(ReadOnlySpan<double> values)
    {
        var sum = InterleavedSums.Sum(values);

        if (double.IsFinite(sum))
        {
            return sum / values.Length;
        }

        if (double.IsNaN(sum) && TensorPrimitives.IsNaNAny(values))
        {
            return double.NaN;
        }

        // An infinity, or a sum too large for a double, needs the reduced sum.
        var reducedSum = 0.0;
        foreach (var value in values)
        {
            reducedSum += value * Reduction;
        }

        return GetMean(sum, reducedSum, values.Length);
    }

    /// <summary>Returns the mean of a sequence of doubles, with or without NA, read once.</summary>
    /// <param name="sequence">The values.</param>
    /// <param name="count">The number of values; the mean of none is NaN.</param>
    public static double Mean<T>(IEnumerable<T> sequence, out long count)
        where T : struct, INumberBase<T>
    {
        // The lanes stay in registers; values wait in the block until it is whole.
        double lane0 = 0.0, lane1 = 0.0, lane2 = 0.0, lane3 = 0.0, lane4 = 0.0, lane5 = 0.0, lane6 = 0.0, lane7 = 0.0;
        var block = default(InterleavedSums.Block);
        var reducedSum = 0.0;
        var pending = 0;
        count = 0;

        foreach (var item in sequence)
        {
            var value = NumericsNumberHelper.ConvertInputChecked<T, double>(item);
            reducedSum += value * Reduction;
            block[pending] = value;

            if (++pending == InterleavedSums.Lanes)
            {
                lane0 += block[0];
                lane1 += block[1];
                lane2 += block[2];
                lane3 += block[3];
                lane4 += block[4];
                lane5 += block[5];
                lane6 += block[6];
                lane7 += block[7];
                count += pending;
                pending = 0;
            }
        }

        count += pending;
        var sum = InterleavedSums.Combine(lane0, lane1, lane2, lane3, lane4, lane5, lane6, lane7)
            + InterleavedSums.SumFromLeft(((ReadOnlySpan<double>)block)[..pending]);
        return GetMean(sum, reducedSum, count);
    }

    private static double GetMean(double sum, double reducedSum, long count)
    {
        // The reduced sum can lose the digits of tiny values, so it serves only where the plain sum overflowed.
        if (double.IsFinite(sum))
        {
            return sum / count;
        }

        var mean = reducedSum / count;

        // The mean of finite values is within their range, but rounding can carry it just past the end.
        return double.IsFinite(mean) ? Math.Clamp(mean / Reduction, double.MinValue, double.MaxValue) : mean;
    }
}
