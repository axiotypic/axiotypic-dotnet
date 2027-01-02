// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

public sealed class SobolSequenceTests
{
    [Fact]
    public void FirstPointsFollowGrayCodeOrder()
    {
        // Joe and Kuo's example at https://web.maths.unsw.edu.au/~fkuo/sobol/.
        var sequence = new SobolSequence(2);
        var points = new double[8];
        sequence.FillBlock(points);

        Assert.Equal(2, sequence.Dimension);
        Assert.Equal(4, sequence.NextIndex);
        Assert.Equal([0, 0, 0.5, 0.5, 0.75, 0.25, 0.25, 0.75], points);
    }

    [Fact]
    public void EveryCoordinateMatchesSciPy()
    {
        // SciPy 1.18.1, 2026-12-30. With at most 53 binary digits, all comparisons here are exact.
        // s = scipy.stats.qmc.Sobol(64, scramble=False, bits=53)
        // (s.random_base2(14)[12345] * 16384).astype(int).tolist()
        ReadOnlySpan<int> numerators =
        [
            10501, 13327, 2627, 8631, 14557, 965, 2085, 1857, 13137, 7039, 1217, 9811, 15253, 15431, 565, 10499,
            1025, 835, 5233, 5627, 3265, 1331, 9945, 14135, 7231, 4845, 5997, 7897, 1437, 6627, 4701, 10847,
            8235, 10835, 3117, 14919, 43, 5281, 15727, 15535, 3531, 13115, 12487, 9379, 4733, 7817, 16087, 3929,
            10865, 10041, 12639, 7429, 145, 10089, 14191, 9029, 7309, 15935, 7573, 15887, 1771, 10283, 15891, 7629,
        ];
        var point = new double[numerators.Length];
        new SobolSequence(point.Length, startIndex: 12345).Fill(point);

        for (var i = 0; i < point.Length; i++)
        {
            Assert.Equal(numerators[i] / 16384.0, point[i]);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(32)]
    [InlineData(1024)]
    public void AlignedBlocksVisitEveryIntervalOnceInEachCoordinate(int count)
    {
        var Dimension = SobolSequence.MaxDimension;
        var sequence = new SobolSequence(Dimension);
        var points = new double[count * Dimension];
        var seen = new bool[count];
        for (var block = 0; block < 3; block++)
        {
            sequence.FillBlock(points);
            for (var column = 0; column < Dimension; column++)
            {
                Array.Clear(seen);
                for (var row = 0; row < count; row++)
                {
                    var value = points[row * Dimension + column];
                    Assert.True(value >= 0 && value < 1);
                    var interval = (int)(value * count);
                    Assert.False(seen[interval]);
                    seen[interval] = true;
                }
            }
        }
    }

    [Fact]
    public void BlocksAndPartialBatchesContinueTheSameSequence()
    {
        const int Dimension = 5;
        var expected = new double[32 * Dimension];
        new SobolSequence(Dimension).Fill(expected);

        var sequence = new SobolSequence(Dimension);
        var actual = new double[expected.Length];
        sequence.FillBlock(actual.AsSpan(0, 8 * Dimension));
        sequence.Fill(actual.AsSpan(8 * Dimension, 3 * Dimension));
        sequence.Fill(actual.AsSpan(11 * Dimension, 5 * Dimension));
        sequence.FillBlock(actual.AsSpan(16 * Dimension));
        Assert.Equal(expected, actual);

        var tail = new double[21 * Dimension];
        new SobolSequence(Dimension, startIndex: 11).Fill(tail);
        Assert.Equal(expected[(11 * Dimension)..], tail);
    }

    [Fact]
    public void LargestFirstCoordinateIsExactlyBelowOne()
    {
        // The Gray code of alternating bits is 53 ones. The first coordinate reverses those bits.
        var point = new double[1];
        new SobolSequence(1, 0x15_5555_5555_5555).Fill(point);
        Assert.Equal(Math.BitDecrement(1), point[0]);
    }

    [Fact]
    public void FinalPointMatchesSciPyAndDoesNotWrap()
    {
        // Index 2^53 - 1 has just the highest Gray bit set. Use the corresponding direction
        // from the same SciPy engine as above: s._sv[[0, 1, 2, 3, 7, 15, 31, 63], 52].tolist()
        ReadOnlySpan<int> columns = [0, 1, 2, 3, 7, 15, 31, 63];
        ReadOnlySpan<long> numerators =
        [
            1, 4785147619639313, 8162774325660957, 3114577139073055,
            7830244752889413, 7795468829771547, 3985795449423525, 5364735410207151,
        ];
        const long Count = 1L << 53;
        var sequence = new SobolSequence(64, Count - 1);
        var point = new double[64];
        sequence.Fill(point);
        for (var i = 0; i < columns.Length; i++)
        {
            Assert.Equal(numerators[i] / (double)Count, point[columns[i]]);
        }
        Assert.Null(sequence.NextIndex);

        var last = point.ToArray();
        sequence.Fill([]);
        Assert.Null(sequence.NextIndex);
        Assert.Throws<InvalidOperationException>(() => sequence.Fill(point));
        Assert.Throws<InvalidOperationException>(() => sequence.FillBlock(point));
        Assert.Equal(last, point);
    }

    [Fact]
    public void OverdrawLeavesTheFinalBlockAvailable()
    {
        var sequence = new SobolSequence(2, SobolSequence.PointCount - 2);
        double[] points = [-1, -1, -1, -1, -1, -1];
        Assert.Throws<InvalidOperationException>(() => sequence.Fill(points));
        Assert.All(points, x => Assert.Equal(-1, x));
        Assert.Equal(SobolSequence.PointCount - 2, sequence.NextIndex);

        sequence.FillBlock(points.AsSpan(0, 4));
        Assert.Equal(1.0 / SobolSequence.PointCount, points[2]);
        Assert.Null(sequence.NextIndex);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(65)]
    public void RejectsUnsupportedDimensions(int dimension)
    {
        Assert.Throws<ArgumentOutOfRangeException>(nameof(dimension), () => new SobolSequence(dimension));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1L << 53)]
    [InlineData(long.MaxValue)]
    public void RejectsInvalidStartingIndices(long startIndex)
    {
        Assert.Throws<ArgumentOutOfRangeException>(nameof(startIndex), () => new SobolSequence(1, startIndex));
    }

    [Fact]
    public void InvalidShapesAndMisalignmentLeaveTheSequenceAndDestinationUnchanged()
    {
        var sequence = new SobolSequence(2, startIndex: 1);
        double[] buffer = [-1, -1, -1, -1, -1, -1];
        Assert.Throws<NumericsArgumentException>("destination", () => sequence.Fill(buffer.AsSpan(0, 1)));
        Assert.Throws<NumericsArgumentException>("destination", () => sequence.FillBlock(buffer.AsSpan(0, 5)));
        Assert.Throws<NumericsArgumentException>("destination", () => sequence.FillBlock([]));
        Assert.Throws<NumericsArgumentException>("destination", () => sequence.FillBlock(buffer));
        Assert.Throws<InvalidOperationException>(() => sequence.FillBlock(buffer.AsSpan(0, 4)));
        Assert.All(buffer, x => Assert.Equal(-1, x));
        Assert.Equal(1, sequence.NextIndex);
        sequence.Fill(buffer.AsSpan(0, 2));
        sequence.FillBlock(buffer.AsSpan(2));
        Assert.Equal([0.5, 0.5, 0.75, 0.25, 0.25, 0.75], buffer);
    }
}
