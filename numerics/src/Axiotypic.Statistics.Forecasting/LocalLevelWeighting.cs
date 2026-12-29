// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Observation units for the centered filter and its predictive distribution.</summary>
internal readonly record struct LocalLevelUnits(double Origin, int Exponent)
{
    internal double Center(double value, int periods)
    {
        if (!double.IsFinite(value))
        {
            return value;
        }

        var sum = new ExactProductSum();
        sum.AddProduct(value, 1, -Exponent);
        sum.AddProduct(Origin, -periods, -Exponent);
        return sum.GetSum();
    }

    internal double Restore(double value, int periods)
    {
        var sum = new ExactProductSum();
        sum.AddProduct(Origin, periods);
        sum.AddProduct(value, 1, Exponent);
        var result = sum.GetSum();
        return double.IsFinite(result) ? result : throw new OverflowException("The prediction is too large for a double.");
    }

    internal double RestoreVariance(double value, int divisorExponent = 0)
    {
        var power = 2 * Exponent - divisorExponent;
        var result = Math.ScaleB(value, power);
        if (!double.IsFinite(result) || Math.Abs(Math.ScaleB(result, -power) - value) > 1e-12 * value)
        {
            throw new OverflowException("The posterior variance cannot be represented with sufficient precision.");
        }

        return result;
    }

    private LevelInterval Restore(LevelInterval interval, int periods) =>
        new(Restore(interval.Mean, periods), Restore(interval.Lower, periods), Restore(interval.Upper, periods));

    internal LocalLevelRound Restore(LocalLevelRound round) => round with
    {
        LevelVariance = RestoreVariance(round.LevelVariance),
        MeasurementVariance = RestoreVariance(round.MeasurementVariance),
        Month = Restore(round.Month, 1),
        Year = Restore(round.Year, 12),
    };
}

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

        History.ThrowIfInfinite(history, nameof(history));
        var count = 0;
        var minimum = double.PositiveInfinity;
        var maximum = double.NegativeInfinity;
        foreach (var reading in history)
        {
            if (double.IsFinite(reading))
            {
                count++;
                minimum = Math.Min(minimum, reading);
                maximum = Math.Max(maximum, reading);
            }
        }

        if (count < 4)
        {
            throw new ArgumentException("Posterior variance means need at least four observed values.", nameof(history));
        }

        if (minimum == maximum)
        {
            throw new InvalidOperationException("A constant history has no positive scale.");
        }

        // The change in units adds a common constant to all log weights.
        var range = maximum - minimum;
        var units = new LocalLevelUnits(minimum, double.IsFinite(range) ? Math.ILogB(range) : 1024);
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
