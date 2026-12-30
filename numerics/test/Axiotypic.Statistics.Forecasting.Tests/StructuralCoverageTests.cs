// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>
/// Counts how often the 90% range for the next year holds its total, for simulated series with a trend and a season of 12.
/// </summary>
/// <remarks>
/// The seeds and the limit were set before the first run. A method whose ranges held 87% of the totals would fall below the
/// limit in one of the 32 cases with a probability of at most 1%. There is no upper limit, because the ranges are meant to be
/// cautious. The settings of every case are inside the ranges that the method averages over.
/// </remarks>
public sealed class StructuralCoverageTests(ITestOutputHelper output)
{
    private const int Histories = 1_000;
    private const int Fewest = 832;
    private const int Horizon = 12;
    private const ulong Seed = 2354;

    // The standard deviation of a change in the level, the slope and the season, and the damping, at a scale of one.
    private static readonly (string Name, StructuralShares Setting)[] s_series =
    [
        ("still", new(0.3, 0, 0, 0.9)),
        ("usual", new(0.3, 0.02, 0.05, 0.95)),
        ("fast", new(0.3, 0.1, 0.2, 0.9)),
        ("jumpy", new(0.6, 0.05, 0.1, 0.9)),
    ];

    public static MatrixTheoryData<Trend, int, int> Cases => new([Trend.Linear, Trend.Damped], [24, 36, 60, 120], [0, 1, 2, 3]);

    [Theory(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    [MemberData(nameof(Cases))]
    public void WholePathsHoldTheYearlyTotal(Trend trend, int months, int series)
    {
        var (name, setting) = s_series[series];
        var (held, best, unsettled, limits, failed) = (0, 0, 0, 0, 0);
        var token = TestContext.Current.CancellationToken;
        Parallel.For(0, Histories, new ParallelOptions { CancellationToken = token }, history =>
        {
            // The case and the history number keep every history and its paths apart.
            var row = ((int)trend * 100_000) + (months * 100) + series;
            var values = Simulate(new Philox(((UInt128)row << 64) | Seed, (uint)history), setting, trend, months + Horizon);
            var outcome = values.AsSpan(months).ToArray().Sum();
            var model = Forecasters.Structural(trend, Horizon).Fit(values.AsSpan(0, months));
            Count(model.Forecast(Horizon, 10_000, Seed, ((long)row * 1_000) + history, cancellationToken: token), ref held);
            if (model.Warnings.HasFlag(ForecastWarnings.AverageNotSettled))
            {
                Interlocked.Increment(ref unsettled);
            }

            if ((model.Warnings & ~ForecastWarnings.AverageNotSettled) != 0)
            {
                Interlocked.Increment(ref limits);
            }

            try
            {
                Count(model.GetBestSetting().Model.Forecast(Horizon), ref best);
            }
            catch (InvalidOperationException)
            {
                Interlocked.Increment(ref failed);
            }

            void Count(Forecast forecast, ref int count)
            {
                var (lower, upper) = forecast.Total.GetInterval(0.9);
                if (lower <= outcome && outcome <= upper)
                {
                    Interlocked.Increment(ref count);
                }
            }
        });

        output.WriteLine($"{trend}, {months} months, {name}: held {held} of {Histories}, best setting {best}, "
            + $"did not settle {unsettled}, near a limit {limits}, no best setting {failed}");
        Assert.True(held >= Fewest, $"{held} of {Histories}");
    }

    // The starting values do not matter, because the method takes them as unknown. Start them at zero.
    private static double[] Simulate(Philox random, StructuralShares setting, Trend trend, int count)
    {
        var normals = RandomNumbers.Normal(random, 4 * count);
        var effects = new List<double>(new double[Horizon - 1]);
        var (level, slope) = (0.0, 0.0);
        var values = new double[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = level + effects[0] + Math.Sqrt(1 - setting.Gain) * normals[4 * i];
            level += slope + setting.Gain * normals[4 * i + 1];
            slope = (trend == Trend.Damped ? setting.Damping : 1) * slope + setting.Slope * normals[4 * i + 2];
            effects.Insert(0, -effects.Sum() + setting.Season * normals[4 * i + 3]);
            effects.RemoveAt(Horizon - 1);
        }

        return values;
    }
}
