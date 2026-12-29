// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Causal.Modeling;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

[assembly: InternalsVisibleTo("Axiotypic.Causal.Bayesian.Tests")]

namespace Axiotypic.Causal.Bayesian;

// A test can request cancellation at a known point in one call without racing a timer.
internal enum LogisticStep
{
    Sampled,
    SummarizingDifference,
    SummarizedDifference,
    ControlMean,
    TreatedMean,
}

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
    /// <param name="cancellationToken">Cancels sampling and the calculation of the posterior estimates.</param>
    /// <exception cref="ArgumentNullException">The comparison, prior or options are null.</exception>
    /// <exception cref="ArgumentException">The outcome is not Bernoulli, the prior does not fit the design or the settings are invalid.</exception>
    /// <exception cref="InvalidOperationException">The model cannot compile or sampling cannot start.</exception>
    /// <exception cref="OperationCanceledException">
    /// The caller canceled sampling or the posterior summary. The call returns no partial result.
    /// </exception>
    public static LogisticResult SampleLogistic(this OutcomeComparison comparison, RealDistribution prior,
        NutsOptions options, Expr? additionalPredictor = null, CancellationToken cancellationToken = default) =>
        SampleLogisticCore(comparison, prior, options, additionalPredictor, null, cancellationToken);

    internal static LogisticResult SampleLogisticCore(OutcomeComparison comparison, RealDistribution prior,
        NutsOptions options, Expr? additionalPredictor, Action<LogisticStep>? observe, CancellationToken cancellationToken)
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
        observe?.Invoke(LogisticStep.Sampled);
        cancellationToken.ThrowIfCancellationRequested();
        var summary = Summarize(comparison, posterior, observe, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new(comparison, posterior, summary);
    }

    private static IReadOnlyList<EffectRow> Summarize(OutcomeComparison comparison, Posterior posterior,
        Action<LogisticStep>? observe, CancellationToken cancellationToken)
    {
        string treated = comparison.TreatedLabel;
        string control = comparison.ControlLabel;
        string target = comparison.Plan.Target;
        observe?.Invoke(LogisticStep.SummarizingDifference);
        var difference = posterior["difference"].Summary(element: 0, level: 0.95, cancellationToken: cancellationToken);
        observe?.Invoke(LogisticStep.SummarizedDifference);

        cancellationToken.ThrowIfCancellationRequested();
        observe?.Invoke(LogisticStep.ControlMean);
        var controlMean = Stats.Mean<double>(posterior["control"].Draws());
        cancellationToken.ThrowIfCancellationRequested();
        observe?.Invoke(LogisticStep.TreatedMean);
        var treatedMean = Stats.Mean<double>(posterior["treated"].Draws());
        return [
            new(EffectMeasure.ControlProbability, controlMean, treated, control, target),
            new(EffectMeasure.TreatedProbability, treatedMean, treated, control, target),
            new(EffectMeasure.ProbabilityDifference, difference.Mean, treated, control, target,
                EffectInterval.Credible, difference.Lower, difference.Upper)
        ];
    }
}
