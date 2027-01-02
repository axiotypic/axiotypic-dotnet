// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class PointwiseLogLikelihood
{
    /// <summary>Estimates leave-one-unit-out predictive accuracy with Pareto-smoothed importance sampling.</summary>
    /// <remarks>
    /// Leave-one-out (LOO) asks how well a fit without one unit would predict that unit. Instead of fitting
    /// again for every unit, Pareto-smoothed importance sampling (PSIS) reweights the full fit's draws.
    /// Before smoothing, a draw's weight is proportional to the reciprocal of the omitted unit's likelihood.
    /// <para>
    /// A few very large weights can dominate the estimate. Pareto k describes the upper tail of the weights.
    /// Check <see cref="PredictiveScore.WarningCount"/> and consider refitting without each flagged unit.
    /// See Vehtari et al. (2024), https://jmlr.org/papers/v25/19-556.html.
    /// Check each Pareto k. If the tail cannot be fitted, k is positive infinity and the estimate is not smoothed.
    /// Constant likelihoods need no smoothing and have k equal to negative infinity.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">There are fewer than two draws.</exception>
    public PredictiveScore Loo(CancellationToken cancellationToken = default)
        => Score(PredictiveCriterion.PsisLoo, cancellationToken);

    /// <summary>Estimates predictive accuracy using the widely applicable information criterion (WAIC).</summary>
    /// <remarks>
    /// For each unit, first average its likelihood across draws and take the logarithm. Then subtract the sample
    /// variance of its log likelihood across draws. This penalty adjusts for using the same data to fit and score
    /// the model. A penalty above 0.4 raises a warning for that unit. The sum of the adjusted contributions gives
    /// <see cref="PredictiveScore.Elpd"/>. See Vehtari, Gelman and Gabry (2017), https://doi.org/10.1007/s11222-016-9696-4.
    /// </remarks>
    /// <exception cref="InvalidOperationException">There are fewer than two draws.</exception>
    public PredictiveScore Waic(CancellationToken cancellationToken = default)
        => Score(PredictiveCriterion.Waic, cancellationToken);

    private PredictiveScore Score(PredictiveCriterion criterion, CancellationToken cancellationToken)
    {
        var size = ScoringSize(cancellationToken);
        var threshold = ParetoLeaveOneOut.Threshold(size);
        var scores = new PointwiseScore[Units.Count];
        var logMeans = criterion == PredictiveCriterion.PsisLoo ? new double[Units.Count] : null;
        var column = new double[size];
        var likelihood = new double[size];
        var withoutTrials = FindUnitsWithoutTrials();
        for (var i = 0; i < Units.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // A unit without trials has nothing to estimate. Supplied or rounded terms can still vary between draws.
            var canWarn = withoutTrials is null || !withoutTrials[i];
            var lppd = Bound(PrepareColumn(i, column, likelihood));
            if (logMeans is null)
            {
                var penalty = Stats.Variance<double>(column);
                scores[i] = new(Units[i], lppd - penalty, penalty, null, canWarn && penalty > 0.4);
            }
            else
            {
                logMeans[i] = lppd;
                var (elpd, k) = ParetoLeaveOneOut.Estimate(column, RelativeEfficiency(likelihood));
                elpd = Bound(elpd);
                scores[i] = new(Units[i], elpd, lppd - elpd, k, canWarn && k >= threshold);
            }
        }

        return new PredictiveScore(_target with { FitId = Source.FitId }, criterion, scores, logMeans);

        // Rounding can put a probability of one just above one, and a group adds the excess of its rows. The score of a
        // refit has the same bound.
        double Bound(double value) => Kind == LikelihoodKind.Probability ? Math.Min(value, 0) : value;
    }

    private int ScoringSize(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var size = Source.Chains * Source.Draws;
        return size >= 2 ? size : throw new InvalidOperationException("Predictive scoring requires at least two draws.");
    }

    private double PrepareColumn(int unit, Span<double> column, Span<double> likelihood)
    {
        for (var d = 0; d < column.Length; d++)
        {
            column[d] = _values[d * Units.Count + unit];
        }

        return LogMeanExp(column, likelihood);
    }

    // The scratch space for relative efficiency can reuse the input when only the log mean is needed.
    internal static double LogMeanExp(ReadOnlySpan<double> column, Span<double> likelihood)
    {
        var largest = TensorPrimitives.Max(column);
        // Subtracting one from each likelihood preserves its relative efficiency, even when the
        // uncentered values would all round to one. A constant column already has an exact log mean.
        if (Math.Abs(largest) <= CenteredLikelihood.Limit)
        {
            var smallest = TensorPrimitives.Min(column);
            if (smallest >= -CenteredLikelihood.Limit && smallest != largest)
            {
                var mean = new CenteredLikelihood();
                for (var d = 0; d < column.Length; d++)
                {
                    likelihood[d] = mean.Add(column[d]);
                }

                return mean.LogMean;
            }
        }

        // Scale by the largest likelihood so that no exponential overflows.
        PinnedPrimitives.Subtract(column, largest, likelihood);
        ExponentialKernels.Exp(likelihood, likelihood);
        return largest + Math.Log(PinnedPrimitives.Sum(likelihood) / column.Length);
    }

    // Relative efficiency is that of the likelihood, before sorting the column.
    private double RelativeEfficiency(double[] likelihood)
    {
        var ess = ChainDiagnostics.MeanEffectiveSampleSize(
            new ReadOnlyTensorSpan<double>(likelihood, [Source.Chains, Source.Draws]));
        return double.IsFinite(ess) && ess > 0 ? ess / likelihood.Length : 1;
    }
}
