// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Only a stable fit has a predictive mixture. The likelihood estimate is independent of the prior.</summary>
internal sealed class LocalLevelWeightedFit(double[] history, LocalLevelRound[] rounds, LocalLevelMixture? posterior)
{
    // Ambiguity in the maximum need not prevent integration over all settings.
    private readonly Lazy<LocalLevelEstimate> _best = new(() => LocalLevelEstimation.Fit(history));

    internal LocalLevelEstimate Best => _best.Value;
    internal ReadOnlySpan<LocalLevelRound> Rounds => rounds;
    internal LocalLevelMixture? Posterior => posterior;
    internal bool IsStable => Posterior is not null;
}

/// <summary>Average the exact diffuse level model over gain and innovation scale.</summary>
internal static class LocalLevelWeighting
{
    internal static LocalLevelWeightedFit Fit(ReadOnlySpan<double> history, GainPrior prior = GainPrior.Uniform,
        int maxDraws = 4096)
    {
        if (!Enum.IsDefined(prior))
        {
            throw new ArgumentOutOfRangeException(nameof(prior));
        }

        if (maxDraws is < 128 or > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDraws));
        }

        // The change in units adds a common constant to all log weights.
        var units = LocalLevelUnits.FromHistory(history, minimumCount: 4, out var count);
        var values = new double[history.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = units.Center(history[i], 1);
        }

        var proposal = new LocalLevelProposal(values, prior);
        var diagnostics = new List<LocalLevelRound>();
        LocalLevelRound? previous = null;
        var consecutive = 0;
        for (var size = 128; size <= maxDraws; size *= 2)
        {
            var mixture = Average(values, proposal, size, count - 1, units);
            var current = mixture.Normalized;
            diagnostics.Add(mixture.Summary);
            consecutive = previous is not null && current.Passes(previous) ? consecutive + 1 : 0;
            if (consecutive == 2)
            {
                return new LocalLevelWeightedFit(history.ToArray(), diagnostics.ToArray(), mixture);
            }

            previous = current;
        }

        return new LocalLevelWeightedFit(history.ToArray(), diagnostics.ToArray(), posterior: null);
    }

    private static LocalLevelMixture Average(ReadOnlySpan<double> values, LocalLevelProposal proposal, int size,
        int degreesOfFreedom, LocalLevelUnits units)
    {
        var components = new LevelComponent[size];
        var logWeights = new double[size];
        for (var i = 0; i < size; i++)
        {
            var (gain, density) = proposal.At((i + 0.5) / size);
            var (profile, model) = LocalLevelProfile.Integrate(values, gain);
            logWeights[i] = proposal.LogTarget(profile, gain) - Math.Log(density);
            components[i] = new LevelComponent(gain, profile.Squares, model.Level, model.Variance,
                Math.Sqrt(profile.Scale * model.PeriodVariance(1)), Math.Sqrt(profile.Scale * model.TotalVariance(12)));
        }

        return new LocalLevelMixture(components, logWeights, degreesOfFreedom, units);
    }
}
