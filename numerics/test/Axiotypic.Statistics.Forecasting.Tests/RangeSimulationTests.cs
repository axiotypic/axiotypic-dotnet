// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Counts how often the ranges hold the outcome, in simulated series.</summary>
/// <remarks>
/// Every bound was set before the first run. It allows four standard errors of a share of <see cref="Runs"/> series
/// plus 0.001 for uncertainty in the reference.
/// </remarks>
public sealed class RangeSimulationTests
{
    private const int Runs = 20_000;
    private const double Level = 0.9;

    private static readonly string[] s_names = ["fixed_level", "trend", "correlated_steps", "moving_level"];
    private static readonly JsonElement s_file = ReferenceFile.Load("simulations.json");

    public static TheoryData<string> Names => [.. s_names];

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
    /// The README gives these shares, for 60 months of history: one month ahead, 12 months ahead and the total of 12.
    /// </summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void RangesAreWrongWhenTheAssumptionIsFalse(string name)
    {
        var expected = ReferenceFile.Find(s_file.GetProperty("shares"), name);
        var held = Count(Forecasters.LastSeason(expected.GetProperty("season").GetInt32()), 60, 12, draws =>
        {
            switch (name)
            {
                case "fixed_level":
                    return draws;
                case "trend":
                    return RandomNumbers.Accumulate(Array.ConvertAll(draws, step => step + 0.5));
                case "correlated_steps":
                    draws[0] /= Math.Sqrt(0.75);
                    for (var i = 1; i < draws.Length; i++)
                    {
                        draws[i] += 0.5 * draws[i - 1];
                    }

                    return RandomNumbers.Accumulate(draws);
                default:
                    // The level moves, so the changes over a year are alike in neighboring months.
                    return RandomNumbers.Accumulate(draws);
            }
        });

        AssertShare(expected.GetProperty("first").GetDouble(), held.First);
        AssertShare(expected.GetProperty("last").GetDouble(), held.Last);
        AssertShare(expected.GetProperty("total").GetDouble(), held.Total);
    }

    [Fact]
    public void TheFileHoldsEveryCase()
    {
        Assert.Equal(s_names, s_file.GetProperty("shares").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
    }

    private static void AssertShare(double expected, double actual)
    {
        // The last term allows for the reference, which counts 20 times as many series.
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
            Check(forecast.Total, values[length..].Sum(), ref total);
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
