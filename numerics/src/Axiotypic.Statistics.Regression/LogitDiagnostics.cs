// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Predictions, association and residuals for a grouped or individual logistic regression.</summary>
/// <remarks>
/// A row represents all its trials for leverage and residuals. With little replication, especially one trial
/// per row, neither the residual deviance nor the sum of squared Pearson residuals has a reliable chi-squared
/// reference for goodness of fit. See sections 4.2 and 4.3 of
/// <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>.
/// </remarks>
public sealed class LogitDiagnostics
{
    private readonly BinomialFit _fit;
    private readonly double[] _minimum;
    private readonly double[] _maximum;

    /// <summary>Summarizes the training rows and retains the immutable fit for prediction.</summary>
    /// <exception cref="InvalidOperationException">The fit has no training data.</exception>
    public LogitDiagnostics(BinomialFit fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        _fit = fit;
        var spec = fit.Specification;
        var counts = (BinomialResponse)spec.Response;
        Association = new BinaryAssociation(counts, fit.FittedValues);
        _minimum = spec.Design.RowSpan(0).ToArray();
        _maximum = (double[])_minimum.Clone();
        var rows = ImmutableArray.CreateBuilder<LogitRow>(fit.ObservationCount);
        for (var i = 0; i < fit.ObservationCount; i++)
        {
            var x = spec.Design.RowSpan(i);
            for (var j = 0; j < x.Length; j++)
            {
                _minimum[j] = Math.Min(_minimum[j], x[j]);
                _maximum[j] = Math.Max(_maximum[j], x[j]);
            }

            var scale = CaseDeletion.ResidualScale(fit, i);
            var p = fit.FittedValues[i];
            var expected = RegressionSpec.ExpectedSuccesses(p, fit.Predictors[i] + spec.OffsetAt(i), counts.Trials[i]);
            rows.Add(new LogitRow(p, expected, fit.Leverage[i],
                scale > 0 ? fit.PearsonResiduals[i] / scale : null,
                scale > 0 ? fit.DevianceResiduals[i] / scale : null));
        }

        Rows = rows.MoveToImmutable();
    }

    /// <summary>Gets the training diagnostics in the original row order.</summary>
    public ImmutableArray<LogitRow> Rows { get; }

    /// <summary>Gets the association of observed outcomes with predictions, counting trials individually.</summary>
    public BinaryAssociation Association { get; }

    /// <summary>Predicts probabilities and expected counts, checking the ranges of the encoded training columns.</summary>
    /// <param name="rows">New rows encoded with the fitted schema.</param>
    /// <param name="trials">One positive count per row. An empty span gives one trial each.</param>
    /// <param name="offset">Offsets of the same kind as in the fit, if any.</param>
    /// <returns>Predictions in input order. A missing value gives NaN for probability and expectation.</returns>
    /// <exception cref="ArgumentException">The schema, offsets or number of trial counts does not match.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A trial count is not positive.</exception>
    /// <exception cref="OverflowException">A linear predictor overflows.</exception>
    public ImmutableArray<LogitPrediction> Predict(DesignMatrix rows, ReadOnlySpan<int> trials = default, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (!trials.IsEmpty && trials.Length != rows.RowCount)
        {
            throw new ArgumentException("Supply one trial count per row.", nameof(trials));
        }

        // A probability can round to zero while the expected count is still representable.
        var logOdds = _fit.Specification.LinearPredictor(rows, _fit.Coefficients, offset);
        var results = ImmutableArray.CreateBuilder<LogitPrediction>(rows.RowCount);
        for (var i = 0; i < rows.RowCount; i++)
        {
            var n = trials.IsEmpty ? 1 : trials[i];
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(n, nameof(trials));
            var outside = false;
            for (var j = 0; j < rows.ColumnCount; j++)
            {
                outside |= rows[i, j] < _minimum[j] || rows[i, j] > _maximum[j];
            }

            var p = RegressionSpec.Mean(Link.Logit, logOdds[i]);
            results.Add(new LogitPrediction(p, RegressionSpec.ExpectedSuccesses(p, logOdds[i], n), outside));
        }

        return results.MoveToImmutable();
    }
}
