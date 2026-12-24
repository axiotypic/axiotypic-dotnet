// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class TicksTests
{
    [Theory]
    [InlineData("0", "10", 10, "0 1 2 3 4 5 6 7 8 9 10")]
    [InlineData("0", "10", 5, "0 2 4 6 8 10")]
    [InlineData("0", "10", 4, "0.0 2.5 5.0 7.5 10.0")]
    [InlineData("0", "10", 3, "0 5 10")]
    [InlineData("0", "10", 1, "0 10")]
    [InlineData("-7", "22", 5, "0 10 20")]
    [InlineData("-7", "22", 10, "-5 0 5 10 15 20")]
    [InlineData("-0.35", "0.35", 10, "-0.3 -0.2 -0.1 0.0 0.1 0.2 0.3")]
    [InlineData("-1", "0", 4, "-1.00 -0.75 -0.50 -0.25 0.00")]
    [InlineData("1000", "1100", 4, "1000 1025 1050 1075 1100")]
    [InlineData("0.9", "1.1", 1, "0.9 1.0 1.1")]
    public void TicksAreRoundNumbersInsideTheLimits(string start, string end, int intervals, string expected)
    {
        // As decimals, limits such as 0.9 are round numbers themselves.
        var domain = Domain(decimal.Parse(start, CultureInfo.InvariantCulture), decimal.Parse(end, CultureInfo.InvariantCulture));

        Assert.Equal(expected, string.Join(' ', Ticks.Choose(domain, intervals).Select(tick => tick.Label)));
    }

    [Fact]
    public void ALimitBesideAPowerOfTenGetsTheExpectedTicks()
    {
        // A tenth of 10ⁿ is exactly a power of ten. Just above it, the step must be two of those. Just below, the last tick is
        // outside. A rounded logarithm gives the same step for all three on some platforms and not on others.
        for (var power = 0; power <= 22; power++)
        {
            // A double holds these powers exactly.
            var limit = double.Parse(
                string.Create(CultureInfo.InvariantCulture, $"1e{power}"), CultureInfo.InvariantCulture);
            AssertSteps(ExactNumber.FromDouble(limit), power - 1, [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
            AssertSteps(ExactNumber.FromDouble(Math.BitDecrement(limit)), power - 1, [0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
            AssertSteps(ExactNumber.FromDouble(Math.BitIncrement(limit)), power - 1, [0, 2, 4, 6, 8, 10]);
        }

        // No double equals another power of ten, so each lies just above or just below.
        for (var power = -322; power <= 308; power++)
        {
            var limit = ExactNumber.FromDouble(double.Parse(
                string.Create(CultureInfo.InvariantCulture, $"1e{power}"), CultureInfo.InvariantCulture));
            var side = limit.CompareTo(ExactNumber.PowerOfTen(power));
            if (power is >= 0 and <= 22)
            {
                Assert.Equal(0, side);
                continue;
            }

            Assert.NotEqual(0, side);
            AssertSteps(limit, power - 1, side < 0 ? [0, 1, 2, 3, 4, 5, 6, 7, 8, 9] : [0, 2, 4, 6, 8, 10]);
        }

        static void AssertSteps(ExactNumber end, int exponent, int[] expected)
        {
            var unit = ExactNumber.PowerOfTen(exponent);
            var ticks = Ticks.Choose(new(ExactNumber.FromInteger(0), end), 10);
            Assert.Equal(expected.Select(number => ExactNumber.FromInteger(number) * unit), ticks.Select(tick => tick.Value));
        }
    }

    [Fact]
    public void TicksDoNotDrift()
    {
        // Adding 0.1 ten times to a double gives 0.9999999999999999.
        var ticks = Ticks.Choose(Domain(0m, 1m), 10);

        Assert.Equal(
            [0m, 0.1m, 0.2m, 0.3m, 0.4m, 0.5m, 0.6m, 0.7m, 0.8m, 0.9m, 1m],
            ticks.Select(tick => decimal.Parse(tick.Value.ToString(), CultureInfo.InvariantCulture)));
        Assert.Equal([0, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1], ticks.Select(tick => tick.Fraction));
    }

    [Fact]
    public void EveryDomainGetsDistinctTicksInsideItsLimits()
    {
        var domains = new List<PreparedDomain>
        {
            Domain(-double.MaxValue, double.MaxValue),
            Domain(0, double.Epsilon),
            Domain(-double.Epsilon, double.Epsilon),
            Domain(1, Math.BitIncrement(1.0)),
            Domain(Math.BitDecrement(double.MaxValue), double.MaxValue),
            new(ExactNumber.FromInteger(1L << 53), ExactNumber.FromInteger((1L << 53) + 1)),
            Domain(decimal.MinValue, decimal.MaxValue),
            Domain(1.0000000000000000000000000001m, 1.0000000000000000000000000002m),
        };
        var random = new Philox(123);
        while (domains.Count < 400)
        {
            // Random bits cover every exponent.
            var first = BitConverter.UInt64BitsToDouble(random.NextUInt64());
            var second = BitConverter.UInt64BitsToDouble(random.NextUInt64());
            if (double.IsFinite(first) && double.IsFinite(second) && first != second)
            {
                domains.Add(Domain(Math.Min(first, second), Math.Max(first, second)));
            }
        }

        Assert.All(domains, domain =>
        {
            Check(Ticks.ChooseFewest(domain), 4);
            for (var intervals = 1; intervals <= 10; intervals++)
            {
                Check(Ticks.Choose(domain, intervals), Math.Max(intervals, 4));
            }

            void Check(IReadOnlyList<Tick> ticks, int mostIntervals)
            {
                Assert.InRange(ticks.Count, 2, mostIntervals + 1);
                Assert.True(domain.Start.CompareTo(ticks[0].Value) <= 0 && ticks[^1].Value.CompareTo(domain.End) <= 0);
                Assert.All(ticks, tick => Assert.Equal(tick.Value, Parse(tick.Label)));

                // The ticks are the same distance apart.
                var step = ticks[1].Value - ticks[0].Value;
                Assert.Equal(1, step.Sign);
                Assert.All(ticks.Skip(1).Zip(ticks), pair => Assert.Equal(step, pair.First.Value - pair.Second.Value));
                Assert.All(ticks.Skip(1).Zip(ticks), pair => Assert.True(pair.First.Fraction > pair.Second.Fraction));
            }
        });
    }

    [Theory]
    [InlineData(new[] { 0, 5, 10 }, 0, "0 5 10")]
    [InlineData(new[] { -5, 0, 5 }, -1, "-0.5 0.0 0.5")]
    [InlineData(new[] { 0, 25, 100 }, -2, "0.00 0.25 1.00")]
    [InlineData(new[] { 0, 1 }, 9, "0 1000000000")] // ten characters
    [InlineData(new[] { 0, 1 }, 10, "0 1e10")]
    [InlineData(new[] { -1, 0 }, 9, "-1e9 0")]
    [InlineData(new[] { 0, 1 }, -8, "0.00000000 0.00000001")]
    [InlineData(new[] { 0, 1 }, -9, "0 1e-9")]
    [InlineData(new[] { 98, 100, 102 }, 300, "9.8e301 1e302 1.02e302")]
    [InlineData(new[] { 1000000001, 1000000002 }, -1, "100000000.1 100000000.2")] // an exponent would be longer
    public void LabelsUseAnExponentOnlyWhenItIsShorter(int[] numbers, int exponent, string expected)
    {
        Assert.Equal(expected, string.Join(' ', Ticks.Format([.. numbers.Select(number => (BigInteger)number)], exponent)));
    }

    private static ExactNumber Parse(string label)
    {
        var parts = label.Split('e');
        var decimals = parts[0].Contains('.', StringComparison.Ordinal) ? parts[0].Length - parts[0].IndexOf('.', StringComparison.Ordinal) - 1 : 0;
        var digits = BigInteger.Parse(parts[0].Replace(".", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
        var power = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 0;
        return ExactNumber.FromInteger(digits) * ExactNumber.PowerOfTen(power - decimals);
    }

    private static PreparedDomain Domain(double start, double end)
    {
        return new(ExactNumber.FromDouble(start), ExactNumber.FromDouble(end));
    }

    private static PreparedDomain Domain(decimal start, decimal end)
    {
        return new(ExactNumber.FromDecimal(start), ExactNumber.FromDecimal(end));
    }
}
