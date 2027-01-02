// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using Axiotypic.Statistics.Bayesian;

namespace LogDensityStudy;

/// <summary>Fits every case and applies the limits of <c>CheckSampling</c> to the log density.</summary>
internal static class Fits
{
    internal const string Header = "group,case,variant,dataset,passedBy027,findings,logDensityFindings,rhat,bulkEss,tailEss,ebfmi,"
        + "logDensityRHat,logDensityBulkEss,logDensityTailEss,shareWrong";

    /// <summary>The first dataset and the number of datasets for each case in the run that counts.</summary>
    internal const int First = 4001;
    internal const int Count = 100;

    // The tolerances of the R-hat decision in issue 949, in standard deviations.
    private const double MeanTolerance = 0.05;
    private const double QuantileTolerance = 0.15;

    /// <summary>Gives every case its own datasets, so no two fits share data or random numbers.</summary>
    internal static IEnumerable<(StudyCase Case, int Dataset)> Plan(int first, int count) =>
        Cases.All.SelectMany((c, i) => Enumerable.Range(first + (i * count), count).Select(dataset => (c, dataset)));

    internal static string[] Run(int first, int count, string[] names)
    {
        var jobs = Plan(first, count).Where(job => names.Length == 0 || names.Contains(job.Case.Case)).ToArray();
        var lines = new string[jobs.Length];
        // Each fit uses one thread, so the fits run side by side. The order of the lines does not depend on timing.
        Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, jobs.Length), EnumerablePartitionerOptions.NoBuffering),
            i => lines[i] = Measure(jobs[i].Case, jobs[i].Dataset));
        return [Header, .. lines];
    }

    internal static Posterior Sample(StudyCase c, int dataset) =>
        c.Variant.Build(dataset).Sample(c.Variant.Options(new NutsOptions((ulong)(1000 + dataset)) { MaxDegreeOfParallelism = 1 }));

    internal static RankDiagnostics LogDensity(Posterior fit) => ChainDiagnostics.EvaluateRanks([.. Enumerable.Range(0, fit.Chains)
        .Select(chain => Array.ConvertAll(fit.Statistics(chain).ToArray(), draw => draw.LogDensity))]);

    private static string Measure(StudyCase c, int dataset)
    {
        var fit = Sample(c, dataset);
        var check = fit.CheckSampling();
        var ranks = fit.Quantities.Select(q => ChainDiagnostics.EvaluateRanks([.. q.Draws().ToArray().Chunk(fit.Draws)])).ToArray();
        var logDensity = LogDensity(fit);
        var findings = string.Join('+', check.Findings.Select(f => f.Diagnostic).Distinct().Order());
        var wrong = c.Exact is { } exact ? fit.Quantities.Where(q => q.Variable.Name == "x").Average(q => IsWrong(q.Draws().ToArray(), exact) ? 1.0 : 0) : double.NaN;
        return FormattableString.Invariant($"{c.Group},{c.Case},{c.Variant.Name},{dataset},{(PassesBy027(check) ? 1 : 0)},{findings},{Warnings(logDensity, fit.Chains)},")
            + FormattableString.Invariant($"{ranks.Max(r => r.RankNormalizedRHat):G5},{ranks.Min(r => r.BulkEffectiveSampleSize):F0},{ranks.Min(r => r.TailEffectiveSampleSize):F0},")
            + FormattableString.Invariant($"{Enumerable.Range(0, fit.Chains).Min(fit.Ebfmi):G3},{logDensity.RankNormalizedRHat:G5},")
            + FormattableString.Invariant($"{logDensity.BulkEffectiveSampleSize:F0},{logDensity.TailEffectiveSampleSize:F0},{wrong:G3}");
    }

    /// <summary>
    /// Whether a fit passes by the rule of version 0.27, which the plan uses. Later versions never pass a fit with one chain, or one whose
    /// warm-up was too short to learn the scales.
    /// </summary>
    /// <remarks>R-hat alone is missing only if there is one chain. A short chain or a dropped parameter leaves out ESS too.</remarks>
    internal static bool PassesBy027(SamplingCheck check) =>
        check.Findings.All(finding => finding.Diagnostic == SamplingDiagnostic.WarmupSteps)
            && check.Unavailable.All(missing => missing.Diagnostic == SamplingDiagnostic.RankNormalizedRHat);

    // Like CheckSampling, this tests for success, so an undefined value warns.
    internal static string Warnings(RankDiagnostics ranks, int chains)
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

    internal static bool IsWrong(double[] draws, Marginal exact)
    {
        Array.Sort(draws);
        var place = 0.95 * (draws.Length - 1);
        var below = (int)place;
        var quantile = double.Lerp(draws[below], draws[below + 1], place - below);
        var limit = exact.Exceeded(0.025);
        return Math.Abs(TensorPrimitives.Average(draws)) > MeanTolerance * exact.Sd
            || Math.Abs(quantile - exact.Exceeded(0.05)) > QuantileTolerance * exact.Sd
            || MissesTail(draws.Count(v => v > limit), draws.Length);
    }

    /// <summary>Whether a share is more than 1 percentage point from 2.5%. Whole numbers keep an error of exactly 1 point inside.</summary>
    internal static bool MissesTail(int above, int count) => 5 * Math.Abs((40L * above) - count) > 2L * count;
}
