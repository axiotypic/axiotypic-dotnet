// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>A linear model fitted by generalized least squares, with coefficients in the original schema.</summary>
public sealed class GlsFit
{
    private readonly double[] _means;
    private readonly double[] _residuals;
    private readonly double[] _whitened;
    private readonly Scaled _dispersion;
    private readonly double[] _factor;
    private readonly double[] _covariance;

    internal GlsFit(RegressionSpec spec, ObservationCovariance covariance, CovarianceScale scale, LinearSolution solution,
        DoublePair center)
    {
        (Specification, ObservationCovariance, Scale) = (spec, covariance, scale);
        var coefficients = new double[Rank];
        for (var j = 0; j < Rank; j++)
            coefficients[j] = Math.ScaleB(solution.Coefficients[j].High, -solution.ColumnExponents[j]);
        if (center != default)
            coefficients[0] = (center + solution.Coefficients[0].Scale(-solution.ColumnExponents[0])).High;
        if (!TensorPrimitives.IsFiniteAll<double>(coefficients))
            throw new OverflowException("A coefficient overflowed.");
        Coefficients = spec.Design.Schema.BindCoefficients(coefficients);

        // Restore the original predictor and residual together, before rounding the coefficients to doubles.
        var response = ((GaussianResponse)spec.Response).Values;
        _means = new double[response.Length];
        _residuals = new double[response.Length];
        for (var i = 0; i < response.Length; i++)
        {
            var mean = new DoublePair(spec.OffsetAt(i)) + center;
            for (var j = 0; j < Rank; j++)
                mean += Math.ScaleB(spec.Design[i, j], -solution.ColumnExponents[j]) * solution.Coefficients[j];
            _means[i] = mean.High;
            _residuals[i] = (new DoublePair(response[i]) - mean).High;
        }

        _whitened = new double[response.Length];
        covariance.Factor.SolveLower(_residuals, _whitened);
        SumOfSquares = PinnedPrimitives.SumOfSquares<double>(_whitened);
        if (!double.IsFinite(SumOfSquares) || !TensorPrimitives.IsFiniteAll<double>(_means))
            throw new OverflowException("A fitted value or the sum of squares overflowed.");

        _dispersion = GetDispersion();
        _factor = new double[solution.Factor.Length];
        var multiplier = Math.Sqrt(_dispersion.Value);
        for (var i = 0; i < _factor.Length; i++)
            _factor[i] = Math.ScaleB(multiplier * solution.Factor[i], _dispersion.Exponent / 2 - solution.ColumnExponents[i / Rank]);

        _covariance = CoefficientFactor.GetCovariance(_factor, Rank);
        if (!double.IsNaN(Dispersion) && !TensorPrimitives.IsFiniteAll<double>(_covariance))
            throw new OverflowException("A coefficient variance overflowed.");
    }

    private Scaled GetDispersion()
    {
        if (Scale == CovarianceScale.Known)
            return new Scaled(1, 0);
        if (DegreesOfFreedom == 0)
            return new Scaled(double.NaN, 0);

        var variance = SumOfSquares / DegreesOfFreedom;
        if (double.IsNormal(variance))
            return new Scaled(variance, 0);

        // A large common scale in the supplied covariance cancels in both covariance calculations.
        // Squaring the whitened residuals can lose that scale, so keep its power of two apart.
        var norm = ScaledNorm.Measure(_whitened);
        return new Scaled(norm.Value * norm.Value / DegreesOfFreedom, 2 * norm.Exponent);
    }

    /// <summary>Gets the original model, with the untransformed rows and offset.</summary>
    public RegressionSpec Specification { get; }

    /// <summary>Gets the supplied covariance and row order.</summary>
    public ObservationCovariance ObservationCovariance { get; }

    /// <summary>Gets the convention for the covariance multiplier.</summary>
    public CovarianceScale Scale { get; }

    /// <summary>Gets the number of independent design columns.</summary>
    public int Rank => Specification.Design.ColumnCount;

    /// <summary>Gets the number of observations less the rank.</summary>
    public int DegreesOfFreedom => Specification.Design.RowCount - Rank;

    /// <summary>Gets the coefficient estimates in design order.</summary>
    public CoefficientVector Coefficients { get; }

    /// <summary>Gets the means in observation order, with any offset.</summary>
    public ReadOnlySpan<double> FittedValues => _means;

