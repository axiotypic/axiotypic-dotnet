// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Testing;

namespace Axiotypic.Plot.Tests;

public class PlotScaleTests
{
    [Fact]
    public void InverseIntegerPositionsRoundBeforeCheckingTheMissingSentinel()
    {
        var scale = new PlotScale(new(ExactNumber.FromInteger(0), ExactNumber.FromInteger(1)), 0, 1);
        Assert.Equal(new NaInt<int>(2), scale.FromPosition<NaInt<int>>(2.5));
        Assert.Equal(new NaInt<int>(4), scale.FromPosition<NaInt<int>>(3.5));
        Assert.Throws<OverflowException>(() => scale.FromPosition<NaInt<int>>(NaInt<int>.Sentinel));
    }

    [Fact]
    public void InversePositionsChooseTheNearestDecimalAcrossAScaleChange()
    {
        // The largest coefficient fits at 28 places. Its next neighbor has only 27.
        const decimal lower = 7.9228162514264337593543950335m;
        const decimal upper = 7.922816251426433759354395034m;
        var positive = new PlotScale(new(ExactNumber.FromDecimal(lower), ExactNumber.FromDecimal(upper)), 0, 5);
        var negative = new PlotScale(new(ExactNumber.FromDecimal(-upper), ExactNumber.FromDecimal(-lower)), 5, 0);
        Assert.Equal(lower, positive.FromPosition<decimal>(1));
        Assert.Equal(-lower, negative.FromPosition<decimal>(2));
        Assert.Equal(upper, positive.FromPosition<decimal>(2.5));
        Assert.Equal(-upper, negative.FromPosition<decimal>(3));
    }

    [Fact]
    public void InversePositionsBeyondTheDecimalRangeOverflow()
    {
        var scale = new PlotScale(new(ExactNumber.FromDecimal(decimal.MinValue), ExactNumber.FromDecimal(decimal.MaxValue)), 0, 1);
        Assert.Equal(decimal.MinValue, scale.FromPosition<decimal>(0));
        Assert.Equal(decimal.MaxValue, scale.FromPosition<decimal>(1));
        Assert.Throws<OverflowException>(() => scale.FromPosition<decimal>(-1));
        Assert.Throws<OverflowException>(() => scale.FromPosition<decimal>(2));
    }

    [Fact]
    public void InversePositionsRoundDirectlyToTheRequestedPrecision()
    {
        Check<float>(24, -150);
        Check<Half>(11, -25);
        Check<BFloat16>(8, -134);

        static void Check<T>(int precision, int halfEpsilonExponent)
            where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        {
            // The first position is exactly halfway. Moving by the smallest page distance
            // changes the nearest value, even though the midpoint is still the nearest double.
            CheckMidpoint(1 + Math.ScaleB(1, -precision), T.One, T.BitIncrement(T.One));
            CheckMidpoint(Math.ScaleB(1, halfEpsilonExponent), T.Zero, T.Epsilon);

            static void CheckMidpoint(double midpoint, T lower, T upper)
            {
                var scale = new PlotScale(new(ExactNumber.FromDouble(midpoint), ExactNumber.FromInteger(2)), 0, 1);
                Assert.Equal(lower, scale.FromPosition<T>(0));
                Assert.Equal(upper, scale.FromPosition<T>(double.Epsilon));
                Assert.Equal(new NaFloat<T>(upper), scale.FromPosition<NaFloat<T>>(double.Epsilon));
            }
        }
    }

    [Fact]
    public void AnInversePositionJustBelowTheOverflowThresholdStillFits()
    {
        // The last two finite Half values are 32 apart. The overflow threshold is 65504 + 16.
        var scale = new PlotScale(new(ExactNumber.FromInteger(65520), ExactNumber.FromInteger(65521)), 0, 1);
        Assert.Equal(Half.MaxValue, scale.FromPosition<Half>(-double.Epsilon));
        Assert.Throws<OverflowException>(() => scale.FromPosition<Half>(0));
    }

    [Fact]
    public void EveryDoubleHasItsExactPlace()
    {
        var random = new Philox(20261226);
        var (fast, total) = (0, 0);
        for (var i = 0; i < 2000; i++)
        {
            var (start, end) = (Next(), Next());
            (start, end) = (Math.Min(start, end), Math.Max(start, end));
            if (start == end)
            {
                continue;
            }

            // The limits and their neighbors, shares that a double holds exactly, and values inside and outside.
            var width = end - start;
            double[] values =
            [
                start, end, Math.BitIncrement(start), Math.BitDecrement(start), Math.BitIncrement(end), Math.BitDecrement(end),
                start + (width * random.NextInt32(1025) / 1024), start + (width * random.NextDouble()), -0.0, Next(),
                start - (width * random.NextDouble()), end + (width * random.NextDouble()),
            ];
            fast += AssertPlaced(values, ExactNumber.FromDouble(start), ExactNumber.FromDouble(end));
            total += values.Length;
        }

        Assert.True(fast > 0.99 * total, $"{fast} of {total} values were fast.");

        double Next()
        {
            return random.NextInt32(4) switch
            {
                0 => random.NextInt32(-50, 50),
                1 => Math.Round(10 * random.NextDouble(), 2),
                2 => Math.ScaleB(random.NextDouble() - 0.5, random.NextInt32(-80, 80)),
                _ => 100 * (random.NextDouble() - 0.5),
            };
        }
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(-4, 4)]
    [InlineData(-0.125, 0.375)]
    public void AnAxisAsWideAsAPowerOfTwoNeedsNoSlowPath(double start, double end)
    {
        // Many shares need exactly one bit more than a double has, so they are in the middle of two.
        var random = new Philox(20261228);
        var values = Enumerable.Range(0, 2000).Select(_ => start + ((end - start) * random.NextDouble())).ToArray();

        Assert.Equal(values.Length, AssertPlaced(values, ExactNumber.FromDouble(start), ExactNumber.FromDouble(end)));
    }

