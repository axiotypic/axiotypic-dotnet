// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Least-squares estimates and classical inference for independent Gaussian errors of common variance.</summary>
public sealed partial class GaussianFit : RegressionFit
{
    private readonly LeastSquaresResult? _solution;
    private readonly double[]? _restored;
    private readonly Lazy<RegressionRounding> _rounding;
    private readonly Lazy<RegressionRounding> _roundingLimit;

    internal GaussianFit(RegressionSpec spec, LeastSquaresResult solution) : base(spec, 0)
    {
        _solution = solution;
        State = GaussianState.From(solution);
        _rounding = new(MeasureRounding);
        _roundingLimit = new(LimitRounding);
        Coefficients = Schema.BindCoefficients(solution.Coefficients);
        if (spec.Offset is { } offset)
        {
            _restored = new double[ObservationCount];
            for (var i = 0; i < ObservationCount; i++)
            {
                _restored[i] = Restore(solution.FittedValues[i], offset, i);
            }
        }
    }

    internal GaussianFit(FitSummary summary, GaussianState state) : base(summary)
    {
        State = state;
        _rounding = new(MeasureRounding);
        _roundingLimit = new(LimitRounding);
        Coefficients = Schema.BindCoefficients(state.Coefficients.Span);
    }

    // The solution has one value for each training row. Only comparisons with another fit need it.
    internal LeastSquaresResult Solution => _solution ?? throw TrainingDataRequired;
    internal GaussianState State { get; }

    /// <summary>Whether residual degrees of freedom are available to estimate the variance.</summary>
    public bool HasResidualVariance => DegreesOfFreedom > 0;

    /// <summary>Gets the estimates bound to the original coefficient order.</summary>
    public override CoefficientVector Coefficients { get; }
    /// <summary>Gets the number of identifiable columns in the full-rank fit.</summary>
    public override int Rank => State.Coefficients.Length;
    /// <summary>Gets the fitted means including the known offsets.</summary>
    /// <exception cref="InvalidOperationException"><see cref="RegressionFit.HasTrainingRows"/> is false.</exception>
    public override ReadOnlySpan<double> FittedValues => _restored is null ? Solution.FittedValues : _restored;
    /// <summary>Gets the solver residuals before rounding the restored means.</summary>
    /// <exception cref="InvalidOperationException"><see cref="RegressionFit.HasTrainingRows"/> is false.</exception>
    public override ReadOnlySpan<double> Residuals => Solution.Residuals;
    /// <summary>Gets the sum of squared residuals, also the Gaussian residual deviance.</summary>
    public double ResidualSumOfSquares => State.ResidualSumOfSquares;
    /// <inheritdoc/>
    public override double Deviance => ResidualSumOfSquares;
    /// <summary>Gets the residual standard deviation before squaring, or NaN for a saturated model.</summary>
    public double ResidualStandardDeviation => State.ResidualStandardDeviation;
    /// <summary>Gets the unbiased estimate of the error variance, or NaN for a saturated model.</summary>
    public double ResidualVariance => State.ResidualVariance;

    internal double LogResidualNorm => State.LogResidualNorm;
    internal bool IsExact => double.IsNegativeInfinity(LogResidualNorm);

    /// <summary>Gets the coefficient covariance in schema order, all NaN for a saturated model.</summary>
    public override ReadOnlyTensorSpan<double> Covariance => new(State.Covariance.Span, [Rank, Rank]);

    /// <summary>Gets R² for the adjusted response, uncentered without an intercept. Undefined for constant data.</summary>
    public double RSquared => State.Slopes is { } slopes ? slopes.RSquared : IsExact ? double.NaN : 0;

    /// <summary>Gets the maximized Gaussian log likelihood, unbounded for a perfect fit.</summary>
    public override double LogLikelihood => State.LogLikelihood;

    /// <summary>Gets the joint test of all slopes against zero. Absent for exact fits or without slopes or residual degrees of freedom.</summary>
    /// <remarks>
    /// It can have a result for a fit that <see cref="WaldTest"/> refuses because of rounding. The statistic is then so large
    /// that the p-value is negligible or nearly right. The statistic itself can be too small.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Rounding could change the p-value.</exception>
    public FTestResult? OverallTest
    {
        get
        {
            if (State.Slopes is not { } slopes || !HasResidualVariance || IsExact)
            {
                return null;
            }

            var test = FTest(slopes.FStatistic, slopes.Predictor.Slopes.Length);
            return IsReliable(test, _roundingLimit.Value) || IsReliable(test, _rounding.Value) ? test
                : throw new InvalidOperationException(LostGaussianDigits);
        }
    }

    /// <summary>Predicts new means using the training schema. Supply fresh offsets for an offset model.</summary>
    public override double[] PredictMean(DesignMatrix rows, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        RegressionSpec.ValidateRows(Schema, Summary.IsLogExposure, rows, offset);
        if (State.Slopes?.Predictor is not { } model)
        {
            return RegressionSpec.PredictMean(rows, Coefficients, Summary.Link, offset);
        }

        var means = new double[rows.RowCount];
        for (var i = 0; i < means.Length; i++)
        {
            var row = rows.RowSpan(i);
            means[i] = row.Contains(double.NaN) ? double.NaN
                : Restore(model.Predict(model.HasIntercept ? row[1..] : row), offset, i);
        }

        return means;
    }

    private static double Restore(double fitted, Offset? offset, int row)
    {
        var mean = offset is null ? fitted : fitted + offset.Values[row];
        if (!double.IsFinite(mean) && !(offset is not null && double.IsNaN(offset.Values[row])))
        {
            throw new OverflowException($"The fitted mean overflowed at row {row}.");
        }

        return mean;
    }
}