    /// <summary>Gets each observation less its fitted mean, in the original units.</summary>
    public ReadOnlySpan<double> Residuals => _residuals;

    /// <summary>Gets the residuals after solving with the lower Cholesky factor of the supplied covariance.</summary>
    public ReadOnlySpan<double> WhitenedResiduals => _whitened;

    /// <summary>Gets the sum of squares of the whitened residuals.</summary>
    public double SumOfSquares { get; }

    /// <summary>Gets one for known covariance, otherwise the sum of squares per residual degree of freedom,
    /// or NaN if none remain.</summary>
    /// <remarks>A small multiplier can round to zero here. The covariance calculations retain its scale.</remarks>
    public double Dispersion => _dispersion.Restore();

    /// <summary>Gets the coefficient covariance including dispersion, all NaN when dispersion cannot be estimated.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance, [Rank, Rank]);

    /// <summary>Gets a square matrix B such that BBᵀ is the coefficient covariance. Its columns have no fixed order
    /// or sign. It is all NaN when dispersion cannot be estimated.</summary>
    public ReadOnlyTensorSpan<double> CovarianceFactor => new(_factor, [Rank, Rank]);

    /// <summary>Gets the covariance of the estimated means for complete rows in the training schema.</summary>
    /// <remarks>The caller owns the returned matrix. A known offset contributes no uncertainty.</remarks>
    /// <exception cref="ArgumentException">The rows have a different schema or missing values.</exception>
    /// <exception cref="InvalidOperationException">The fit has no dispersion estimate.</exception>
    /// <exception cref="OverflowException">The result exceeds the range of a double or the matrix is too large.</exception>
    public NumericMatrix<double> MeanCovariance(DesignMatrix rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Schema != Specification.Design.Schema || rows.Missing.Count != 0)
            throw new ArgumentException("Expected complete rows in the training schema.", nameof(rows));
        if (double.IsNaN(Dispersion))
            throw new InvalidOperationException("There are no residual degrees of freedom to estimate the scale.");

        var n = rows.RowCount;
        var directions = new double[checked(n * Rank)];
        var factor = new CoefficientFactor(Coefficients, _factor);
        for (var i = 0; i < n; i++)
            factor.GetRow(rows.RowSpan(i), directions.AsSpan(i * Rank, Rank));
        var result = CoefficientFactor.GetCovariance(directions, n);
        if (!TensorPrimitives.IsFiniteAll<double>(result))
            throw new OverflowException("A fitted variance overflowed.");
        return new NumericMatrix<double>(result, n, n);
    }

    /// <summary>Gets the error covariance for predictions of new observations independent of the training observations.</summary>
    /// <param name="rows">Complete rows in the training schema.</param>
    /// <param name="rowIds">The new identifiers in design order.</param>
    /// <param name="covariance">The error covariance of the new observations before applying the fit's dispersion.</param>
    /// <returns>A new matrix of mean covariance plus the scaled error covariance.</returns>
    /// <exception cref="ArgumentException">The rows have another schema, missing values or different identifiers.</exception>
    /// <exception cref="InvalidOperationException">The fit has no dispersion estimate.</exception>
    /// <exception cref="OverflowException">The result exceeds the range of a double or the matrix is too large.</exception>
    public NumericMatrix<double> PredictiveCovariance(DesignMatrix rows, ReadOnlySpan<int> rowIds, ObservationCovariance covariance)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(covariance);
        covariance.CheckRows(rowIds, rows.RowCount);
        var result = MeanCovariance(rows);
        for (var i = 0; i < rows.RowCount; i++)
        {
            for (var j = 0; j < rows.RowCount; j++)
            {
                result[i, j] = AddErrorCovariance(result[i, j], covariance.Matrix[i, j]);
                if (!double.IsFinite(result[i, j]))
                    throw new OverflowException("A prediction variance overflowed.");
            }
        }

        return result;
    }

    private double AddErrorCovariance(double mean, double error)
    {
        if (_dispersion.Exponent == 0)
            return Math.FusedMultiplyAdd(_dispersion.Value, error, mean);

        // The entry can be near the largest double. Combine the exponents before restoring the product.
        var entry = new Scaled(error, _dispersion.Exponent).Normalize();
        return mean + Math.ScaleB(_dispersion.Value * entry.Value, entry.Exponent);
    }
}
