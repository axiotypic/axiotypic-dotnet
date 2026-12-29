// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>
/// Repeats the trial of ranges for a yearly total in docs/forecasting-plan.md: a level that moves by 0.3 of each month's
/// surprise, and the 90% range of the next 12 months from whole simulated paths.
/// </summary>
/// <remarks>
/// The plan derives the limits from the published shares, and they were agreed before this simulation was written. The
/// seeds were set before the first run. A history whose average did not settle counts as a total that was not held.
/// </remarks>
public sealed class AnnualCoverageTests(ITestOutputHelper output)
{
    private const int Histories = 5_000;
    private const int Paths = 10_000;
    private const int Horizon = 12;
    private const double Level = 0.9;
    private const ulong Seed = 235;

    [Theory(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    [InlineData(24, 4_486, 4_701)]
    [InlineData(36, 4_432, 4_656)]
    [InlineData(60, 4_378, 4_610)]
    [InlineData(120, 4_378, 4_610)]
    public void WholePathsHoldTheYearlyTotalAsOftenAsPublished(int months, int fewest, int most)
    {
        var (paths, integrated, best, lastValue, lastSeason) = (0, 0, 0, 0, 0);
        var unstable = new ConcurrentBag<int>();
        var noBest = new ConcurrentBag<int>();
        var token = TestContext.Current.CancellationToken;
        Parallel.For(0, Histories, new ParallelOptions { CancellationToken = token }, history =>
        {
            // The number of months keeps the histories of the four rows apart. A run keeps their paths apart.
            var random = new Philox(((UInt128)months << 64) | Seed, (uint)history);
            var values = Simulate(random, months + Horizon);
            var known = values.AsSpan(0, months);
            var outcome = History.Sum(values.AsSpan(months));

            Count(Forecasters.LastValue().Fit(known).Forecast(Horizon), outcome, ref lastValue);
            Count(Forecasters.LastSeason(Horizon).Fit(known).Forecast(Horizon), outcome, ref lastSeason);

            var fit = LocalLevelWeighting.Fit(known);
            try
            {
                Count(fit.Best.Model.Forecast(Horizon), outcome, ref best);
            }
            catch (InvalidOperationException)
            {
                noBest.Add(history);
            }

            if (fit.Posterior is not { } mixture)
            {
                unstable.Add(history);
                return;
            }

            var run = (months * 10_000L) + history;
            var forecast = new AveragedLevelModel(fit).Forecast(Horizon, Paths, Seed, run, cancellationToken: token);
            Count(forecast, outcome, ref paths);
            if (mixture.YearProbability(outcome) is >= (1 - Level) / 2 and <= (1 + Level) / 2)
            {
                Interlocked.Increment(ref integrated);
            }
        });

        output.WriteLine($"{months} months, {Histories} histories, seed {Seed}, runs {months * 10_000L} and up:");
        output.WriteLine($"whole paths {paths}, integrated {integrated}, best setting {best}, "
            + $"last value {lastValue}, last season {lastSeason}");
        output.WriteLine($"averages that did not settle: {unstable.Count} [{string.Join(", ", unstable.Order())}]");
        output.WriteLine($"no best setting: {noBest.Count} [{string.Join(", ", noBest.Order())}]");
        Assert.InRange(paths, fewest, most);
    }

    private static double[] Simulate(Philox random, int count)
    {
        var values = RandomNumbers.Normal(random, count);
        var level = 0.0;
        for (var i = 0; i < count; i++)
        {
            var surprise = values[i];
            values[i] = level + surprise;
            level += 0.3 * surprise;
        }

        return values;
    }

    private static void Count(Forecast forecast, double outcome, ref int count)
    {
        var (lower, upper) = forecast.Total.GetInterval(Level);
        if (lower <= outcome && outcome <= upper)
        {
            Interlocked.Increment(ref count);
        }
    }
}
