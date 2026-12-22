// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modelling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Least-squares estimates and classical inference for independent Gaussian errors of common variance.</summary>
/// <remarks>Only status, specification, schema, observation count and availability are valid after a failed fit.</remarks>
public sealed partial class GaussianFit : RegressionFit
{
    private readonly LeastSquaresResult? _solution;
    private readonly CoefficientVector? _coefficients;
    private readonly double[]? _restored;
    private readonly double[]? _constantCovariance;

    internal GaussianFit(RegressionSpec spec, FitStatus status) : base(spec, status, 0) { }

    internal GaussianFit(RegressionSpec spec, LeastSquaresResult solution) : this(spec, FitStatus.Success)
    {
        _solution = solution;
        _coefficients = Schema.BindCoefficients(solution.Coefficients);
        if (solution is not MultipleLinearRegressionResult)
        {
            var error = InterceptStandardError;
            _constantCovariance = [error * error];
        }

        if (spec.Offset is { } offset)
        {
            _restored = new double[ObservationCount];
            for (var i = 0; i < ObservationCount; i++)
            {
                _restored[i] = Restore(solution.FittedValues[i], offset, i);
            }
        }
    }

    internal LeastSquaresResult Solution => _solution ?? throw Unavailable();

    /// <summary>Whether residual degrees of freedom are available to estimate the variance.</summary>
    public bool HasResidualVariance => Status == FitStatus.Success && DegreesOfFreedom > 0;

    /// <summary>Gets the estimates bound to the original coefficient order.</summary>
    public override CoefficientVector Coefficients => _coefficients ?? throw Unavailable();
    /// <summary>Gets the number of identifiable columns in the full-rank fit.</summary>
    public override int Rank => Solution.Rank;
    /// <summary>Gets the fitted means including the known offsets.</summary>
    public override ReadOnlySpan<double> FittedValues => _restored is null ? Solution.FittedValues : _restored;
    /// <summary>Gets the solver residuals before rounding the restored means.</summary>
    public override ReadOnlySpan<double> Residuals => Solution.Residuals;
    /// <summary>Gets the sum of squared residuals, also the Gaussian residual deviance.</summary>
    public double ResidualSumOfSquares => Solution.ResidualSumOfSquares;
    /// <inheritdoc/>
    public override double Deviance => ResidualSumOfSquares;
    /// <summary>Gets the residual standard deviation before squaring, or NaN for a saturated model.</summary>
    public double ResidualStandardDeviation => Solution.ResidualStandardDeviation;
    /// <summary>Gets the unbiased estimate of the error variance, or NaN for a saturated model.</summary>
    public double ResidualVariance => ResidualStandardDeviation * ResidualStandardDeviation;

    private double InterceptStandardError => ResidualStandardDeviation / Math.Sqrt(ObservationCount);
    internal double LogResidualNorm => Solution.LogResidualNorm;
    internal bool IsExact => double.IsNegativeInfinity(LogResidualNorm);

    /// <summary>Gets the coefficient covariance in schema order, all NaN for a saturated model.</summary>
    public override ReadOnlyTensorSpan<double> Covariance => Solution is MultipleLinearRegressionResult model
        ? new(model.Covariance, [Rank, Rank]) : new(_constantCovariance!, [1, 1]);

    /// <summary>Gets R² for the adjusted response, uncentered without an intercept. Undefined for constant data.</summary>
    public double RSquared => Solution is MultipleLinearRegressionResult model
        ? model.RSquared : IsExact ? double.NaN : 0;

    /// <summary>Gets the maximized Gaussian log likelihood, unbounded for a perfect fit.</summary>
    public override double LogLikelihood => -0.5 * ObservationCount *
        (Math.Log(2 * Math.PI) + 1 + 2 * Solution.LogResidualNorm - Math.Log(ObservationCount));

    /// <summary>Gets the joint test of all slopes against zero. Absent for exact fits or without slopes or residual degrees of freedom.</summary>
    public FTestResult? OverallTest => Solution is MultipleLinearRegressionResult model && HasResidualVariance && !IsExact
        ? new(model.FStatistic, model.ModelDegreesOfFreedom, DegreesOfFreedom, model.FProbability) : null;

    /// <summary>Predicts new means using the training schema. Supply fresh offsets for an offset model.</summary>
    public override double[] PredictMean(DesignMatrix rows, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        Specification.ValidatePrediction(rows, offset);
        if (Solution is not MultipleLinearRegressionResult model)
        {
            return Specification.PredictMean(rows, Coefficients, offset);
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
