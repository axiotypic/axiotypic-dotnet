// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Distances
{
    // Each lane of a vector sums the terms of one pair of rows, in the order that Accumulate uses for the pair alone.
    // The sum is therefore the same for both, whatever the number of lanes.

    // The fewest rows of each matrix, and the fewest pairs, for which copying the rows of the second pays off.
    private const int MinLaneRows = 8;
    private const int MinLanePairs = 256;

    // The number of vectors of sums in a panel. That is enough to start as many operations at a time as common
    // processors allow.
    private const int PanelVectors = 4;

    // The rows and values to copy at a time, so that they stay in the nearest levels of cache.
    private const int BlockRows = 256;
    private const int BlockValues = 16_384;

    private static bool CanUseLanes<T>(int rowsA, int rowsB, int pairs, int length) where T : struct =>
        Vector.IsHardwareAccelerated && NumericsNumberHelper.ConvertsExactlyToDouble<T>()
        && Math.Min(rowsA, rowsB) >= MinLaneRows && pairs >= MinLanePairs
        && (long)length * PanelVectors * Vector<double>.Count <= MatrixLanes<T>.MaxCopiedElements;

    // For an angle, the rows are ready for their products and the squares are their squared lengths.
    private static void ComputeInLanes<T>(in MatrixLanes<T> a, in MatrixLanes<T> b, Span<double> destination,
        DistanceMetric metric, bool triangular, ClusteringCancellation cancellation, ReadOnlySpan<double> squaresA = default,
        ReadOnlySpan<double> squaresB = default)
        where T : struct, INumberBase<T>
    {
        var length = a.Length;
        var width = PanelVectors * Vector<double>.Count;
        var mostPanels = Math.Max(1, Math.Min(BlockRows, BlockValues / length) / width);
        var mostRows = Math.Min(mostPanels, (b.Count + width - 1) / width) * width;
        using var scratch = new PooledBuffer<double>(mostRows * (length + 1) + length);
        var panels = scratch.Values[..(mostRows * length)];
        var sums = scratch.Values.Slice(panels.Length, mostRows);
        var left = scratch.Values[(panels.Length + mostRows)..];
        for (var start = 0; start < b.Count; start += mostRows)
        {
            cancellation.Start(ClusteringStep.DistanceBlock);
            var count = Math.Min(mostRows, b.Count - start);
            CopyPanels(b, start, count, width, panels);
            for (var i = 0; i < (triangular ? start + count - 1 : a.Count); i++)
            {
                if (i > 0 && i % 128 == 0)
                {
                    cancellation.Start(ClusteringStep.LeftRows);
                }

                var row = a.Get(i);
                for (var k = 0; k < left.Length; k++)
                {
                    left[k] = NumericsNumberHelper.ConvertInputChecked<T, double>(row[k]);
                }

                // The first of the copied rows to pair with this one. The lanes before it in its panel are not used.
                var first = triangular ? Math.Max(0, i + 1 - start) : 0;
                for (var lane = first / width * width; lane < count; lane += width)
                {
                    SumPanel(left, panels.Slice(lane * length, width * length), sums.Slice(lane, width), metric);
                }

                // The pair (i, j) of a triangle is at index i(2n - i - 1)/2 + j - i - 1.
                var origin = triangular ? (int)((long)i * (2 * b.Count - i - 1) / 2) - i - 1 : i * b.Count;
                var output = destination.Slice(origin + start + first, count - first);
                if (squaresA.IsEmpty)
                {
                    FinishSums(row, b, start + first, sums[first..count], output, metric);
                }
                else
                {
                    FinishAngles(sums[first..count], squaresA[i], squaresB.Slice(start + first, output.Length), output);
                }
            }
        }
    }

    // Copies rows so that one column of each panel of rows is in adjacent storage. The last lanes of the last panel can
    // have no row. They keep what the buffer held, and nothing reads their sums.
    private static void CopyPanels<T>(in MatrixLanes<T> matrix, int start, int count, int width, Span<double> panels)
        where T : struct, INumberBase<T>
    {
        for (var i = 0; i < count; i++)
        {
            var row = matrix.Get(start + i);
            var lane = i % width;
            var panel = panels.Slice((i - lane) * row.Length, width * row.Length);
            for (var k = 0; k < row.Length; k++)
            {
                panel[k * width + lane] = NumericsNumberHelper.ConvertInputChecked<T, double>(row[k]);
            }
        }
    }

    private static void SumPanel(ReadOnlySpan<double> row, ReadOnlySpan<double> panel, Span<double> sums,
        DistanceMetric metric)
    {
        switch (metric)
        {
            case DistanceMetric.Manhattan:
                SumPanel<AbsoluteDifference>(row, panel, sums);
                break;
            case DistanceMetric.Chebyshev:
                SumPanel<LargestDifference>(row, panel, sums);
                break;
            case DistanceMetric.Cosine or DistanceMetric.Correlation:
                SumPanel<Product>(row, panel, sums);
                break;
            default:
                SumPanel<SquaredDifference>(row, panel, sums);
                break;
        }
    }

    private static void SumPanel<TTerm>(ReadOnlySpan<double> row, ReadOnlySpan<double> panel, Span<double> sums)
        where TTerm : struct, ITerm
    {
        sums.Clear();
        if (!TTerm.HasFourTotals || row.Length < MinimumLanesLength)
        {
            AddColumns<TTerm>(row, panel, 0, row.Length, 1, sums);
            return;
        }

        // Accumulate keeps four totals for a long row, each of every fourth column. Add in the same order.
        Span<double> others = stackalloc double[3 * sums.Length];
        others.Clear();
        var sums1 = others[..sums.Length];
        var sums2 = others.Slice(sums.Length, sums.Length);
        var sums3 = others[(2 * sums.Length)..];
        var end = row.Length - row.Length % 4;
        AddColumns<TTerm>(row, panel, 0, end, 4, sums);
        AddColumns<TTerm>(row, panel, 1, end, 4, sums1);
        AddColumns<TTerm>(row, panel, 2, end, 4, sums2);
        AddColumns<TTerm>(row, panel, 3, end, 4, sums3);
        PinnedPrimitives.Add(sums, sums2, sums);
        PinnedPrimitives.Add(sums1, sums3, sums1);
        PinnedPrimitives.Add(sums, sums1, sums);
        AddColumns<TTerm>(row, panel, end, row.Length, 1, sums);
    }

    // Adds the terms of every column from the first, a step apart, up to the end. The loop is too short for the runtime
    // to replace it with optimized code while it runs. Without the attribute, the first matrices of a process take two
    // to three times as long.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void AddColumns<TTerm>(ReadOnlySpan<double> row, ReadOnlySpan<double> panel, int first, int end,
        int step, Span<double> sums)
        where TTerm : struct, ITerm
    {
        var count = Vector<double>.Count;
        var sum0 = new Vector<double>(sums);
        var sum1 = new Vector<double>(sums[count..]);
        var sum2 = new Vector<double>(sums[(2 * count)..]);
        var sum3 = new Vector<double>(sums[(3 * count)..]);
        for (var k = first; k < end; k += step)
        {
            var x = new Vector<double>(row[k]);
            var y = panel.Slice(k * PanelVectors * count, PanelVectors * count);
            sum0 = TTerm.Add(sum0, x, new Vector<double>(y));
            sum1 = TTerm.Add(sum1, x, new Vector<double>(y[count..]));
            sum2 = TTerm.Add(sum2, x, new Vector<double>(y[(2 * count)..]));
            sum3 = TTerm.Add(sum3, x, new Vector<double>(y[(3 * count)..]));
        }

        sum0.CopyTo(sums);
        sum1.CopyTo(sums[count..]);
        sum2.CopyTo(sums[(2 * count)..]);
        sum3.CopyTo(sums[(3 * count)..]);
    }

    private static void FinishSums<T>(ReadOnlySpan<T> row, in MatrixLanes<T> b, int first, ReadOnlySpan<double> sums,
        Span<double> output, DistanceMetric metric) where T : struct, INumberBase<T>
    {
        if (metric is DistanceMetric.Manhattan or DistanceMetric.Chebyshev)
        {
            sums.CopyTo(output);
            return;
        }

        if (metric == DistanceMetric.Euclidean)
        {
            PinnedPrimitives.Sqrt(sums, output);
        }
        else
        {
            sums.CopyTo(output);
        }

        if (!VectorKernels.AllFinite(sums) || TensorPrimitives.Min(sums) <= DenseMatrix.SmallProductSum)
        {
            for (var j = 0; j < sums.Length; j++)
            {
                if (NeedsScaling(sums[j]))
                {
                    output[j] = ScaledNorm(row, b.Get(first + j), metric);
                }
            }
        }
    }

    // As the loop over single pairs does: 1 - dot / √(squareA × squareB), with the quotient kept from -1 to 1.
    private static void FinishAngles(ReadOnlySpan<double> dots, double squareA, ReadOnlySpan<double> squaresB,
        Span<double> output)
    {
        var j = 0;
        for (; j <= output.Length - Vector<double>.Count; j += Vector<double>.Count)
        {
            var cosine = new Vector<double>(dots[j..])
                / Vector.SquareRoot(new Vector<double>(squareA) * new Vector<double>(squaresB[j..]));
            cosine = Vector.Min(Vector.Max(cosine, -Vector<double>.One), Vector<double>.One);
            (Vector<double>.One - cosine).CopyTo(output[j..]);
        }

        for (; j < output.Length; j++)
        {
            output[j] = FinishAngle(dots[j], squareA, squaresB[j]);
        }
    }

    private interface ITerm
    {
        // False for a maximum, which does not depend on the order, and for the products of an angle, which a single pair
        // also adds in the order of the columns.
        static abstract bool HasFourTotals { get; }

        static abstract Vector<double> Add(Vector<double> sum, Vector<double> x, Vector<double> y);
    }

    private readonly struct SquaredDifference : ITerm
    {
        public static bool HasFourTotals => true;

        public static Vector<double> Add(Vector<double> sum, Vector<double> x, Vector<double> y)
            => sum + (x - y) * (x - y);
    }

    private readonly struct AbsoluteDifference : ITerm
    {
        public static bool HasFourTotals => true;

        public static Vector<double> Add(Vector<double> sum, Vector<double> x, Vector<double> y)
            => sum + Vector.Abs(x - y);
    }

    private readonly struct LargestDifference : ITerm
    {
        public static bool HasFourTotals => false;

        public static Vector<double> Add(Vector<double> sum, Vector<double> x, Vector<double> y)
            => Vector.Max(sum, Vector.Abs(x - y));
    }

    private readonly struct Product : ITerm
    {
        public static bool HasFourTotals => false;

        public static Vector<double> Add(Vector<double> sum, Vector<double> x, Vector<double> y) => sum + x * y;
    }
}
