// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Bayesian.WarningStudy;

// Independent chains with a stationary standard normal marginal at every draw.
internal sealed record StationaryNormal(int Chains, int Draws, double Correlation)
{
    public double FiniteMeanEss
    {
        get
        {
            // A chain of length n has n - k pairs at lag k. Include both orders in the variance of its mean.
            double sum = 0, power = Correlation;
            for (var lag = 1; lag < Draws; lag++)
            {
                sum += (Draws - lag) * power;
                power *= Correlation;
            }

            return (double)Chains * Draws / (1 + 2 * sum / Draws);
        }
    }

    internal void Fill(Span<double> data, Philox random)
    {
        var scale = Math.Sqrt(1 - Correlation * Correlation);
        NormalDistribution.Standard.Sample(data, random);
        for (var chain = 0; chain < Chains; chain++)
        {
            // The first draw of each chain already has the stationary distribution.
            var values = data.Slice(chain * Draws, Draws);
            for (var j = 1; j < values.Length; j++)
            {
                values[j] = Correlation * values[j - 1] + scale * values[j];
            }
        }
    }

    internal StudyFit Simulate(int seed)
    {
        var data = new double[checked(Chains * Draws)];
        Fill(data, new Philox(seed));
        return Measure(seed, data);
    }

    internal StudyFit Measure(int seed, ReadOnlySpan<double> data)
    {
        if (data.Length != checked(Chains * Draws))
        {
            throw new ArgumentException("Supply one complete chain per row.", nameof(data));
        }

        var values = new ReadOnlyTensorSpan<double>(data, [Chains, Draws]);
        var ranks = ChainDiagnostics.EvaluateRanks(values);
        var warnings = QuantityWarnings.Check(ranks, Chains, Draws);
        var diagnostics = new Diagnostics(ChainDiagnostics.EffectiveSampleSize(values), ranks.RankNormalizedRHat,
            ranks.BulkEffectiveSampleSize, ranks.TailEffectiveSampleSize);
        var above = 0;
        foreach (var value in data)
        {
            if (!double.IsFinite(value))
            {
                return new(seed, this, diagnostics, warnings, null, "Nonfinite draw");
            }

            if (value > NormalAccuracy.TailThreshold)
            {
                above++;
            }
        }

        var accuracy = new NormalAccuracy(
            Estimate.Measure(Stats.Mean(data), 0, 0.10),
            Estimate.Measure(Stats.Quantile(data, 0.95), NormalDistribution.Standard.Quantile(0.95), 0.20),
            Estimate.UpperTail(above, data.Length));
        return new(seed, this, diagnostics, warnings, accuracy, null);
    }
}

// A missing check is null. An undefined estimate from a check that ran is a finding, as in CheckSampling.
internal sealed record QuantityWarnings(bool? RHat, bool? BulkEss, bool? TailEss)
{
    private static readonly SamplingCheckOptions Limits = new();

    public bool? Any => RHat | BulkEss | TailEss;
    public bool? RHatAlone => RHat & !BulkEss & !TailEss;

    internal static QuantityWarnings Check(RankDiagnostics ranks, int chains, int draws)
    {
        var minimum = (double)chains * Limits.MinEssPerChain;
        return new(draws >= 4 ? !(ranks.RankNormalizedRHat <= Limits.MaxRHat) : null,
            draws >= 6 ? !(ranks.BulkEffectiveSampleSize >= minimum) : null,
            draws >= 6 ? !(ranks.TailEffectiveSampleSize >= minimum) : null);
    }
}

internal sealed record Estimate(double Value, double Reference, double SignedError, double Tolerance)
{
    public double AbsoluteError => Math.Abs(SignedError);
    public bool MaterialError => AbsoluteError > Tolerance;

    internal static Estimate Measure(double value, double reference, double tolerance) =>
        new(value, reference, value - reference, tolerance);

    // Subtract the exact probability 1/40 before rounding. Both 1% and 4% are on the allowed boundary.
    internal static Estimate UpperTail(int above, int count) =>
        new((double)above / count, 0.025, (40L * above - count) / (40.0 * count), 0.015);
}

internal sealed record NormalAccuracy(Estimate Mean, Estimate Quantile95, Estimate UpperTail)
{
    internal static readonly double TailThreshold = NormalDistribution.Standard.Quantile(0.975);

    public double Quantile975 { get; } = TailThreshold;
    public bool MaterialError => Mean.MaterialError || Quantile95.MaterialError || UpperTail.MaterialError;
}

internal sealed record Diagnostics(double MeanEss, double RankRHat, double BulkEss, double TailEss);

internal sealed record StudyFit(int Seed, StationaryNormal Process, Diagnostics Diagnostics,
    QuantityWarnings QuantityWarnings, NormalAccuracy? Accuracy, string? Failure)
{
    // There are no trajectory or energy records for a simulated process.
    public IReadOnlyList<string> UnavailableChecks { get; } =
        [nameof(SamplingDiagnostic.Divergences), nameof(SamplingDiagnostic.MaximumDepthHits),
            nameof(SamplingDiagnostic.Ebfmi)];

    internal string ToJson() => JsonSerializer.Serialize(this, StudyJson.Default.StudyFit);
}

[JsonSourceGenerationOptions(NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(StudyFit))]
internal sealed partial class StudyJson : JsonSerializerContext;
