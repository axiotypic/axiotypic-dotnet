// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The effect of deleting one entire design row, including all its trials.</summary>
/// <remarks>
/// Changes are the estimate after deletion minus the original estimate. The one-step calculation updates
/// the coefficients once by Fisher scoring, starting at the original maximum. It can give finite estimates
/// even when a refit detects separation. See section 4.3 of
/// <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>.
/// </remarks>
public sealed class CaseDeletion
{
    private CaseDeletion(int row, bool oneStep, FitStatus status) =>
        (Row, IsOneStep, Status) = (row, oneStep, status);

    private CaseDeletion(BinomialFit fit, int row, bool oneStep, CoefficientVector coefficients)
        : this(row, oneStep, FitStatus.Success)
    {
        Coefficients = coefficients;
        var changes = coefficients.AsReadOnlySpan().ToArray();
        for (var j = 0; j < changes.Length; j++)
        {
            changes[j] -= fit.Coefficients[j];
        }

        CoefficientChanges = [.. changes];
        var probabilities = fit.Specification.PredictMean(coefficients);
        for (var i = 0; i < probabilities.Length; i++)
        {
            probabilities[i] -= fit.FittedValues[i];
        }

        ProbabilityChanges = [.. probabilities];
    }

    /// <summary>Gets the zero-based position of the deleted row.</summary>
    public int Row { get; }

    /// <summary>Gets whether the estimates come from a single step.</summary>
    public bool IsOneStep { get; }

    /// <summary>Gets the outcome. Unit leverage gives no one-step estimate and reports a rank deficiency.</summary>
    public FitStatus Status { get; }

    /// <summary>Gets the estimates after deletion, bound to the original schema, or null on failure.</summary>
    public CoefficientVector? Coefficients { get; }

    /// <summary>Gets changes in schema order, or an empty array on failure.</summary>
    public ImmutableArray<double> CoefficientChanges { get; } = [];

    /// <summary>Gets changes in predicted probabilities at all original rows, including the omitted one, or an empty
    /// array on failure.</summary>
    public ImmutableArray<double> ProbabilityChanges { get; } = [];

    /// <summary>Approximates deletion with one scoring step, holding the information weights fixed.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The row index is outside the fit.</exception>
    /// <exception cref="InvalidOperationException">The fit has no training data.</exception>
    /// <exception cref="OverflowException">A linear predictor overflows.</exception>
    public static CaseDeletion OneStep(BinomialFit fit, int row)
    {
        Validate(fit, row);
        var remaining = LogitDiagnostics.Remaining(fit, row);
        if (remaining == 0)
        {
            return new(row, true, FitStatus.RankDeficient);
        }

        // The deleted score is −xᵀ(y − np). Removing the row from the information divides the step
        // by 1 − h (Sherman–Morrison). Use the factor B of the covariance to compute B (x B)ᵀ.
        var p = fit.Rank;
        var projected = new double[p];
        var factor = fit.State.Factor;
        new CoefficientFactor(fit.Coefficients, factor).GetRow(fit.Specification.Design.RowSpan(row), projected);
        var multiplier = -fit.Rows[row].Score / remaining;
        var values = new double[p];
        for (var j = 0; j < p; j++)
        {
            var direction = PinnedPrimitives.Dot(factor.Span.Slice(j * p, p), projected);
            values[j] = Math.FusedMultiplyAdd(multiplier, direction, fit.Coefficients[j]);
            if (!double.IsFinite(values[j]))
            {
                return new(row, true, FitStatus.NotConverged);
            }
        }

        return new(fit, row, true, fit.Schema.BindCoefficients(values));
    }

    /// <summary>Fits again without the row, keeping the original levels, transformations and offsets.</summary>
    /// <param name="fit">Original fit with its training data.</param>
    /// <param name="row">Zero-based row index.</param>
    /// <param name="options">Solver settings. Null reuses recorded settings if available, otherwise the defaults.</param>
    /// <param name="cancellationToken">Stops the refit.</param>
    /// <exception cref="ArgumentOutOfRangeException">The row or a solver option is outside its range.</exception>
    /// <exception cref="InvalidOperationException">The fit has no training data.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    /// <exception cref="OverflowException">A coefficient or linear predictor overflows.</exception>
    public static CaseDeletion Refit(BinomialFit fit, int row, CountFitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Validate(fit, row);
        cancellationToken.ThrowIfCancellationRequested();
        options ??= fit.Record?.Count ?? new();
        options.Validate();
        if (fit.ObservationCount == 1)
        {
            return new(row, false, FitStatus.RankDeficient);
        }

        var indices = new int[fit.ObservationCount - 1];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = i < row ? i : i + 1;
        }

        var reduced = fit.Specification.SelectRows(indices);
        var result = GeneralizedLinearModel.FitBinomial(reduced, options, cancellationToken).Result;
        return result.Value is BinomialFit refit
            ? new(fit, row, false, refit.Coefficients)
            : new(row, false, result.Status);
    }

    private static void Validate(BinomialFit fit, int row)
    {
        ArgumentNullException.ThrowIfNull(fit);
        fit.RequireTrainingData();
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, fit.ObservationCount);
    }
}
