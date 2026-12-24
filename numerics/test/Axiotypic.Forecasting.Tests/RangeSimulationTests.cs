// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

/// <summary>Counts how often the ranges hold the outcome, in simulated series.</summary>
/// <remarks>
/// Every bound was set before the first run. It is four standard errors of a share of <see cref="Runs"/> series, so a
/// correct result falls outside one of them about once in 16,000 seeds.
/// </remarks>
public sealed class RangeSimulationTests
{
    private const int Runs = 20_000;
    private const double Level = 0.9;

    /// <summary>The ranges are exact when the assumption holds, however short the history.</summary>
    [Theory]
    [InlineData(1, 4, 12)]
    [InlineData(1, 36, 12)]
    [InlineData(4, 9, 10)]
    [InlineData(12, 36, 18)]
    public void RangesHoldTheOutcomeAsOftenAsTheyClaim(int season, int length, int horizon)
    {
        var held = Count(Forecasters.LastSeason(season), length, horizon, steps =>
        {
            // Each part of the season is a random walk of its own.
            for (var i = season; i < steps.Length; i++)
            {
                steps[i] += steps[i - season];
            }

            return steps;
        });

        Assert.All((double[])[held.First, held.Last, held.Total], share => AssertShare(Level, share));
    }

    [Fact]
    public void RangesAfterMissingMonthsHoldTheOutcomeAsOftenAsTheyClaim()
    {
        var held = Count(Forecasters.LastValue(), 12, 6, steps =>
        {
            var values = RandomNumbers.Accumulate(steps);
            values[3] = values[4] = values[8] = values[11] = double.NaN;

            return values;
        });

        Assert.All((double[])[held.First, held.Last, held.Total], share => AssertShare(Level, share));
    }

    /// <summary>
    /// The README gives these shares. They come from a separate NumPy simulation of 400,000 series for each row, with 60
    /// months of history: one month ahead, 12 months ahead and the total of 12 months.
    /// </summary>
    [Theory]
    [InlineData("Independent months around a fixed level", 0.900, 1.000, 1.000)]
    [InlineData("A trend of half a typical step each month", 0.900, 0.550, 0.627)]
    [InlineData("Steps with a correlation of 0.5 between months", 0.897, 0.688, 0.700)]
    public void RangesAreWrongWhenTheAssumptionIsFalse(string series, double first, double last, double total)
    {
        var held = Count(Forecasters.LastValue(), 60, 12, draws =>
        {
            switch (series)
            {
                case "Independent months around a fixed level":
                    return draws;
                case "A trend of half a typical step each month":
                    return RandomNumbers.Accumulate(Array.ConvertAll(draws, step => step + 0.5));
                default:
                    draws[0] /= Math.Sqrt(0.75);
                    for (var i = 1; i < draws.Length; i++)
                    {
                        draws[i] += 0.5 * draws[i - 1];
                    }

                    return RandomNumbers.Accumulate(draws);
            }
        });

        AssertShare(first, held.First);
        AssertShare(last, held.Last);
        AssertShare(total, held.Total);
    }

    /// <summary>
    /// The level of the whole series moves, so the changes over a year are alike in neighboring months. The shares come
    /// from the same kind of simulation as above, and the README gives them too.
    /// </summary>
    [Fact]
    public void TheTotalOfLastSeasonIsTooNarrowWhenAllMonthsMoveTogether()
    {
        var held = Count(Forecasters.LastSeason(12), 60, 12, RandomNumbers.Accumulate);

        AssertShare(0.882, held.First);
        AssertShare(0.862, held.Last);
        AssertShare(0.424, held.Total);
    }

    private static void AssertShare(double expected, double actual)
    {
        // The last term allows for expected shares that are rounded to three decimals.
        var allowed = (4 * Math.Sqrt(expected * (1 - expected) / Runs)) + 0.001;
        Assert.True(Math.Abs(actual - expected) <= allowed, $"The share is {actual}, not {expected} within {allowed}.");
    }

    /// <summary>Gets the share of series whose range held the first outcome, the last one and the total.</summary>
    private static (double First, double Last, double Total) Count(
        Forecaster method, int length, int horizon, Func<double[], double[]> create)
    {
        var first = 0;
        var last = 0;
        var total = 0;
        Parallel.For(0, Runs, run =>
        {
            var values = create(RandomNumbers.Normal(new Philox(234, (uint)run), length + horizon));
            var forecast = method.Fit(values.AsSpan(0, length)).Forecast(horizon);
            Check(forecast.Periods[0], values[length], ref first);
            Check(forecast.Periods[^1], values[^1], ref last);
            Check(forecast.Total(), values[length..].Sum(), ref total);
        });

        return ((double)first / Runs, (double)last / Runs, (double)total / Runs);

        static void Check(ForecastValue value, double outcome, ref int count)
        {
            var (lower, upper) = value.GetInterval(Level);
            if (lower <= outcome && outcome <= upper)
            {
                Interlocked.Increment(ref count);
            }
        }
    }
}
