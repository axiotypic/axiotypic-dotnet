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
        var p = fit.Rank;
        var factor = fit.State.Factor;
        var refactor = NearUnitLeverage(fit, row);
        if (refactor)
        {
            var retained = RetainedFactor(fit, row);
            if (retained.Value is not double[] root)
            {
                return new(row, true, retained.Status);
            }

            factor = root;
        }

        var direction = ProjectedScore(fit, row, factor.Span);
        if (!refactor)
        {
            // B Bᵀ is the full inverse information. For u = √w x B, the deletion replaces the
            // identity between B and Bᵀ by I + uᵀu / (1 − h) (Sherman–Morrison).
            var u = WeightedRow(fit, row, factor);
            var multiplier = PinnedPrimitives.Dot<double>(u, direction) / (1 - fit.Leverage[row]);
            for (var j = 0; j < p; j++)
            {
                direction[j] = Math.FusedMultiplyAdd(multiplier, u[j], direction[j]);
            }
        }

        var values = new double[p];
        for (var j = 0; j < p; j++)
        {
            values[j] = fit.Coefficients[j] + PinnedPrimitives.Dot(factor.Span.Slice(j * p, p), direction);
            if (!double.IsFinite(values[j]))
            {
                return new(row, true, FitStatus.NotConverged);
            }
        }

        return new(fit, row, true, fit.Schema.BindCoefficients(values));
    }

    // At a finite stopping tolerance the full score need not vanish. Form the retained score S
    // directly, carrying the low parts through BᵀS because both sums can lose digits.
    private static double[] ProjectedScore(BinomialFit fit, int omitted, ReadOnlySpan<double> factor)
    {
        var p = fit.Rank;
        var design = fit.Specification.Design;
        var direction = new DoublePair[p];
        for (var j = 0; j < p; j++)
        {
            // A predictor times a count can overflow. As in CountSolver, divide the column by a
            // power of two and transfer that power to the corresponding row of B.
            var largest = 0.0;
            for (var i = 0; i < fit.ObservationCount; i++)
            {
                if (i != omitted)
                {
                    largest = Math.Max(largest, Math.Abs(design[i, j]));
                }
            }

            if (largest == 0)
            {
                continue;
            }

            var unit = Math.ScaleB(1, Math.ILogB(largest));
            var score = default(DoublePair);
            for (var i = 0; i < fit.ObservationCount; i++)
            {
                if (i != omitted)
                {
                    score += design[i, j] / unit * new DoublePair(fit.Rows[i].Score);
                }
            }

            for (var k = 0; k < p; k++)
            {
                direction[k] += factor[j * p + k] * unit * score;
            }
        }

        return Array.ConvertAll(direction, static value => value.High);
    }

    // Below √ε, subtracting the leverage from one loses at least half the significant digits.
    private static bool NearUnitLeverage(BinomialFit fit, int row) =>
        fit.ObservationCount == fit.Rank || 1 - fit.Leverage[row] <= Math.Sqrt(DoubleConstants.MachineEpsilon);

    internal static double ResidualScale(BinomialFit fit, int row)
    {
        if (!NearUnitLeverage(fit, row))
        {
            return Math.Sqrt(1 - fit.Leverage[row]);
        }

        // Adding the omitted row back to the retained information gives h = t² / (1 + t²),
        // where t is the length of its weighted row in the retained covariance factor.
        if (RetainedFactor(fit, row).Value is not double[] factor)
        {
            return 0;
        }

        // A component of x B can overflow before weighting, and even t can exceed double.MaxValue
        // while the reciprocal is representable. Keep the exponents through the final division.
        var x = fit.Specification.Design.RowSpan(row);
        var weight = fit.Rows[row].RootWeight;
        var column = new double[fit.Rank];
        var one = new Scaled(1, 0);
        var denominator = new ScaledNorm();
        denominator.Add(one);
        for (var j = 0; j < column.Length; j++)
        {
            for (var i = 0; i < column.Length; i++)
            {
                column[i] = factor[i * column.Length + j];
            }

            var dot = SpectralProduct.Dot(x, column).Normalize();
            denominator.Add(new Scaled(weight * dot.Value, dot.Exponent));
        }

        return one.Ratio(denominator.Length);
    }

    private static double[] WeightedRow(BinomialFit fit, int row, ReadOnlyMemory<double> factor)
    {
        var u = new double[fit.Rank];
        new CoefficientFactor(fit.Coefficients, factor).GetRow(fit.Specification.Design.RowSpan(row), u);
        PinnedPrimitives.Multiply<double>(u, fit.Rows[row].RootWeight, u);
        return u;
    }

    private static FitResult<double[]> RetainedFactor(BinomialFit fit, int row)
    {
        if (fit.ObservationCount == fit.Rank || fit.HasSingletonColumn(row))
        {
            return new RankDeficient();
        }

        var indices = RetainedIndices(fit, row);
        var roots = new double[indices.Length];
        for (var i = 0; i < indices.Length; i++)
        {
            roots[i] = fit.Rows[indices[i]].RootWeight;
        }

        return CountSolver.InformationFactor(fit.Specification.SelectRows(indices), roots);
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

        var reduced = fit.Specification.SelectRows(RetainedIndices(fit, row));
        var result = GeneralizedLinearModel.FitBinomial(reduced, options, cancellationToken).Result;
        return result.Value is BinomialFit refit
            ? new(fit, row, false, refit.Coefficients)
            : new(row, false, result.Status);
    }

    private static int[] RetainedIndices(BinomialFit fit, int row)
    {
        var indices = new int[fit.ObservationCount - 1];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = i < row ? i : i + 1;
        }

        return indices;
    }

    private static void Validate(BinomialFit fit, int row)
    {
        ArgumentNullException.ThrowIfNull(fit);
        fit.RequireTrainingData();
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, fit.ObservationCount);
    }
}
