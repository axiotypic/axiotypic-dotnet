// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;

namespace Axiotypic.Numerics;

/// <summary>
/// Every path of <see cref="InterleavedSums"/> must add in the documented order, which the scalar references here
/// spell out. Values of many sizes make the order show in the last bits.
/// </summary>
public sealed class InterleavedSumsTests
{
    private const int Lanes = InterleavedSums.Lanes;

    public static TheoryData<int> Lengths => [.. Enumerable.Range(0, (4 * Lanes) + 2), 100, 255, 256, 257, 1_003, 4_096];

    [Theory]
    [MemberData(nameof(Lengths))]
    public void Sum_AddsInTheDocumentedOrder(int length)
    {
        var values = Values(length, seed: length);

        AssertSameBits(ReferenceSum(values), InterleavedSums.Sum(values));
    }

    [Fact]
    public void Sum_OfFewerValuesThanABlock_AddsFromLeftToRight()
    {
        for (var seed = 0; seed < 100; seed++)
        {
            var values = Values(seed % Lanes, seed);
            var expected = 0.0;
            foreach (var value in values)
            {
                expected += value;
            }

            AssertSameBits(expected, InterleavedSums.Sum(values));
        }
    }

    [Theory]
    [MemberData(nameof(Lengths))]
    public void Deviations_AddInTheDocumentedOrder(int length)
    {
        var values = Values(length, seed: 7 * length);

        foreach (var (center, scale) in new[] { (0.0, 1.0), (12.5, 1.0), (-3.0, 0.25), (1e3, 1.0 / (1 << 16)) })
        {
            var (sum, squares) = InterleavedSums.Deviations(values, center, scale);
            var (expectedSum, expectedSquares) = ReferenceDeviations(values, center, scale);

            AssertSameBits(expectedSum, sum);
            AssertSameBits(expectedSquares, squares);
        }
    }

    [Theory]
    [MemberData(nameof(Lengths))]
    public void Mean_OfASequence_MatchesTheMeanOfASpan(int length)
    {
        var values = Values(length, seed: 11 * length);
        var mean = MeanAccumulator.Mean(values.Select(v => v), out var count);

        Assert.Equal(length, count);
        if (length == 0)
        {
            Assert.True(double.IsNaN(mean));
            return;
        }

        AssertSameBits(ReferenceSum(values) / length, mean);
        AssertSameBits(ReferenceSum(values) / length, Stats.Mean<double>(values));
        AssertSameBits(Stats.Mean<double>(values), Sequence.Mean(values.Select(v => v)));
        AssertSameBits(
            Stats.Mean<double>(values),
            (double)Sequence.Mean<NaFloat<double>, NaFloat<double>>(values.Select(v => (NaFloat<double>)v)));
    }

    [Fact]
    public void Sum_FollowsIeeeArithmeticForNonFiniteValues()
    {
        for (var length = 1; length <= (3 * Lanes) + 1; length++)
        {
            for (var position = 0; position < length; position++)
            {
                var values = Values(length, seed: length);
                values[position] = double.PositiveInfinity;
                Assert.Equal(double.PositiveInfinity, InterleavedSums.Sum(values));

                values[position] = double.NaN;
                Assert.True(double.IsNaN(InterleavedSums.Sum(values)));

                values[position] = double.NegativeInfinity;
                values[length - 1 - position] = double.PositiveInfinity;
                var sum = InterleavedSums.Sum(values);
                Assert.True(length == 1 || 2 * position == length - 1 ? double.IsPositiveInfinity(sum) : double.IsNaN(sum));
            }
        }
    }

    [Fact]
    public void Sum_KeepsAPositiveZeroAndTheExactSumOfIntegers()
    {
        double[] zeros = [.. Enumerable.Repeat(-0.0, (2 * Lanes) + 3)];
        AssertSameBits(0.0, InterleavedSums.Sum(zeros));

        double[] integers = [.. Enumerable.Range(-500, 1_001).Select(i => (double)i * i)];
        Assert.Equal(integers.Sum(), InterleavedSums.Sum(integers));
    }

    // Lane j adds the values at j, j + 8, j + 16 and so on. The lanes combine as ((0+4)+(2+6))+((1+5)+(3+7)). The
    // values after the last whole block are added from left to right in a sum of their own, which is added last.
    private static double ReferenceSum(ReadOnlySpan<double> values)
    {
        var blocks = values.Length - (values.Length % Lanes);
        var lanes = new double[Lanes];
        for (var i = 0; i < blocks; i++)
        {
            lanes[i % Lanes] += values[i];
        }

        var total = ((lanes[0] + lanes[4]) + (lanes[2] + lanes[6])) + ((lanes[1] + lanes[5]) + (lanes[3] + lanes[7]));
        var tail = 0.0;
        for (var i = blocks; i < values.Length; i++)
        {
            tail += values[i];
        }

        return total + tail;
    }

    private static (double Sum, double Squares) ReferenceDeviations(ReadOnlySpan<double> values, double center, double scale)
    {
        var deviations = new double[values.Length];
        var squares = new double[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            deviations[i] = (values[i] - center) * scale;
            squares[i] = deviations[i] * deviations[i];
        }

        return (ReferenceSum(deviations), ReferenceSum(squares));
    }

    // Magnitudes over many powers of two, so that adding in another order changes the result.
    private static double[] Values(int length, int seed)
    {
        var random = new Pcg64Dxsm(seed);
        var values = new double[length];
        for (var i = 0; i < length; i++)
        {
            values[i] = Math.ScaleB((random.NextDouble() * 2.0) - 1.0, random.NextInt32(-30, 31));
        }

        return values;
    }

    private static void AssertSameBits(double expected, double actual)
    {
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(actual));
    }
}
