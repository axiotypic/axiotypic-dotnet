// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

internal sealed record RankTrial(string Metric, Fit Fit, MetricSetup[] Windows, double? ApplyNanoseconds)
{
    internal static RankTrial Measure(Target target, NutsOptions settings, MassAdaptationMode mode,
        double[][]? starts, CancellationToken token)
    {
        var windows = new List<MetricSetup>();
        var fit = Fit.Measure(target, settings, mode, out var sample, token, initialPositions: starts,
            report: windows.Add);
        return new(mode.ToString(), fit, [.. windows], sample is null ? null : TimeApplications(target.Model, sample));
    }

    // Outside the end-to-end timings, exercise the final metric of every chain with fixed inputs.
    // Include one momentum transform, velocity and kinetic energy per repetition. No target calls or RNG.
    private static double TimeApplications(CompiledModel model, NutsSample sample)
    {
        const int Repetitions = 8192;
        var elapsed = TimeSpan.Zero;
        var source = Enumerable.Range(1, model.CoordinateCount).Select(i => 1.0 / i).ToArray();
        var p = new double[source.Length];
        var v = new double[source.Length];
        var sum = 0.0;
        foreach (var chain in sample.Chains)
        {
            var integrator = new LeapfrogIntegrator(model).WithInverseMass(chain.InverseMass, chain.Correction);
            for (var pass = 0; pass < 2; pass++)
            {
                var clock = Stopwatch.GetTimestamp();
                for (var i = 0; i < Repetitions; i++)
                {
                    source.CopyTo(p, 0);
                    integrator.ScaleMomentum(p);
                    integrator.Velocity(p, v);
                    sum += integrator.Kinetic(p) + v[0];
                }

                if (pass == 1)
                {
                    elapsed += Stopwatch.GetElapsedTime(clock);
                }
            }
        }

        if (!double.IsFinite(sum))
        {
            throw new InvalidOperationException("Repeated metric application failed.");
        }

        return elapsed.TotalNanoseconds / Repetitions / sample.Chains.Count;
    }

    // Start 16 standard deviations out along the narrow axis and two out along the wide axis.
    internal static double[][] DifficultStarts()
    {
        var result = new double[4][];
        for (var i = 0; i < result.Length; i++)
        {
            var a = i % 2 == 0 ? 4 : -4;
            var b = i < 2 ? 8 : -8;
            result[i] = [(a + b) / Math.Sqrt(2), (a - b) / Math.Sqrt(2)];
        }

        return result;
    }
}
