// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using Axiotypic.Statistics.Bayesian;

namespace LogDensityStudy;

/// <summary>Fits every case and applies the limits of <c>CheckSampling</c> to the log density.</summary>
internal static class Fits
{
    internal const string Header = "group,case,variant,dataset,passed,findings,logDensityFindings,rhat,bulkEss,tailEss,ebfmi,"
        + "logDensityRHat,logDensityBulkEss,logDensityTailEss,shareWrong";

    // The tolerances of the R-hat decision in issue 949, in standard deviations and as a probability.
    private const double MeanTolerance = 0.05;
    private const double QuantileTolerance = 0.15;
    private const double TailTolerance = 0.01;

    internal static string[] Run(int first, int count, string[] names)
    {
        var jobs = (from c in Cases.All
                    where names.Length == 0 || names.Contains(c.Case)
                    from dataset in Enumerable.Range(first, count)
                    select (Case: c, Dataset: dataset)).ToArray();
        var lines = new string[jobs.Length];
        // Each fit uses one thread, so the fits run side by side. The order of the lines does not depend on timing.
        Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, jobs.Length), EnumerablePartitionerOptions.NoBuffering),
            i => lines[i] = Measure(jobs[i].Case, jobs[i].Dataset));
        return [Header, .. lines];
    }

    private static string Measure(StudyCase c, int dataset)
    {
        var fit = c.Variant.Build(dataset).Sample(c.Variant.Options(new NutsOptions((ulong)(1000 + dataset)) { MaxDegreeOfParallelism = 1 }));
        var check = fit.CheckSampling();
        var ranks = fit.Quantities.Select(q => ChainDiagnostics.EvaluateRanks([.. q.Draws().ToArray().Chunk(fit.Draws)])).ToArray();
        var logDensity = ChainDiagnostics.EvaluateRanks([.. Enumerable.Range(0, fit.Chains)
            .Select(chain => Array.ConvertAll(fit.Statistics(chain).ToArray(), draw => draw.LogDensity))]);
        var findings = string.Join('+', check.Findings.Select(f => f.Diagnostic).Distinct().Order());
        var wrong = c.Exact is { } exact ? fit.Quantities.Where(q => q.Variable.Name == "x").Average(q => IsWrong(q.Draws().ToArray(), exact) ? 1.0 : 0) : double.NaN;
        return FormattableString.Invariant($"{c.Group},{c.Case},{c.Variant.Name},{dataset},{(check.Passed ? 1 : 0)},{findings},{Warnings(logDensity, fit.Chains)},")
            + FormattableString.Invariant($"{ranks.Max(r => r.RankNormalizedRHat):G5},{ranks.Min(r => r.BulkEffectiveSampleSize):F0},{ranks.Min(r => r.TailEffectiveSampleSize):F0},")
            + FormattableString.Invariant($"{Enumerable.Range(0, fit.Chains).Min(fit.Ebfmi):G3},{logDensity.RankNormalizedRHat:G5},")
            + FormattableString.Invariant($"{logDensity.BulkEffectiveSampleSize:F0},{logDensity.TailEffectiveSampleSize:F0},{wrong:G3}");
    }

    // Like CheckSampling, this tests for success, so an undefined value warns.
    private static string Warnings(RankDiagnostics ranks, int chains)
    {
        var limits = new SamplingCheckOptions();
        var minimum = (double)limits.MinEssPerChain * chains;
        var found = new List<SamplingDiagnostic>();
        if (!(ranks.RankNormalizedRHat <= limits.MaxRHat))
        {
            found.Add(SamplingDiagnostic.RankNormalizedRHat);
        }

        if (!(ranks.BulkEffectiveSampleSize >= minimum))
        {
            found.Add(SamplingDiagnostic.BulkEffectiveSampleSize);
        }

        if (!(ranks.TailEffectiveSampleSize >= minimum))
        {
            found.Add(SamplingDiagnostic.TailEffectiveSampleSize);
        }

        return string.Join('+', found);
    }

    private static bool IsWrong(double[] draws, Marginal exact)
    {
        Array.Sort(draws);
        var place = 0.95 * (draws.Length - 1);
        var below = (int)place;
        var quantile = double.Lerp(draws[below], draws[below + 1], place - below);
        var limit = exact.Exceeded(0.025);
        var above = draws.Count(v => v > limit) / (double)draws.Length;
        return Math.Abs(TensorPrimitives.Average(draws)) > MeanTolerance * exact.Sd
            || Math.Abs(quantile - exact.Exceeded(0.05)) > QuantileTolerance * exact.Sd
            || Math.Abs(above - 0.025) > TailTolerance;
    }
}
