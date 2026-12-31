// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class MassTests
{
    [Fact]
    public void WholeNumbersCompareWithoutRounding()
    {
        // The two numbers have the same nearest double.
        var large = BigInteger.Pow(10, 40);
        var (left, right) = (Mass.FromWhole(large), Mass.FromWhole(large + 1));
        Assert.Equal((-1, 1, 0), (Mass.Compare(left, right, 0), Mass.Compare(right, left, 0), Mass.Compare(left, left, 0)));
    }

    [Fact]
    public void APartOfAWholeNumberRoundsOnce()
    {
        // The nearest double to each fraction, from the correctly rounded division of two exact doubles.
        for (var total = 1; total < 200; total++)
        {
            for (var part = 0; part <= total; part++)
                Assert.Equal((double)part / total, Mass.FromWhole(part).Over(Mass.FromWhole(total)));
        }

        // (2⁵³ + 1)/2⁵⁴ is halfway between two doubles, and adding 2⁻²⁰⁰ breaks the tie. Dropping that digit would round down.
        var half = (BigInteger.One << 53) + 1;
        Assert.Equal(0.5, Mass.FromWhole(half).Over(Mass.FromWhole(BigInteger.One << 54)));
        Assert.Equal(Math.BitIncrement(0.5),
            Mass.FromWhole((half << 146) + 1).Over(Mass.FromWhole(BigInteger.One << 200)));
        // The parts are far outside the range of a double, but their quotient is not.
        Assert.Equal(1.0 / 3, Mass.FromWhole(BigInteger.Pow(7, 5000)).Over(Mass.FromWhole(3 * BigInteger.Pow(7, 5000))));
        Assert.Equal(0, Mass.FromWhole(1).Over(Mass.FromWhole(BigInteger.Pow(7, 5000))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3e6)]
    [InlineData(5e7)]
    public void LogsOfAnySizeAddUp(double shift)
    {
        // The weights are 1, 2 and 5 times the exponential of the shift, which no double can hold.
        var masses = new[] { 1.0, 2, 5 }.Select(weight => Mass.Exp((DoubleDouble)shift + Math.Log(weight))).ToArray();
        var total = default(Mass);
        foreach (var mass in masses)
            total += mass;
        Assert.Equal(0.125, masses[0].Over(total), 1e-15);
        Assert.Equal(0.25, masses[1].Over(total), 1e-15);
        Assert.Equal(0.625, masses[2].Over(total), 1e-15);
        Assert.Equal(0, default(Mass).Over(total));
        Assert.Equal((1, -1), (Mass.Compare(masses[1], masses[0], 1e-9), Mass.Compare(masses[0], masses[2], 1e-9)));
        Assert.Null(Mass.Compare(masses[0] + masses[0], masses[1], 1e-9));
    }

    [Fact]
    public void ATinyWeightDoesNotChangeAHugeOne()
    {
        var (tiny, huge) = (Mass.Exp(-1e9), Mass.Exp(1e9));
        Assert.Equal(1, huge.Over(tiny + huge));
        Assert.Equal(1, huge.Over(huge + tiny));
        Assert.Equal(0, tiny.Over(huge));
        Assert.Equal((1, -1), (Mass.Compare(huge, tiny, 1e-6), Mass.Compare(tiny, huge, 1e-6)));
        // A sum that starts from nothing keeps the exponent of its first term.
        Assert.Equal(1, tiny.Over(default(Mass) + tiny));
    }
}
