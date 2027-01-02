// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class PointwiseLogLikelihood
{
    /// <summary>Checks calibration by placing each observation in its own leave-one-out predictive distribution.</summary>
    /// <param name="predictions">One simulated response per [chain, draw, observation], in likelihood order.</param>
    /// <param name="uniforms">
    /// For probabilities, one independent uniform draw in [0, 1] per observation. For densities, leave empty.
    /// </param>
    /// <param name="cancellationToken">Cancels the calculation between observations.</param>
    /// <returns>Read-only results in row order. Neither input is retained.</returns>
    /// <remarks>
    /// Uses the same smoothed importance ratios and warnings as <see cref="Loo"/>. For a density, the value is the
    /// weighted fraction of predictions at or below the observation. For a probability, it is the fraction strictly
    /// below plus the supplied uniform draw times the fraction tied, randomizing within the step of the distribution.
    /// Draws with equal likelihoods have equal weights after smoothing.
    /// For a reported count range, all predictions between the inclusive limits count as ties.
    /// See <see href="https://doi.org/10.1080/10618600.1996.10474708">Dunn and Smyth (1996)</see>, section 3, for counts, and
    /// <see href="https://arxiv.org/abs/2603.02928">Tesso and Vehtari (2026)</see>, section 2.4, for the use of left-out data.
    /// A row without trials can only have a count of 0, so its value is the supplied uniform draw. It never has a warning, and
    /// <see cref="LooPitValue.HasNoTrials"/> marks it, so that <c>CheckCalibration</c> leaves it out.
    /// Supply simulated responses, not conditional means. Exact refit scores do not change the predictions or weights.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The likelihood lacks a single measured value per unit or has fewer than two draws.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The shape is wrong, a prediction is nonfinite, a prediction for a row without trials is not 0 or the uniforms are invalid.
    /// </exception>
    public IReadOnlyList<LooPitValue> LooPit(ReadOnlyTensorSpan<double> predictions, ReadOnlySpan<double> uniforms = default,
        CancellationToken cancellationToken = default)
    {
        var size = ScoringSize(cancellationToken);
        if (_target.Data is not { } observations)
        {
            throw new InvalidOperationException("TrainingDataRequired. A saved likelihood omits the observed responses.");
        }

        if (IsGrouped || _target.Ranges is not null || observations.Length != Units.Count)
        {
            throw new InvalidOperationException("LOO-PIT requires one scalar observation per unit.");
        }

        CalibrationReport.RequireMeasurements(observations);
        if (!predictions.Lengths.SequenceEqual([Source.Chains, Source.Draws, Units.Count]))
        {
            throw new ArgumentException("Supply one prediction per [chain, draw, observation].", nameof(predictions));
        }

        if (uniforms.Length != (Kind == LikelihoodKind.Probability ? Units.Count : 0))
        {
            throw new ArgumentException("Supply one uniform per discrete observation and none for densities.", nameof(uniforms));
        }

        var threshold = ParetoLeaveOneOut.Threshold(size);
        var result = new LooPitValue[Units.Count];
        var withoutTrials = FindUnitsWithoutTrials();
        var column = new double[size];
        var scratch = new double[size];
        for (var i = 0; i < Units.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tie = uniforms.IsEmpty ? 1 : uniforms[i];
            if (!(tie >= 0 && tie <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(uniforms), $"Expected a value in [0, 1] at row {i}.");
            }

            var hasNoTrials = withoutTrials is not null && withoutTrials[i];
            PrepareColumn(i, column, scratch);
            var efficiency = RelativeEfficiency(scratch);
            var lower = observations[i];
            var upper = _target.UpperCounts?[i] ?? lower;
            var index = 0;
            for (var c = 0; c < Source.Chains; c++)
            {
                for (var d = 0; d < Source.Draws; d++)
                {
                    var prediction = predictions[c, d, i];
                    if (!double.IsFinite(prediction))
                    {
                        throw new ArgumentException($"Invalid prediction at chain {c}, draw {d}, row {i}.", nameof(predictions));
                    }

                    if (hasNoTrials && prediction != 0)
                    {
                        throw new ArgumentException($"Expected a prediction of 0 at chain {c}, draw {d}, row {i}, " +
                            "because the row has no trials. Check the order of the observations.", nameof(predictions));
                    }

                    scratch[index++] = prediction < lower ? 1 : prediction <= upper ? tie : 0;
                }
            }

            var (value, k) = WeightedFraction(column, scratch, efficiency);

            // Every prediction ties when there are no trials. Return the uniform itself, without the rounding of the average.
            result[i] = new LooPitValue(Units[i], hasNoTrials ? tie : value, k, !hasNoTrials && k >= threshold)
            {
                HasNoTrials = hasNoTrials,
            };
        }

        return Array.AsReadOnly(result);
    }

    private static (double Value, double ParetoK) WeightedFraction(Span<double> column, Span<double> indicators,
        double efficiency)
    {
        // Keep each prediction paired with its draw. FitTail scales the smoothed weights to the largest raw ratio.
        column.Sort(indicators);
        var (shape, tail) = ParetoLeaveOneOut.FitTail(column, efficiency);
        ParetoLeaveOneOut.AverageTies(column, tail);
        var selected = new CompensatedSum();
        var total = new CompensatedSum();
        for (var i = 0; i < column.Length; i++)
        {
            var weight = i < tail.Length ? tail[i] : Math.Exp(column[0] - column[i]);
            selected.Add(weight * indicators[i]);
            total.Add(weight);
        }

        return (Math.Min(1, selected.Value / total.Value), shape);
    }
}
