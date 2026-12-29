// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Plot.Tests;

public class DoublePairTests
{
    [Fact]
    public void AQuotientOfDifferencesHasTheBitsOfTheExactOne()
    {
        var random = new Philox(20261224);
        var (decided, rounded, total) = (0, 0, 0);
        for (var i = 0; i < 10_000; i++)
        {
            var (start, end, value) = (Next(), Next(), Next());
            if (start == end)
            {
                continue;
            }

            total++;
            var width = ExactNumber.FromDouble(end) - ExactNumber.FromDouble(start);
            var expected = ((ExactNumber.FromDouble(value) - ExactNumber.FromDouble(start)) / width).ToDouble();
            if (DoublePair.Subtract(value, start).TryDivide(DoublePair.Subtract(end, start), out var actual))
            {
                AssertSameBits(expected, actual);
                decided++;
            }

            rounded += expected != (value - start) / (end - start) ? 1 : 0;
        }

        Assert.True(decided > 0.99 * total, $"{decided} of {total} quotients were decided.");
        Assert.True(rounded > 0.05 * total, $"Plain division was wrong for only {rounded} of {total}.");

        double Next()
        {
            // Different exponents make the differences inexact.
            return Math.ScaleB((2 * random.NextDouble()) - 1, random.NextInt32(-20, 20));
        }
    }

    [Fact]
    public void AQuotientOfRoundedNumbersIsRightOrNotDecided()
    {
        var random = new Philox(1229);
        var (decided, undecided) = (0, 0);
        for (var i = 0; i < 20_000; i++)
        {
            // A third has no end in binary, so each pair leaves something out.
            var origin = Third();
            var width = Third();
            if (width.IsZero)
            {
                continue;
            }

            // Half of the values are so close to the origin that most of their digits cancel.
            var value = i % 2 == 0 ? random.NextDouble() : origin.ToDouble() * (1 + Math.ScaleB(random.NextDouble(), -random.NextInt32(20, 53)));
            var difference = DoublePair.SubtractNearest(value, DoublePair.FromExact(origin), out var uncertainty);
            if (difference.TryDivide(DoublePair.FromExact(width), uncertainty, out var actual))
            {
                AssertSameBits(((ExactNumber.FromDouble(value) - origin) / width).ToDouble(), actual);
                decided++;
            }
            else
            {
                undecided++;
            }
        }

        Assert.True(decided > 15_000 && undecided > 100, $"{decided} quotients were decided and {undecided} were not.");

        ExactNumber Third() => ExactNumber.FromDouble(Math.ScaleB(random.NextDouble(), random.NextInt32(-5, 5))) / ExactNumber.FromInteger(3);
    }

    [Fact]
    public void ADifferenceOfNothingIsNotDecided()
    {
        // The rounded number can be on either side of the value, so its quotient has no known digits.
        var third = ExactNumber.FromInteger(1) / ExactNumber.FromInteger(3);
        var nearest = DoublePair.SubtractNearest(1, DoublePair.FromExact(ExactNumber.FromInteger(1)), out var uncertainty);
        Assert.False(nearest.TryDivide(DoublePair.FromExact(third), uncertainty, out _));
    }

    [Fact]
    public void AQuotientNearTheMiddleOfTwoDoublesIsRightOrNotDecided()
    {
        // The closest that two integers of 106 bits can come to the middle is about 2^-106 of the quotient. The steps away from
        // it go from there to where every quotient can be decided.
        var random = new Philox(20261225);
        var (decided, undecided) = (0, 0);
        for (var i = 0; i < 20_000; i++)
        {
            // The last kind of width is nearly a power of two.
            var width = (BigInteger.One << 104) + Bits(i % 3 == 0 ? 40 : 104);
            var middle = (BigInteger.One << 53) + (2 * Bits(52)) + 1;
            var step = Bits(i % 20) * (i % 2 == 0 ? 1 : -1);
            var distance = (((width * middle) + (BigInteger.One << 52)) >> 53) + step;
            var expected = (ExactNumber.FromInteger(distance) / ExactNumber.FromInteger(width)).ToDouble();

            if (DoublePair.FromInteger((Int128)distance).TryDivide(DoublePair.FromInteger((Int128)width), out var actual))
            {
                AssertSameBits(expected, actual);
                decided++;
            }
            else
            {
                undecided++;
            }
        }

        Assert.True(decided > 5000 && undecided > 5000, $"{decided} quotients were decided and {undecided} were not.");

        BigInteger Bits(int count)
        {
            return (((BigInteger)random.NextUInt64() << 64) | random.NextUInt64()) >> (128 - count);
        }
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1, 4, 0.25)]
    [InlineData(-3, 2, -1.5)]
    [InlineData(1, 3, 1.0 / 3)]
    [InlineData(1e100, 1e-100, 1e200)]
    public void ASimpleQuotientIsDecided(double dividend, double divisor, double expected)
    {
        Assert.True(DoublePair.Subtract(dividend, 0).TryDivide(DoublePair.Subtract(divisor, 0), out var quotient));
        AssertSameBits(expected, quotient);
    }

    [Theory]
    [InlineData(1, double.Epsilon)]
    [InlineData(double.Epsilon, 1)]
    [InlineData(1, 1e101)]
    [InlineData(-1e101, 1)]
    [InlineData(double.PositiveInfinity, 1)]
    [InlineData(1, double.PositiveInfinity)]
    public void ANumberThatCouldLoseBitsIsNotDivided(double dividend, double divisor)
    {
        Assert.False(DoublePair.Subtract(dividend, 0).TryDivide(DoublePair.Subtract(divisor, 0), out _));
    }

    private static void AssertSameBits(double expected, double actual)
    {
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(actual));
    }
}
