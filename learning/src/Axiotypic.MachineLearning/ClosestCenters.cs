// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

// Finds the center closest to each row. It holds the distances of one block of rows and centers at a time, and keeps
// only the smallest distance of each row.
internal static class ClosestCenters
{
    // Distances.Cross uses vector instructions for at least eight rows of each matrix.
    private const int FewestRows = 16;
    private const int MostRows = 256;
    private const int BlockValues = 65_536;

    // The most distances that one call to Find or Lower holds, as 512 KiB of doubles.
    internal const int MostDistances = MostRows * MostRows;

    // The rows, and the centers, of a block. Wide rows make a smaller block, so that a request to cancel does not wait
    // long for it.
    internal static int BlockRows(int columns) => Math.Clamp(BlockValues / columns, FewestRows, MostRows);

    // Writes the zero-based number of the closest center of each row, and the squared distance to it. The lowest of
    // several equally close centers wins. If every squared distance of a row overflows, its result is infinity.
    internal static void Find(in ReadOnlyTensorSpan<double> rows, in ReadOnlyTensorSpan<double> centers,
        Span<int> labels, Span<double> squares, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        labels.Clear();
        squares.Fill(double.PositiveInfinity);
        Lower(rows, centers, 0, labels, squares, cancellationToken);
    }

    // Moves each row that is closer to one of these centers than its squared distance so far, or as close if the number of
    // the center is lower. The centers have consecutive numbers from the first. Adding centers in any order therefore gives
    // the same result as Find with all of them, because the distance of a pair does not depend on its block.
    internal static void Lower(in ReadOnlyTensorSpan<double> rows, in ReadOnlyTensorSpan<double> centers, int first,
        Span<int> labels, Span<double> squares, CancellationToken cancellationToken)
    {
        var count = (int)centers.Lengths[0];
        var size = BlockRows((int)centers.Lengths[1]);
        using var buffer = new PooledBuffer<double>(Math.Min(size, labels.Length) * Math.Min(size, count));
        for (var row = 0; row < labels.Length; row += size)
        {
            var length = Math.Min(size, labels.Length - row);
            var block = rows.Slice([row..(row + length), 0..]);
            var closest = labels.Slice(row, length);
            var smallest = squares.Slice(row, length);
            for (var center = 0; center < count; center += size)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var width = Math.Min(size, count - center);
                var distances = buffer.Values[..(length * width)];
                Distances.Cross(block, centers.Slice([center..(center + width), 0..]), distances,
                    DistanceMetric.SquaredEuclidean);
                for (var i = 0; i < closest.Length; i++)
                {
                    var candidates = distances.Slice(i * width, width);
                    var best = candidates[0];
                    var number = first + center;
                    for (var j = 1; j < candidates.Length; j++)
                    {
                        if (candidates[j] < best)
                        {
                            best = candidates[j];
                            number = first + center + j;
                        }
                    }

                    if (best < smallest[i] || (best == smallest[i] && number < closest[i]))
                    {
                        smallest[i] = best;
                        closest[i] = number;
                    }
                }
            }
        }
    }
}