    [Fact]
    public void EveryDecimalHasItsExactPlace()
    {
        var random = new Philox(20261227);
        var (fast, total) = (0, 0);
        for (var i = 0; i < 2000; i++)
        {
            var (start, end) = (Next(), Next());
            (start, end) = (Math.Min(start, end), Math.Max(start, end));
            if (start == end)
            {
                continue;
            }

            const decimal step = 0.000000000001m;
            decimal[] values = [start, end, start + step, start - step, end + step, end - step, (start + end) / 2, Next(), Next()];
            fast += AssertPlaced(values, ExactNumber.FromDecimal(start), ExactNumber.FromDecimal(end));
            total += values.Length;
        }

        Assert.True(fast > 0.8 * total, $"{fast} of {total} values were fast.");

        decimal Next()
        {
            // The number of decimals changes, and some end in zeros, as 1.00 does.
            var digits = (long)(random.NextUInt64() >> random.NextInt32(10, 64));
            var number = new decimal((int)digits, (int)(digits >> 32), 0, random.NextInt32(2) == 0, (byte)random.NextInt32(11));
            return random.NextInt32(2) == 0 ? number : number * 1.00m;
        }
    }

    [Fact]
    public void ADoubleHasItsExactPlaceBesideAMargin()
    {
        // The default margin moves the limits of doubles to numbers that no double holds.
        var random = new Philox(1228);
        var margin = ExactNumber.FromDecimal(0.05m);
        var (fast, total) = (0, 0);
        for (var i = 0; i < 2000; i++)
        {
            var (first, last) = (Next(), Next());
            (first, last) = (Math.Min(first, last), Math.Max(first, last));
            var (low, high) = (ExactNumber.FromDouble(first), ExactNumber.FromDouble(last));
            var start = low - (margin * (high - low));
            var end = high + (margin * (high - low));

            // The doubles beside each limit are the ones whose side is hardest to tell.
            var (nearStart, nearEnd) = (start.ToDouble(), end.ToDouble());
            double[] edges =
            [
                nearStart, Math.BitDecrement(nearStart), Math.BitIncrement(nearStart), nearEnd, Math.BitDecrement(nearEnd), Math.BitIncrement(nearEnd),
            ];
            AssertPlaced(edges, start, end);
            double[] values = [first, last, first + ((last - first) * random.NextDouble()), first + ((last - first) * random.NextDouble())];
            fast += AssertPlaced(values, start, end);
            total += values.Length;
        }

        Assert.True(fast > 0.99 * total, $"{fast} of {total} values were fast.");

        double Next() => Math.ScaleB((2 * random.NextDouble()) - 1, random.NextInt32(-20, 20));
    }

    [Fact]
    public void EveryIntegerHasItsExactPlace()
    {
        // As doubles, neighbors above 2^53 are equal.
        const long large = 1L << 60;
        long[] values = [large - 1, large, large + 1, large + 333, large + 999, large + 1000, large + 1001, 0, long.MinValue, long.MaxValue];
        Assert.Equal(values.Length, AssertPlaced(values, Exact(large), Exact(large + 1000)));
        Assert.Equal(values.Length, AssertPlaced(values, Exact(long.MinValue), Exact(long.MaxValue)));
        Assert.Equal(4, AssertPlaced([0UL, 1UL, ulong.MaxValue - 1, ulong.MaxValue], Exact(0), Exact(ulong.MaxValue)));
        Assert.Equal(4, AssertPlaced([-1, 3, 7, 8], Exact(0), Exact(7)));

        // An integer also has a place between limits that are not integers.
        Assert.Equal(4, AssertPlaced([-1, 0, 1, 2], ExactNumber.FromDecimal(0.1m), ExactNumber.FromDecimal(1.7m)));
        Assert.Equal(4, AssertPlaced([-1, 0, 1, 2], ExactNumber.FromDouble(0.1), ExactNumber.FromDouble(1.7)));

        static ExactNumber Exact(BigInteger value)
        {
            return ExactNumber.FromInteger(value);
        }
    }

