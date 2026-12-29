// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Warnings;

internal sealed record Estimate(double Value, double Signed, double Absolute, bool Miss)
{
    internal static Estimate Score(double value, double signed, double tolerance) =>
        new(value, signed, Math.Abs(signed), Math.Abs(signed) > tolerance);
}

internal sealed record Quantity(string Name, Truth Reference, Estimate Mean, Estimate Q95, Estimate Probability,
    double RHat, double MeanEss, double Bulk, double Tail, double RelativeMcse, int Chains)
{
    public bool MeanMiss => Mean.Miss;
    public bool QuantileMiss => Q95.Miss;
    public bool TailMiss => Probability.Miss;
    public bool RHatWarning => !(RHat <= 1.01);
    public bool BulkWarning => !(Bulk >= 100 * Chains);
    public bool TailWarning => !(Tail >= 100 * Chains);
    public bool Warning => RHatWarning || BulkWarning || TailWarning;
    public bool Only => RHatWarning && !BulkWarning && !TailWarning;
    internal bool Known => double.IsFinite(Mean.Signed) && double.IsFinite(Q95.Signed) && double.IsFinite(Probability.Signed);
    internal bool Miss => MeanMiss || QuantileMiss || TailMiss;

    internal static Quantity Measure(string name, double[] values, int chains, Truth truth, BinaryWriter? export)
    {
        var draws = values.Length / chains;
        var matrix = new ReadOnlyTensorSpan<double>(values, [chains, draws]);
        var ranks = ChainDiagnostics.EvaluateRanks(matrix);
        var ess = ChainDiagnostics.EffectiveSampleSize(matrix);
        if (export is not null)
        {
            export.Write(chains);
            export.Write(draws);
            foreach (var value in values)
            {
                export.Write(value);
            }
        }

        var ordered = values.Order().ToArray();
        var mean = values.Average();
        var q95 = Design.Quantile(ordered, 0.95);
        var above = values.Count(x => x > truth.Q975);
        // Subtract in counts to preserve exact equality at the 0.015 boundary.
        var denominator = truth.Tail == 0.01 ? 100 : 40;
        var delta = (denominator * (long)above - values.Length) / ((double)denominator * values.Length);
        var precision = ordered[0] != ordered[^1] && double.IsFinite(ess) && ess > 0 ? 1 / Math.Sqrt(ess) : double.NaN;
        return new(name, truth, Estimate.Score(mean, (mean - truth.Mean) / truth.Sd, 0.10),
            Estimate.Score(q95, (q95 - truth.Q95) / truth.Sd, 0.20),
            Estimate.Score((double)above / values.Length, delta, 0.015),
            ranks.RankNormalizedRHat, ess, ranks.BulkEffectiveSampleSize, ranks.TailEffectiveSampleSize, precision, chains);
    }
}

internal enum Rule
{
    Default,
    Limit102,
    Limit105,
    Limit110,
    Lookup,
    Advisory,
    Precision
}

internal sealed record Fit(Trial Trial, Quantity[] Values, Trajectories? Nuts = null, string? Failure = null)
{
    public double? FiniteMeanEss => Trial.Group == "scalar" ? Design.FiniteEss(Trial.Chains, Trial.Draws, Trial.Rho) : null;
    public bool Complete => Failure is null && Values.Length == Trial.Width;
    public bool Accurate => Complete && Values.All(q => q.Known && !q.Miss);
    public bool Miss => Values.Any(q => q.Miss);
    public double? Maximum => !Complete ? null : Values.Any(q => double.IsNaN(q.RHat))
        ? double.NaN : Values.Max(q => q.RHat);
    public bool RHatWarning => Values.Any(q => q.RHatWarning);
    public bool BulkWarning => Values.Any(q => q.BulkWarning);
    public bool TailWarning => Values.Any(q => q.TailWarning);
    public bool Unavailable => !Complete || (Trial.Nuts && (Nuts is null || Nuts.Unavailable.Length > 0));
    public bool Other => Unavailable || BulkWarning || TailWarning || Nuts is { Problem: true };
    public bool Warning => Other || RHatWarning;
    public bool Only => !Other && RHatWarning;
    public bool Note => Values.Any(q => q.RHat is > 1.01 and <= 1.05);

    internal bool? Blocks(Rule rule, IReadOnlyDictionary<Cell, double> limits)
    {
        if (rule == Rule.Lookup && (!limits.TryGetValue(Trial.Cell, out var limit) || !double.IsFinite(limit)))
        {
            return null;
        }

        var threshold = rule switch
        {
            Rule.Default => 1.01,
            Rule.Limit102 => 1.02,
            Rule.Limit105 or Rule.Advisory or Rule.Precision => 1.05,
            Rule.Limit110 => 1.10,
            Rule.Lookup => limits[Trial.Cell],
            _ => throw new ArgumentOutOfRangeException(nameof(rule))
        };

        return Other || Values.Any(q => !(q.RHat <= threshold)
            || (rule == Rule.Precision && !(q.RelativeMcse <= 0.05)));
    }
}

internal static class Decision
{
    internal static double Upper(int losses, int errors) => errors == 0 ? double.NaN : losses == errors ? 1 :
        new BetaDistribution(losses + 1, errors - losses).Quantile(1 - 0.05 / 42);

    internal static bool Benefit(int baseline, int alternative) => baseline > 0 && 5 * alternative <= 4 * baseline;

    internal static string Band(double? rhat) => rhat switch
    {
        null => "unavailable",
        double.NaN => "undefined",
        double.PositiveInfinity or double.NegativeInfinity => "infinite",
        < 1 => "below",
        <= 1.01 => "near",
        <= 1.05 => "middle",
        _ => "high"
    };
}
