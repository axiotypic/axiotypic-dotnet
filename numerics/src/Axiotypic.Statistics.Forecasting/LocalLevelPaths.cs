// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Simulates joint futures of a changing level from the weighted settings.</summary>
internal static class LocalLevelPaths
{
    /// <summary>
    /// Path i uses job i of its run. The layout of its stream is part of the replay contract: a uniform value for the
    /// setting, one for the chi-squared scale, a normal value for the level at the last row, and then for each period a
    /// normal value for the change and one for the reading.
    /// </summary>
    internal static SimulatedForecast Simulate(LocalLevelMixture mixture, int horizon, int paths, ulong seed, long run,
        int maxDegreeOfParallelism, CancellationToken cancellationToken)
    {
        if (Math.Max((long)horizon * paths, 2L * horizon + 1) > Array.MaxLength)
        {
            throw new OverflowException("The paths need more values than one array can hold.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var chiSquared = new ChiSquaredDistribution(mixture.DegreesOfFreedom);
        var values = new double[horizon * paths];
        var totals = new double[paths];
        ReplicateLoop.Run(paths, maxDegreeOfParallelism, () => new double[2 * horizon + 1], (path, normals) =>
        {
            var random = PhiloxStreams.Create(seed, RandomStreamOperation.NumericsForecast, run, path);
            var draw = mixture.Draw(random.NextDouble(), chiSquared.Sample(random));
            NormalDistribution.Standard.Sample(normals, random);
            var periods = values.AsSpan(path * horizon, horizon);
            var changeDeviation = Math.Sqrt(draw.LevelVariance);
            var noiseDeviation = Math.Sqrt(draw.MeasurementVariance);

            // Add the rounded level only after all the smaller changes and errors.
            var distance = draw.LevelCorrection + Math.Sqrt(draw.Variance) * normals[0];
            for (var i = 0; i < horizon; i++)
            {
                distance += changeDeviation * normals[2 * i + 1];
                periods[i] = draw.Level + (distance + noiseDeviation * normals[2 * i + 2]);
                if (!double.IsFinite(periods[i]))
                {
                    throw new OverflowException("A simulated value is too large for a double.");
                }
            }

            totals[path] = History.Sum(periods);
            if (!double.IsFinite(totals[path]))
            {
                throw new OverflowException("The total of a simulated path is too large for a double.");
            }
        }, finish: null, progress: null, cancellationToken);

        return SimulatedForecast.Create(values, totals);
    }
}
