// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Modeling;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Bayesian;

/// <summary>Estimates a probability difference from joint posterior draws of a logistic regression.</summary>
public static class LogisticEstimation
{
    /// <summary>
    /// Samples the checked Bernoulli observation with a prior on its design coefficients.
    /// Each draw averages paired predictions over the same, equally weighted training rows.
    /// </summary>
    /// <param name="comparison">The two interventions and the checked outcome specification.</param>
    /// <param name="prior">The prior for the coefficients in training schema order, including any intercept.</param>
    /// <param name="options">The NUTS settings and seed.</param>
    /// <param name="additionalPredictor">
    /// An expression outside the checked specification. Supplying one gives an unverified result without sampling.
    /// </param>
    /// <param name="cancellationToken">Cancels sampling.</param>
    /// <exception cref="ArgumentNullException">The comparison, prior or options are null.</exception>
    /// <exception cref="ArgumentException">The outcome is not Bernoulli, the prior does not fit the design or the settings are invalid.</exception>
    /// <exception cref="InvalidOperationException">The model cannot compile or sampling cannot start.</exception>
    /// <exception cref="OperationCanceledException">Sampling was canceled.</exception>
    public static LogisticResult SampleLogistic(this OutcomeComparison comparison, RealDistribution prior,
        NutsOptions options, Expr? additionalPredictor = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(prior);
        ArgumentNullException.ThrowIfNull(options);
        var spec = comparison.Plan.Specification;
        if (spec.Response is not BinomialResponse)
        {
            throw new ArgumentException("Use a Bernoulli outcome for logistic regression.", nameof(comparison));
        }

        if (additionalPredictor is not null)
        {
            return new(comparison, comparison.Plan.Report.WithUnverifiedInput(nameof(additionalPredictor)));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, prior);
        model.Observe("outcome", spec, beta);

        var control = spec.PredictMean(comparison.ControlRows, beta);
        var treated = spec.PredictMean(comparison.TreatedRows, beta);
        int count = comparison.TreatedRows.RowCount;
        model.Deterministic("control", Functions.Sum(control) / count);
        model.Deterministic("treated", Functions.Sum(treated) / count);
        // Subtract within each row of each joint draw, before averaging over the target population.
        model.Deterministic("difference", Functions.Sum(treated - control) / count);

        var posterior = model.Sample(options, cancellationToken: cancellationToken);
        return new(comparison, posterior, Summarize(comparison, posterior));
    }

    private static IReadOnlyList<EffectRow> Summarize(OutcomeComparison comparison, Posterior posterior)
    {
        string treated = comparison.TreatedLabel;
        string control = comparison.ControlLabel;
        string target = comparison.Plan.Target;
        var difference = posterior["difference"].Summary(level: 0.95);
        return [
            new(EffectMeasure.ControlProbability, Stats.Mean<double>(posterior["control"].Draws()), treated, control, target),
            new(EffectMeasure.TreatedProbability, Stats.Mean<double>(posterior["treated"].Draws()), treated, control, target),
            new(EffectMeasure.ProbabilityDifference, difference.Mean, treated, control, target,
                EffectInterval.Credible, difference.Lower, difference.Upper)
        ];
    }
}
