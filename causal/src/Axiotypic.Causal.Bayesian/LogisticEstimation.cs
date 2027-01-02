// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Causal.Modeling;
using Axiotypic.Numerics;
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
    /// Every returned result has posterior draws. Cancellation or a failure throws.
    /// To handle a rejected observation before sampling, use <see cref="OutcomeBinding.TryGetPlan"/>.
    /// </summary>
    /// <remarks>
    /// The fit uses only the predictors in the checked specification. To use another one, include it in the formula, then
    /// bind, check and compare again. <see cref="ModelCheck.WithUnverifiedInput"/> records a predictor that cannot be
    /// checked. It returns a separate report and does not change the comparison or the fit.
    /// </remarks>
    /// <param name="comparison">The two interventions and the checked outcome specification.</param>
    /// <param name="prior">The prior for the coefficients in training schema order, including any intercept.</param>
    /// <param name="options">The NUTS settings and seed.</param>
    /// <param name="cancellationToken">Cancels sampling and the calculation of the posterior estimates.</param>
    /// <returns>
    /// The comparison, its posterior draws and the estimates. The draws can have sampling warnings. Call
    /// <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/> on the posterior before you use them.
    /// </returns>
    /// <exception cref="ArgumentNullException">The comparison, prior or options are null.</exception>
    /// <exception cref="ArgumentException">The outcome is not Bernoulli, the prior does not fit the design or the settings are invalid.</exception>
    /// <exception cref="InvalidOperationException">The model cannot compile or sampling cannot start.</exception>
    /// <exception cref="OperationCanceledException">
    /// The caller canceled sampling or the posterior summary. The call returns no partial result. A token that is already
    /// canceled gives this exception even if the settings are invalid or the prior does not fit the design.
    /// </exception>
    public static LogisticResult SampleLogistic(this OutcomeComparison comparison, RealDistribution prior,
        NutsOptions options, CancellationToken cancellationToken = default) =>
        SampleLogisticCore(comparison, prior, options, null, cancellationToken);

    internal static LogisticResult SampleLogisticCore(OutcomeComparison comparison, RealDistribution prior,
        NutsOptions options, Action<LogisticStep>? observe, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(prior);
        ArgumentNullException.ThrowIfNull(options);
        var spec = comparison.Plan.Specification;
        if (spec.Response is not BinomialResponse)
        {
            throw new ArgumentException("Use a Bernoulli outcome for logistic regression.", nameof(comparison));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, prior);
        model.Observe("outcome", spec, beta);

        var controlLogit = spec.LinearPredictor(comparison.ControlRows, beta);
        var treatedLogit = spec.LinearPredictor(comparison.TreatedRows, beta);
        var control = spec.InverseLink(controlLogit);
        var treated = spec.InverseLink(treatedLogit);
        int count = comparison.TreatedRows.RowCount;
        model.Deterministic("control", Functions.Sum(control) / count);
        model.Deterministic("treated", Functions.Sum(treated) / count);
        // For logits a >= b, p(a) - p(b) = p(a) p(-b) (1 - exp(b - a)). Keep both tails
        // and use expm1 to retain close contrasts. One term is always zero and the other fixes the sign.
        var lower = Functions.Min(controlLogit, treatedLogit);
        var delta = LogitChange(comparison, beta, treatedLogit, controlLogit);
        var change = Functions.Expm1(Functions.Min(delta, 0)) - Functions.Expm1(Functions.Min(-delta, 0));
        var difference = Functions.Max(treated, control) * spec.InverseLink(-lower) * change;
        // The final cumulative sum keeps the rounding correction when strata have opposite effects.
        var total = Functions.CumulativeSum(difference)[count - 1];
        model.Deterministic("difference", total / count);

        var posterior = model.Sample(options, cancellationToken: cancellationToken);
        observe?.Invoke(LogisticStep.Sampled);
        cancellationToken.ThrowIfCancellationRequested();
        var summary = Summarize(comparison, posterior, observe, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new(comparison, posterior, summary);
    }

    private static Expr LogitChange(OutcomeComparison comparison, CoefficientExpr beta, Expr treated, Expr control)
    {
        var columns = comparison.TreatmentColumns;
        int rows = comparison.ContrastRowCount;
        var weights = new double[checked(rows * columns.Length)];
        int index = 0;
        for (int row = 0; row < rows; row++)
        {
            foreach (int column in columns)
            {
                double weight = comparison.TreatedRows[row, column] - comparison.ControlRows[row, column];
                if (!double.IsFinite(weight))
                {
                    // Opposite extreme design values can overflow before multiplication by a small coefficient.
                    return treated - control;
                }

                weights[index++] = weight;
            }
        }

        return Functions.Dot(new ReadOnlyTensorSpan<double>(weights, [rows, columns.Length]), beta.Values[columns]);
    }

    private static IReadOnlyList<EffectRow> Summarize(OutcomeComparison comparison, Posterior posterior,
        Action<LogisticStep>? observe, CancellationToken cancellationToken)
    {
        string treated = comparison.TreatedLabel;
        string control = comparison.ControlLabel;
        string target = comparison.Plan.Target;
        // NUTS draws have equal weights. Reuse one buffer and leave chain diagnostics to the posterior.
        observe?.Invoke(LogisticStep.SummarizingDifference);
        cancellationToken.ThrowIfCancellationRequested();
        var draws = new double[checked(posterior.Chains * posterior.Draws)];
        var differences = Load("difference");
        double difference = Mean(differences);
        cancellationToken.ThrowIfCancellationRequested();
        Span<double> limits = stackalloc double[2];
        Stats.Quantiles(differences, [0.025, 0.975], limits, QuantileMethod.Linear);
        observe?.Invoke(LogisticStep.SummarizedDifference);

        cancellationToken.ThrowIfCancellationRequested();
        observe?.Invoke(LogisticStep.ControlMean);
        double controlMean = Mean(Load("control"));
        cancellationToken.ThrowIfCancellationRequested();
        observe?.Invoke(LogisticStep.TreatedMean);
        double treatedMean = Mean(Load("treated"));
        return [
            new(EffectMeasure.ControlProbability, controlMean, treated, control, target),
            new(EffectMeasure.TreatedProbability, treatedMean, treated, control, target),
            new(EffectMeasure.ProbabilityDifference, difference, treated, control, target,
                EffectInterval.Credible, limits[0], limits[1])
        ];

        ReadOnlySpan<double> Load(string name)
        {
            cancellationToken.ThrowIfCancellationRequested();
            posterior[name].CopyDrawsTo(0, new TensorSpan<double>(draws, [posterior.Chains, posterior.Draws]));
            return draws;
        }

        static double Mean(ReadOnlySpan<double> values) =>
            Stats.SumChecked(values, SummationCompensation.KahanBabushkaNeumaier) / values.Length;
    }
}
