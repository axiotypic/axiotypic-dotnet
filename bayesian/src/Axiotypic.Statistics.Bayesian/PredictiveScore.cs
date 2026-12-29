// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A predictive score with contributions and diagnostics in held-out unit order.</summary>
public sealed partial class PredictiveScore
{
    // Recovering the full-data log mean from ELPD plus its penalty can lose all its digits after a refit.
    private readonly double[]? _logMeanLikelihood;

    internal PredictiveScore(ScoringTarget target, PredictiveCriterion criterion, PointwiseScore[] scores,
        double[]? logMeanLikelihood)
    {
        _logMeanLikelihood = logMeanLikelihood;
        Target = target;
        Criterion = criterion;
        Pointwise = Array.AsReadOnly(scores);
        var values = Array.ConvertAll(scores, x => x.Elpd);
        Elpd = Total(values);
        StandardError = Error(values);
        EffectiveParameters = Total(Array.ConvertAll(scores, x => x.EffectiveParameters));
        WarningCount = scores.Count(x => x.HasWarning);
        ExactRefitCount = scores.Count(x => x.IsExactRefit);
    }

    internal ScoringTarget Target { get; }
    /// <summary>Gets the estimation method.</summary>
    public PredictiveCriterion Criterion { get; }
    /// <summary>Gets the sum of expected log predictive densities. Larger values favor the model.</summary>
    public double Elpd { get; }
    /// <summary>Gets the estimated standard error of total ELPD, or NaN for a single unit.</summary>
    public double StandardError { get; }
    /// <summary>Gets the effective number of parameters.</summary>
    public double EffectiveParameters { get; }
    /// <summary>Gets LOOIC or WAIC on the deviance scale. Smaller values favor the model.</summary>
    public double InformationCriterion => -2 * Elpd;
    /// <summary>Gets the number of units with unreliable or potentially unstable estimates.</summary>
    public int WarningCount { get; }
    /// <summary>Gets the number of units scored by exact refits instead of importance sampling.</summary>
    public int ExactRefitCount { get; }
    /// <summary>Gets scores and diagnostics for individual observations or groups.</summary>
    public IReadOnlyList<PointwiseScore> Pointwise { get; }

    /// <summary>Returns a LOO score with selected estimates replaced by held-out log predictive densities.</summary>
    /// <param name="elpdByUnit">One finite log predictive density per refitted row number or group key.</param>
    /// <returns>A score with updated totals, standard error and diagnostics. The original score is unchanged.</returns>
    /// <remarks>
    /// Fit without the entire unit and take the log of its mean likelihood under that fit. RefitFlagged does this for warnings.
    /// The result keeps the full-data log mean likelihood for the effective parameter count. Replaced units have
    /// <see cref="PointwiseScore.IsExactRefit"/> set, no Pareto k and no importance sampling warning.
    /// </remarks>
    /// <exception cref="InvalidOperationException">This is a WAIC score.</exception>
    /// <exception cref="ArgumentException">A unit is unknown or a score is invalid.</exception>
    /// <exception cref="OverflowException">A total or effective parameter count overflows.</exception>
    public PredictiveScore WithExactRefits(IReadOnlyDictionary<int, double> elpdByUnit)
    {
        ArgumentNullException.ThrowIfNull(elpdByUnit);
        if (_logMeanLikelihood is null)
        {
            throw new InvalidOperationException("Only LOO scores can use held-out refits.");
        }

        if (elpdByUnit.Count == 0)
        {
            return this;
        }

        var remaining = new Dictionary<int, double>(elpdByUnit, SeededEqualityComparer<int>.Instance);
        var scores = Pointwise.ToArray();
        for (var i = 0; i < scores.Length; i++)
        {
            var unit = scores[i].Unit;
            if (remaining.Remove(unit, out var elpd))
            {
                if (!double.IsFinite(elpd) || (Target.Kind == LikelihoodKind.Probability && elpd > 0))
                {
                    throw new ArgumentException($"Invalid held-out log score for unit {unit}.", nameof(elpdByUnit));
                }

                scores[i] = new PointwiseScore(unit, elpd, _logMeanLikelihood[i] - elpd, null, false)
                {
                    IsExactRefit = true,
                };
            }
        }

        if (remaining.Count != 0)
        {
            throw new ArgumentException($"Unknown held-out unit {remaining.Keys.First()}.", nameof(elpdByUnit));
        }

        return new PredictiveScore(Target, Criterion, scores, _logMeanLikelihood);
    }

    internal static double Error(ReadOnlySpan<double> values) => values.Length < 2 ? double.NaN
        : Math.Sqrt(values.Length) * Stats.StandardDeviation<double>(values);

    internal static double Total(ReadOnlySpan<double> values)
    {
        // Model differences often have canceling terms. Accumulate their rounding errors too.
        var result = Stats.SumChecked<double, double>(values, SummationCompensation.KahanBabushkaNeumaier);
        return double.IsFinite(result) ? result : throw new OverflowException("The predictive score overflowed.");
    }
}
