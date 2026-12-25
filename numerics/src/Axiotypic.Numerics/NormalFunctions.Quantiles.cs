// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace Axiotypic.Numerics;

internal static partial class NormalFunctions
{
    /// <summary>The length of the buffer that <see cref="UpperQuantiles"/> takes.</summary>
    /// <remarks>It is a multiple of four vectors of any width, so a loop over vectors never needs a scalar end.</remarks>
    public const int QuantileBlock = 128;

    /// <summary>Gets whether <see cref="UpperQuantiles"/> is faster than a quantile at a time.</summary>
    /// <remarks>Without the instruction, each fused multiply-add is a slow call.</remarks>
    public static bool HasFastQuantiles =>
        Vector.IsHardwareAccelerated && (Fma.IsSupported || AdvSimd.Arm64.IsSupported);

    /// <summary>
    /// Replaces the first <paramref name="count"/> probabilities, which are over 0 and under 1, with the same bits as
    /// <see cref="UpperQuantile"/> gives. The rest of the block is workspace.
    /// </summary>
    /// <remarks>Every step takes each value alone, so the width of the vectors cannot change a result.</remarks>
    public static void UpperQuantiles(Span<double> block, int count)
    {
        var width = Vector<double>.Count;
        var half = new Vector<double>(0.5);
        var middle = new Vector<double>(MiddleSquare);
        Span<double> quantiles = stackalloc double[QuantileBlock];
        for (var i = 0; i < count; i += width)
        {
            var fromCenter = half - new Vector<double>(block[i..]);
            (((fromCenter * fromCenter) - middle) / middle).CopyTo(quantiles[i..]);
        }

        Chebyshev(DistributionCoefficients.CentralNormalQuantile, quantiles, count);

        // A quarter of random probabilities are outside the center. A branch on that would often be predicted wrong.
        Span<int> positions = stackalloc int[QuantileBlock];
        var outside = 0;
        for (var i = 0; i < count; i++)
        {
            positions[outside] = i;
            outside += Math.Abs(0.5 - block[i]) > CenterWidth ? 1 : 0;
        }

        // Keep the positions of the near tails at the start of the same list. They never pass the one that is read.
        Span<double> tail = stackalloc double[QuantileBlock];
        var near = 0;
        foreach (var i in positions[..outside])
        {
            // 1 - p is exact for a p over 0.5.
            var probability = Math.Min(block[i], 1.0 - block[i]);
            var r = Math.Sqrt(-Math.Log(probability));
            if (r <= NearTailEnd)
            {
                tail[near] = Scale(r, SqrtLogEight, NearTailEnd);
                positions[near++] = i;
            }
            else
            {
                quantiles[i] = TailQuantile(probability);
            }
        }

        Chebyshev(DistributionCoefficients.NearNormalQuantile, tail, near);
        for (var k = 0; k < near; k++)
        {
            quantiles[positions[k]] = tail[k];
        }

        // The center multiplies its series by the distance. The tails, which hold a positive value, take only its sign.
        for (var i = 0; i < count; i += width)
        {
            var fromCenter = half - new Vector<double>(block[i..]);
            var quantile = new Vector<double>(quantiles[i..]);
            Vector.ConditionalSelect(Vector.GreaterThan(Vector.Abs(fromCenter), new Vector<double>(CenterWidth)),
                Vector.CopySign(quantile, fromCenter), fromCenter * quantile).CopyTo(block[i..]);
        }
    }

    /// <summary>Replaces the first <paramref name="count"/> values, and some after them, with the sum of a series.</summary>
    private static void Chebyshev(ReadOnlySpan<double> series, Span<double> values, int count)
    {
        // Each step of a sum waits for the step before, so four sums at once take little longer than one.
        var width = Vector<double>.Count;
        for (var i = 0; i < count; i += 4 * width)
        {
            var x0 = new Vector<double>(values[i..]);
            var x1 = new Vector<double>(values[(i + width)..]);
            var x2 = new Vector<double>(values[(i + (2 * width))..]);
            var x3 = new Vector<double>(values[(i + (3 * width))..]);
            Vector<double> next0 = default, next1 = default, next2 = default, next3 = default;
            Vector<double> after0 = default, after1 = default, after2 = default, after3 = default;
            for (var k = series.Length - 1; k > 0; k--)
            {
                var term = new Vector<double>(series[k]);
                (next0, after0) = (Vector.FusedMultiplyAdd(2.0 * x0, next0, term - after0), next0);
                (next1, after1) = (Vector.FusedMultiplyAdd(2.0 * x1, next1, term - after1), next1);
                (next2, after2) = (Vector.FusedMultiplyAdd(2.0 * x2, next2, term - after2), next2);
                (next3, after3) = (Vector.FusedMultiplyAdd(2.0 * x3, next3, term - after3), next3);
            }

            var first = new Vector<double>(series[0]);
            Vector.FusedMultiplyAdd(x0, next0, first - after0).CopyTo(values[i..]);
            Vector.FusedMultiplyAdd(x1, next1, first - after1).CopyTo(values[(i + width)..]);
            Vector.FusedMultiplyAdd(x2, next2, first - after2).CopyTo(values[(i + (2 * width))..]);
            Vector.FusedMultiplyAdd(x3, next3, first - after3).CopyTo(values[(i + (3 * width))..]);
        }
    }
}
