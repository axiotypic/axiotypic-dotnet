// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class ClosestCentersTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The sizes give one block, several blocks of rows, several blocks of centers, and wide rows with small blocks.
    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(5, 3, 2)]
    [InlineData(300, 7, 3)]
    [InlineData(600, 9, 17)]
    [InlineData(40, 600, 4)]
    [InlineData(260, 257, 2)]
    [InlineData(40, 35, 5000)]
    public void BlocksGiveTheSameResultAsAllPairs(int rows, int centers, int columns)
    {
        // Few different values, so that many centers are equally close and every squared distance is exact.
        var random = new Philox(17);
        double[] x = [.. Enumerable.Range(0, rows * columns).Select(_ => (double)random.NextInt32(4))];
        double[] y = [.. Enumerable.Range(0, centers * columns).Select(_ => (double)random.NextInt32(4))];
        var labels = new int[rows];
        var squares = new double[rows];
        Array.Fill(labels, -1);
        ClosestCenters.Find(new ReadOnlyTensorSpan<double>(x, [rows, columns]),
            new ReadOnlyTensorSpan<double>(y, [centers, columns]), labels, squares, Token);

        for (var row = 0; row < rows; row++)
        {
            var closest = -1;
            var smallest = double.PositiveInfinity;
            for (var center = 0; center < centers; center++)
            {
                double square = 0;
                for (var column = 0; column < columns; column++)
                {
                    var difference = x[(row * columns) + column] - y[(center * columns) + column];
                    square += difference * difference;
                }

                if (square < smallest)
                {
                    (closest, smallest) = (center, square);
                }
            }

            Assert.Equal((closest, smallest), (labels[row], squares[row]));
        }
    }

    [Fact]
    public void TheFirstOfTwoEqualCentersInDifferentBlocksWins()
    {
        var centers = new double[600];
        Array.Fill(centers, 100);
        centers[10] = centers[400] = 3;
        int[] labels = [-1, -1];
        ClosestCenters.Find(new ReadOnlyTensorSpan<double>([3, 4], [2, 1]), new ReadOnlyTensorSpan<double>(centers, [600, 1]),
            labels, new double[2], Token);
        Assert.Equal([10, 10], labels);
    }

    // A fit can add a center with a lower number than the ones that a row already knows. Few different values make many
    // centers equally close.
    [Theory]
    [InlineData(1)]
    [InlineData(17)]
    public void CentersInAnyOrderGiveTheSameResultAsAllAtOnce(int columns)
    {
        const int Rows = 300;
        const int Centers = 40;
        var random = new Philox(23);
        double[] x = [.. Enumerable.Range(0, Rows * columns).Select(_ => random.NextInt32(4) / 10.0)];
        double[] y = [.. Enumerable.Range(0, Centers * columns).Select(_ => random.NextInt32(4) / 10.0)];
        var rows = new ReadOnlyTensorSpan<double>(x, [Rows, columns]);
        var expected = new int[Rows];
        var expectedSquares = new double[Rows];
        ClosestCenters.Find(rows, new ReadOnlyTensorSpan<double>(y, [Centers, columns]), expected, expectedSquares, Token);

        var labels = new int[Rows];
        var squares = new double[Rows];
        Array.Fill(squares, double.PositiveInfinity);
        foreach (var center in Enumerable.Range(0, Centers).OrderBy(_ => random.NextDouble()).ToArray())
        {
            ClosestCenters.Lower(rows, new ReadOnlyTensorSpan<double>(y.AsSpan(center * columns, columns), [1, columns]),
                center, labels, squares, Token);
        }

        Assert.Equal(expected, labels);
        Assert.Equal(expectedSquares, squares);
    }

    [Fact]
    public void ARequestToCancelLeavesTheResultsOfABlockAlone()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        int[] labels = [-1, -1];
        double[] squares = [-1, -1];
        _ = Assert.ThrowsAny<OperationCanceledException>(() => ClosestCenters.Find(
            new ReadOnlyTensorSpan<double>([3, 4], [2, 1]), new ReadOnlyTensorSpan<double>([3], [1, 1]), labels, squares,
            source.Token));
        Assert.Equal([-1, -1], labels);
        Assert.Equal([-1, -1], squares);
    }

    // The distances of all the pairs would take 9.6 MB. A full block of them takes 512 KiB.
    [Fact]
    public void TheMemoryForDistancesDoesNotGrowWithTheRows()
    {
        const int Rows = 4000;
        const int Centers = 300;
        var x = Tensor.Create(new double[Rows * 2], [Rows, 2]);
        var y = Tensor.Create(new double[Centers * 2], [Centers, 2]);
        var labels = new int[Rows];
        var squares = new double[Rows];

        // Count one call. The pool keeps a buffer of any size, so after the first call a larger one would look free too. If
        // another test takes the buffer at the same time, this call allocates it once more.
        var before = AllocationCounter.Start();
        ClosestCenters.Find(x.AsReadOnlyTensorSpan(), y.AsReadOnlyTensorSpan(), labels, squares, Token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.InRange(allocated, 0, 2 * ClosestCenters.MostDistances * sizeof(double));
    }
}
