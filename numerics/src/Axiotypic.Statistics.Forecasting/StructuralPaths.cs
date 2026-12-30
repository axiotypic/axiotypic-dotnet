// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Simulates joint futures of a level with a trend or a season from the weighted settings.</summary>
internal static class StructuralPaths
{
    /// <summary>
    /// Path i uses job i of its run. The layout of its stream is part of the replay contract: a uniform value for the
    /// setting, one for the chi-squared scale, and then a normal value for each period. A period depends on its own value and
    /// those before it, so a longer horizon leaves the earlier periods as they were.
    /// </summary>
    internal static SimulatedForecast Simulate(StructuralMixture mixture, StructuralRegression regression, LocalLevelUnits units,
        int horizon, int paths, ulong seed, long run, ForecastWarnings warnings, int maxDegreeOfParallelism,
        CancellationToken cancellationToken)
    {
        if ((long)horizon * paths > Array.MaxLength)
        {
            throw new OverflowException("The paths need more values than one array can hold.");
        }

        // Many paths share a setting, and its future takes far longer to calculate than a path. Do all of them together.
        var groups = new List<int>?[mixture.Settings.Length];
        for (var path = 0; path < paths; path++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (groups[mixture.Choose(CreateStream(path).NextDouble())] ??= []).Add(path);
        }

        var chosen = Enumerable.Range(0, groups.Length).Where(i => groups[i] is not null).ToArray();
        var chiSquared = new ChiSquaredDistribution(mixture.DegreesOfFreedom);
        var values = new double[horizon * paths];
        var totals = new double[paths];
        ReplicateLoop.Run(chosen.Length, maxDegreeOfParallelism, () => new double[horizon], (item, normals) =>
        {
            var setting = chosen[item];
            var future = regression.GetFuture(mixture.Settings[setting], horizon);
            foreach (var path in groups[setting]!)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var random = CreateStream(path);
                _ = random.NextDouble();
                var deviation = Math.Sqrt(mixture.GetSquares(setting) / chiSquared.Sample(random));
                NormalDistribution.Standard.Sample(normals, random);
                var periods = values.AsSpan(path * horizon, horizon);
                for (var month = 0; month < horizon; month++)
                {
                    var error = 0.0;
                    for (var i = 0; i <= month; i++)
                    {
                        error += future.Factor[month][i] * normals[i];
                    }

                    // This throws if the value does not fit in a double.
                    periods[month] = units.Restore(future.Means[month] + deviation * error, 1);
                }

                totals[path] = History.Sum(periods);
                if (!double.IsFinite(totals[path]))
                {
                    throw new OverflowException("The total of a simulated path is too large for a double.");
                }
            }
        }, finish: null, progress: null, cancellationToken);

        return SimulatedForecast.Create(values, totals, warnings);

        Philox CreateStream(int path) => PhiloxStreams.Create(seed, RandomStreamOperation.NumericsForecast, run, path);
    }
}
