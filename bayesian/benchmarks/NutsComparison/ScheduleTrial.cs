// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

internal sealed record ScheduleTrial(string Schedule, Fit Fit, int? Restarts, double[][]? FinalInverseMass,
    double? LogMassSpread)
{
    internal static ScheduleTrial Measure(Target target, NutsOptions options, MassAdaptationMode mode,
        CancellationToken token)
    {
        var fit = Fit.Measure(target, options, mode, out var sample, token);
        if (sample is null || fit.Results is null)
        {
            return new(mode.ToString(), fit, null, null, null);
        }

        var restarts = fit.Results.Work.Searches - (options.InitialStepSize.HasValue ? 0 : options.Chains);
        double[][] masses = [.. sample.Chains.Select(chain => chain.InverseMass.ToArray())];
        return new(mode.ToString(), fit, restarts, masses, Spread(masses));
    }

    // A change of units shifts every log mass in a coordinate equally. Measure variation across chains first.
    internal static double Spread(double[][] masses)
    {
        var dimensions = masses[0].Length;
        var sum = 0.0;
        for (var j = 0; j < dimensions; j++)
        {
            var mean = masses.Average(row => Math.Log(row[j]));
            foreach (var row in masses)
            {
                var delta = Math.Log(row[j]) - mean;
                sum += delta * delta;
            }
        }

        return Math.Sqrt(sum / dimensions / (masses.Length - 1));
    }
}
