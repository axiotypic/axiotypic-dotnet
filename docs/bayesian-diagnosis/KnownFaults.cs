// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Bayesian;

namespace DiagnosisTrial;

/// <summary>A fault of the trial that has a fix, with the least counts that the test accepts.</summary>
/// <param name="Name">The name of its case.</param>
/// <param name="Warning">
/// The sign of the fault: the warning of <c>CheckSampling</c> that most of its fits raise. It is null for a model that samples well and
/// does not suit the data. The sign is then an unusual spread, largest or smallest value, or an unusual mean under the prior.
/// </param>
/// <param name="Faulty">How many datasets the model with the fault is fitted to. A model that is slow to sample has fewer.</param>
/// <param name="Shown">How many of those fits must show the sign.</param>
/// <param name="Clean">How many of the 20 fits with the fix must pass and not show the sign.</param>
internal sealed record KnownFault(string Name, SamplingDiagnostic? Warning, int Faulty, int Shown, int Clean);

/// <summary>How many fits of one run of the test showed the sign, and how many were clean with the fix.</summary>
internal readonly record struct FaultCounts(int Shown, int Clean);

/// <summary>Fits each known fault, and its fix, to many datasets.</summary>
internal static class KnownFaults
{
    internal const string Header = "fault,firstDataset,shown,faultyFits,clean,fixedFits,withinLimits";
    internal const int Fixed = 20;

    internal static readonly KnownFault[] All =
    [
        new("centered-weak", SamplingDiagnostic.Divergences, 10, 7, 15),
        new("weak-rates", SamplingDiagnostic.Divergences, 10, 7, 17),
        new("separation", SamplingDiagnostic.Divergences, 10, 7, 17),
        new("two-values", SamplingDiagnostic.Divergences, 10, 7, 17),
        new("row-effects", SamplingDiagnostic.Ebfmi, 10, 7, 17),
        new("off-center", SamplingDiagnostic.MaximumDepthHits, 4, 2, 17),
        new("unidentified", SamplingDiagnostic.MaximumDepthHits, 4, 2, 17),
        new("twin-predictors", SamplingDiagnostic.MaximumDepthHits, 4, 2, 17),
        new("noncentered-strong", SamplingDiagnostic.BulkEffectiveSampleSize, 10, 7, 16),
        new("too-short", SamplingDiagnostic.BulkEffectiveSampleSize, 10, 7, 16),
        new("two-modes", SamplingDiagnostic.RankNormalizedRHat, 20, 11, 16),
        new("heavy-tail", SamplingDiagnostic.RankNormalizedRHat, 20, 5, 17),
        new("overdispersed", null, 10, 7, 13),
        new("extra-zeros", null, 10, 7, 17),
        new("varying-rates", null, 10, 7, 17),
        new("outliers", null, 10, 5, 17),
        new("skewed", null, 10, 4, 17),
        new("prior-conflict", null, 10, 7, 16),
    ];

    /// <summary>Runs the test once for a fault. Each fit uses one thread, so the fits run side by side.</summary>
    internal static FaultCounts Count(KnownFault fault, int first, CancellationToken token = default)
    {
        var variants = ((Case[])[.. Case.All, .. Unseen.All, .. Published.All]).Single(c => c.Name == fault.Name).Variants;
        var original = variants.Single(v => v.Name == "original");
        var repaired = variants.Single(v => v.Name == "fix");
        int shown = 0, clean = 0;
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = token };
        Parallel.For(0, fault.Faulty + Fixed, parallel, i =>
        {
            var changed = i >= fault.Faulty;
            var (passed, sign) = Fit(changed ? repaired : original, fault, first + (changed ? i - fault.Faulty : i));
            // A model that does not suit the data must also pass the sampling check, because that is what makes the fault easy to miss.
            if (!changed && sign && (passed || fault.Warning is not null))
            {
                Interlocked.Increment(ref shown);
            }
            else if (changed && passed && !sign)
            {
                Interlocked.Increment(ref clean);
            }
        });
        return new FaultCounts(shown, clean);
    }

    private static (bool Passed, bool Sign) Fit(Variant variant, KnownFault fault, int seed)
    {
        var model = variant.Build(seed);
        var fit = model.Sample(variant.Options(new NutsOptions((ulong)(1000 + seed)) { MaxDegreeOfParallelism = 1 }));
        var check = fit.CheckSampling();
        return (check.Passed, fault.Warning is { } warning ? check.Findings.Any(f => f.Diagnostic == warning)
            : fault.Name == "prior-conflict" ? MeanIsUnusual(model) : ValuesAreUnusual(model, fit));
    }

    // The limits of 0.01 and 0.005 are the ones that the trial set for its rules.
    private static bool ValuesAreUnusual(Model model, Posterior fit)
    {
        var replicated = model.CheckPredictions(fit, "y", 5);
        var spread = replicated.Statistic(v => TensorPrimitives.StdDev(v));
        return Math.Min(spread.AtLeastObserved, spread.AtMostObserved) < 0.01
            || replicated.Statistic(v => TensorPrimitives.Max(v)).AtLeastObserved < 0.01
            || replicated.Statistic(v => TensorPrimitives.Min(v)).AtMostObserved < 0.01;
    }

    private static bool MeanIsUnusual(Model model)
    {
        var mean = model.CheckPredictions(model.SamplePrior(4000, 9), "y", 6).Statistic(v => TensorPrimitives.Average(v));
        return Math.Min(mean.AtLeastObserved, mean.AtMostObserved) < 0.005;
    }

    /// <summary>Runs the test several times, each time with its own datasets.</summary>
    internal static string[] Runs(int first, int runs) => [.. from run in Enumerable.Range(0, runs)
        from fault in All
        let start = first + (run * Fixed)
        let counts = Count(fault, start)
        let within = counts.Shown >= fault.Shown && counts.Clean >= fault.Clean
        select FormattableString.Invariant($"{fault.Name},{start},{counts.Shown},{fault.Faulty},{counts.Clean},{Fixed},{(within ? 1 : 0)}")];
}