    [Fact]
    public void OtherNumbersTakeTheSlowPathToTheSamePlace()
    {
        var (zero, one) = (ExactNumber.FromInteger(0), ExactNumber.FromInteger(1));

        // No decimal is equal to these doubles, or no double to these decimals. Only the value away from both limits is quick.
        Assert.Equal(1, AssertPlaced([0.1, 0.3, 0.9], ExactNumber.FromDecimal(0.1m), ExactNumber.FromDecimal(0.9m)));
        Assert.Equal(0, AssertPlaced([0.1m, 0.3m, 0.9m], ExactNumber.FromDouble(0.1), ExactNumber.FromDouble(0.9)));

        // Too many decimals or digits.
        Assert.Equal(0, AssertPlaced([0.0000000000001m, 1.0000000000001m, 0.3333333333333333333333333333m], zero, one));
        Assert.Equal(0, AssertPlaced([BigInteger.Pow(10, 30), BigInteger.Pow(7, 30)], zero, ExactNumber.PowerOfTen(30)));

        // Too narrow or too wide for the products. The start of a range has the share zero in every case.
        Assert.Equal(1, AssertPlaced([0, double.Epsilon, 1e-310], zero, ExactNumber.FromDouble(1e-310)));
        Assert.Equal(1, AssertPlaced([0, 1e299, -1e300, 1e301], zero, ExactNumber.FromDouble(1e300)));
        Assert.Equal(
            1,
            AssertPlaced(
                [-double.MaxValue, 0, double.MaxValue],
                ExactNumber.FromDouble(-double.MaxValue),
                ExactNumber.FromDouble(double.MaxValue)));

        // The start of the limits is in the plot too.
        decimal[] thirds = [0.3333333333333333333333333333m, 0.5000000000000000000000000001m, 0.6666666666666666666666666667m];
        Assert.Equal(0, AssertPlaced(thirds, ExactNumber.FromDecimal(thirds[0]), ExactNumber.FromDecimal(thirds[2])));
    }

    [Fact]
    public void SharesExactlyBetweenTwoDoublesTakeTheFastPath()
    {
        // These are three eighths and an odd number of halves of the last digit.
        var ties = Enumerable.Range(0, 100).Select(i => 0.125 + (3 * Math.ScaleB((2 * i) + 1, -55))).ToArray();
        Assert.Equal(100, AssertPlaced(ties, ExactNumber.FromInteger(-1), ExactNumber.FromInteger(2)));
    }

    [Fact]
    public void PlacingACommonNumberAllocatesNothing()
    {
        AssertAllocatesNothing(12.34);
        AssertAllocatesNothing(12.34f);
        AssertAllocatesNothing(12);
        AssertAllocatesNothing((1L << 53) + 1);
        AssertAllocatesNothing(12.34m);
        AssertAllocatesNothing(new NaFloat<double>(12.34));

        static void AssertAllocatesNothing<T>(T value)
            where T : notnull
        {
            var scale = Scale(ExactNumber.FromInteger(0), ExactNumber.PowerOfTen(16));
            var column = new PreparedColumn<T>("x", Column.Copy([value]));
            _ = scale.Place(column, 0, out _);

            var before = AllocationCounter.Start();
            _ = scale.Place(column, 0, out _);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }

    /// <summary>Compares the place of each value with exact arithmetic, and returns how many were found without it.</summary>
    private static int AssertPlaced<T>(T[] values, ExactNumber start, ExactNumber end)
        where T : INumber<T>
    {
        var scale = Scale(start, end);
        var column = new PreparedColumn<T>("x", Column.Copy(values));
        var fast = 0;
        for (var row = 0; row < values.Length; row++)
        {
            var exact = column.ReadExact(row);
            var side = exact.CompareTo(start) < 0 ? -1 : exact.CompareTo(end) > 0 ? 1 : 0;
            var share = ((exact - start) / (end - start)).ToDouble();
            if (scale.TryToShare(column.ReadShort(row), out var fastShare, out var fastSide))
            {
                Assert.Equal(side, fastSide);
                AssertSameBits(share, fastShare);
                fast++;
            }

            Assert.Equal(side == 0, scale.Contains(values[row]));
            Assert.Equal(side, scale.Place(column, row, out var position));
            if (side == 0)
            {
                AssertSameBits(scale.PositionAt(share), position);
            }

            if (double.IsFinite(scale.PositionAt(share)))
            {
                AssertSameBits(scale.PositionAt(share), scale.ToPosition(values[row]));
            }
        }

        return fast;

        void AssertSameBits(double expected, double actual)
        {
            Assert.True(
                BitConverter.DoubleToInt64Bits(expected) == BitConverter.DoubleToInt64Bits(actual),
                $"{expected:R} is not {actual:R} between {start} and {end}.");
        }
    }

    private static PlotScale Scale(ExactNumber start, ExactNumber end)
    {
        return new(new(start, end), 40, 600);
    }
}
