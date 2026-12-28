// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian.WarningStudy;

// Finite estimates have their own denominators. The fit and warning totals also include undefined diagnostics.
internal sealed record DiagnosticSummary(int Count, double? Median)
{
    internal static DiagnosticSummary From(IEnumerable<double> values)
    {
        var finite = values.Where(double.IsFinite).ToArray();
        return new(finite.Length, finite.Length == 0 ? null : Stats.Median<double>(finite));
    }
}

internal sealed record ErrorSummary(int Count, double? Bias, double? MeanAbsoluteError, int MaterialErrors)
{
    internal static ErrorSummary From(IEnumerable<Estimate> estimates)
    {
        var sample = estimates.ToArray();
        return new(sample.Length, sample.Average(x => (double?)x.SignedError),
            sample.Average(x => (double?)x.AbsoluteError), sample.Count(x => x.MaterialError));
    }
}

// Pairwise intersections include the three-way intersection.
internal sealed record WarningCounts(int Checked, int Any, int RHat, int BulkEss, int TailEss, int RHatAndBulk,
    int RHatAndTail, int BulkAndTail, int AllThree, int RHatAlone)
{
    internal static WarningCounts From(IEnumerable<StudyFit> fits)
    {
        var checks = fits.Select(fit => fit.QuantityWarnings)
            .Where(q => q is { RHat: not null, BulkEss: not null, TailEss: not null }).ToArray();
        return new(checks.Length, checks.Count(q => q.Any is true), checks.Count(q => q.RHat is true),
            checks.Count(q => q.BulkEss is true), checks.Count(q => q.TailEss is true),
            checks.Count(q => q is { RHat: true, BulkEss: true }),
            checks.Count(q => q is { RHat: true, TailEss: true }),
            checks.Count(q => q is { BulkEss: true, TailEss: true }),
            checks.Count(q => q is { RHat: true, BulkEss: true, TailEss: true }),
            checks.Count(q => q.RHatAlone is true));
    }
}

internal sealed record GridSummary(int Chains, int Draws, double? Correlation, string? Band, int Fits, int Failures,
    DiagnosticSummary RankRHat, DiagnosticSummary FiniteMeanEss, DiagnosticSummary MeanEss, DiagnosticSummary BulkEss,
    DiagnosticSummary TailEss, ErrorSummary Mean, ErrorSummary Quantile95, ErrorSummary UpperTail,
    WarningCounts Warnings, WarningCounts OnAccurate, WarningCounts OnMaterialError)
{
    // Each fit reports exactly one quantity. The same counts apply to the fit and the quantity.
    public int Quantities => Fits;
    public int UnknownAccuracy => Fits - Mean.Count;

    internal static string BandOf(StudyFit fit)
    {
        if (fit.QuantityWarnings.RHat is null)
        {
            return "Unavailable";
        }

        return fit.Diagnostics.RankRHat switch
        {
            double.NaN => "Undefined",
            double.PositiveInfinity or double.NegativeInfinity => "Infinite",
            < 1 => "Below 1",
            <= 1.01 => "[1, 1.01]",
            <= 1.05 => "(1.01, 1.05]",
            _ => "Above 1.05",
        };
    }

    internal static IEnumerable<GridSummary> Group(IEnumerable<StudyFit> fits)
    {
        // Never pool different prefixes of a path as independent observations.
        foreach (var budget in fits.GroupBy(fit => (fit.Process.Chains, fit.Process.Draws)))
        {
            foreach (var cell in budget.GroupBy(fit => fit.Process.Correlation))
            {
                yield return Summarize(cell.ToArray(), cell.Key, null);
            }

            foreach (var band in budget.GroupBy(BandOf))
            {
                yield return Summarize(band.ToArray(), null, band.Key);
            }
        }
    }

    private static GridSummary Summarize(StudyFit[] fits, double? correlation, string? band)
    {
        var process = fits[0].Process;
        var scores = fits.Select(fit => fit.Accuracy).OfType<NormalAccuracy>().ToArray();
        return new(process.Chains, process.Draws, correlation, band, fits.Length,
            fits.Count(fit => fit.Failure is not null),
            DiagnosticSummary.From(fits.Select(fit => fit.Diagnostics.RankRHat)),
            DiagnosticSummary.From(fits.Select(fit => fit.Process.FiniteMeanEss)),
            DiagnosticSummary.From(fits.Select(fit => fit.Diagnostics.MeanEss)),
            DiagnosticSummary.From(fits.Select(fit => fit.Diagnostics.BulkEss)),
            DiagnosticSummary.From(fits.Select(fit => fit.Diagnostics.TailEss)),
            ErrorSummary.From(scores.Select(score => score.Mean)),
            ErrorSummary.From(scores.Select(score => score.Quantile95)),
            ErrorSummary.From(scores.Select(score => score.UpperTail)),
            WarningCounts.From(fits), WarningCounts.From(fits.Where(fit => fit.Accuracy?.MaterialError == false)),
            WarningCounts.From(fits.Where(fit => fit.Accuracy?.MaterialError == true)));
    }
}
