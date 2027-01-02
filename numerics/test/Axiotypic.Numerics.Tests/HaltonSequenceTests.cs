// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

public sealed class HaltonSequenceTests
{
    // The first five rows in the SciPy 1.18.0 Halton example with scramble=False,
    // https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.qmc.Halton.html.
    // Use the exact fractions instead of the printed decimals. Throughout these tests the tolerance
    // is zero after rounding each exact fraction once to double and excluding the upper endpoint.
    [Fact]
    public void PointsStartAtTheOriginAndOccupyConsecutiveRows()
    {
        var sequence = new HaltonSequence(2);
        Assert.Equal(2, sequence.Dimension);
        Assert.Equal(0, sequence.NextIndex);

        var points = new double[10];
        sequence.Fill(points);

        double[] expected = [0, 0, 0.5, 1.0 / 3, 0.25, 2.0 / 3, 0.75, 1.0 / 9, 0.125, 4.0 / 9];
        Assert.Equal(expected, points);
        Assert.Equal(5, sequence.NextIndex);
    }

    [Fact]
    public void HigherIndexMatchesReversedDigitsInSixBases()
    {
        // Write 123456789 in bases 2, 3, 5, 7, 11 and 13, then read the strings backwards.
        // For example, 22121022020212200 in base 3 gives 00221202022012122 over 3^17.
        var point = new double[6];
        new HaltonSequence(6, startIndex: 123456789).Fill(point);

        double[] expected =
        [
            88448727.0 / 134217728, 13685669.0 / 129140163, 218378337.0 / 244140625,
            54293571.0 / 282475249, 99084519.0 / 214358881, 98235801.0 / 815730721,
        ];
        Assert.Equal(expected, point);
    }

    [Theory]
    [InlineData(1L)]
    [InlineData(1L << 53)]
    // Halfway cases in base 2, with the even neighbor on either side.
    [InlineData((1L << 53) + 1)]
    [InlineData((3L << 52) + 1)]
    [InlineData(1234567890123456789L)]
    [InlineData(long.MaxValue)]
    public void AllCoordinatesMatchIndependentIntegerDigitReversal(long index)
    {
        Assert.Equal(64, HaltonSequence.MaxDimension);
        var point = new double[HaltonSequence.MaxDimension];
        new HaltonSequence(point.Length, index).Fill(point);

        var prime = 1;
        foreach (var actual in point)
        {
            do
            {
                prime++;
            }
            while (!IsPrime(prime));

            var exact = ReverseDigits(index, prime);
            Assert.Equal(Math.Min(exact.ToDouble(), double.BitDecrement(1)), actual);
        }
    }

    [Theory]
    [InlineData(0, 2, 8)]
    [InlineData(1, 3, 5)]
    [InlineData(2, 5, 3)]
    [InlineData(3, 7, 2)]
    [InlineData(4, 11, 2)]
    public void EachIntervalContainsOnePointBeforeRounding(int coordinate, int radix, int exponent)
    {
        var count = (int)BigInteger.Pow(radix, exponent);
        var seen = new bool[count];
        var sequence = new HaltonSequence(coordinate + 1);
        var point = new double[sequence.Dimension];
        for (var i = 0; i < count; i++)
        {
            sequence.Fill(point);
            // The exact value is the left endpoint. Multiplying its rounded double by count can
            // put it in the preceding interval, so identify the interval in integer arithmetic.
            var fraction = ReverseDigits(i, radix);
            var interval = (int)(fraction.Numerator * count / fraction.Denominator);
            Assert.Equal((double)interval / count, point[coordinate]);
            Assert.False(seen[interval]);
            seen[interval] = true;
        }
    }

    [Fact]
    public void SinglePointsAndBatchesContinueAtTheSameIndex()
    {
        const int Dimension = 7;
        const long Start = (1L << 53) - 4;
        var whole = new double[13 * Dimension];
        new HaltonSequence(Dimension, Start).Fill(whole);

        var sequence = new HaltonSequence(Dimension, Start);
        var parts = new double[whole.Length];
        sequence.Fill(parts.AsSpan(0, 3 * Dimension));
        sequence.Fill([]);
        Assert.Equal(Start + 3, sequence.NextIndex);
        sequence.Fill(parts.AsSpan(3 * Dimension, Dimension));
        sequence.Fill(parts.AsSpan(4 * Dimension));

        Assert.Equal(whole, parts);
        Assert.Equal(Start + 13, sequence.NextIndex);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65)]
    public void DimensionMustHaveASupportedPrimeForEveryCoordinate(int dimension)
    {
        Assert.Throws<ArgumentOutOfRangeException>(nameof(dimension), () => new HaltonSequence(dimension));
    }

    [Fact]
    public void StartingIndexCannotBeNegative()
    {
        Assert.Throws<ArgumentOutOfRangeException>("startIndex", () => new HaltonSequence(1, -1));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void APartialRowLeavesTheBufferAndSequenceUnchanged(int length)
    {
        var sequence = new HaltonSequence(2, startIndex: 1);
        var buffer = new double[length];
        Assert.Throws<NumericsArgumentException>("destination", () => sequence.Fill(buffer));
        Assert.All(buffer, value => Assert.Equal(0, value));
        Assert.Equal(1, sequence.NextIndex);
    }

    [Fact]
    public void OverdrawLeavesTheFinalPointsAvailable()
    {
        var sequence = new HaltonSequence(1, long.MaxValue - 1);
        double[] buffer = [-1, -1, -1];
        Assert.Throws<InvalidOperationException>(() => sequence.Fill(buffer));
        Assert.All(buffer, value => Assert.Equal(-1, value));
        Assert.Equal(long.MaxValue - 1, sequence.NextIndex);

        sequence.Fill(buffer.AsSpan(0, 2));
        Assert.Equal(0.5, buffer[0]);
        Assert.Equal(double.BitDecrement(1), buffer[1]);
        Assert.Null(sequence.NextIndex);
    }

    [Fact]
    public void TheLastPointIsAvailableExactlyOnce()
    {
        var sequence = new HaltonSequence(1, long.MaxValue);
        double[] buffer = [-1];
        sequence.Fill(buffer);
        Assert.Equal(double.BitDecrement(1), buffer[0]);
        Assert.Null(sequence.NextIndex);
        sequence.Fill([]);
        Assert.Throws<InvalidOperationException>(() => sequence.Fill(buffer));
        Assert.Equal(double.BitDecrement(1), buffer[0]);
        Assert.Null(sequence.NextIndex);
    }

    [Fact]
    public void ABaseThreeFractionThatRoundsToOneStaysInsideTheCube()
    {
        var power = (long)BigInteger.Pow(3, 39);
        var points = new double[4];
        new HaltonSequence(2, power - 1).Fill(points);
        Assert.Equal(double.BitDecrement(1), points[1]);
        Assert.Equal(new ExactFraction(1, (BigInteger)power * 3).ToDouble(), points[3]);
    }

    private static bool IsPrime(int candidate)
    {
        for (var divisor = 2; divisor * divisor <= candidate; divisor++)
        {
            if (candidate % divisor == 0)
            {
                return false;
            }
        }

        return true;
    }

    // Read from the most significant digit down, assigning each digit its exact reversed place value.
    private static ExactFraction ReverseDigits(long index, int radix)
    {
        var place = BigInteger.One;
        while (place <= index)
        {
            place *= radix;
        }

        var numerator = BigInteger.Zero;
        var denominator = place;
        for (var weight = BigInteger.One; place > 1; weight *= radix)
        {
            place /= radix;
            numerator += ((index / place) % radix) * weight;
        }

        return new ExactFraction(numerator, denominator);
    }
}
