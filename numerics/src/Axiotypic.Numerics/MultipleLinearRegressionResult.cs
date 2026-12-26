// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>A multiple linear regression with two-sided coefficient tests and a joint F test.</summary>
/// <remarks>
/// If rounding the coefficients would move the fitted values by more than 0.01 residual standard deviations, the fit keeps the
/// lost digits and uses them everywhere except in <see cref="LeastSquaresResult.Coefficients"/>. In two cases that does not
/// help, and there are no tests: the columns of the design nearly depend on each other, or the model fits the response exactly
/// with coefficients that no double can hold. The estimates and standard errors are still there, but the standard errors can
/// be wrong. To avoid this, subtract an origin from each predictor that is far from zero.
/// </remarks>
public sealed class MultipleLinearRegressionResult : LeastSquaresResult
{
    private readonly double[] _standardErrors;
    private readonly double[] _statistics;
    private readonly double[] _covariance;
    private readonly double[]? _factor;
    private readonly Scaled _sigma;
    private readonly MultipleLinearRegressionPredictor _predictor;
    private readonly RegressionRounding _rounding;

    internal MultipleLinearRegressionResult(LeastSquares.Solution fit, bool intercept,
        double[] origins, int[] exponents, QrFactorization qr, ReadOnlySpan<Scaled> lengths) : base(fit)
    {
        _predictor = new MultipleLinearRegressionPredictor(fit.Estimates, intercept, origins, exponents);
        _standardErrors = new double[Rank];
        _statistics = new double[Rank];
        _covariance = new double[checked(Rank * Rank)];

        TotalSumOfSquares = Square(fit.TotalNorm.Restore());
        RegressionSumOfSquares = Square(fit.ModelNorm.Restore());
        // Use the smaller component for accuracy near either end of [0, 1].
        var unexplained = Square(fit.ResidualNorm.Ratio(fit.TotalNorm));
        RSquared = fit.TotalNorm.Value == 0 ? double.NaN : Math.Clamp(unexplained > 0.5
            ? Square(fit.ModelNorm.Ratio(fit.TotalNorm)) : 1 - unexplained, 0, 1);
        if (DegreesOfFreedom == 0)
        {
            AdjustedRSquared = RawFStatistic = FStatistic = FProbability = double.NaN;
            Array.Fill(_standardErrors, double.NaN);
            Array.Fill(_statistics, double.NaN);
            Array.Fill(_covariance, double.NaN);
            return;
        }

        // Divide the significand, preserving even a subnormal residual until
        // the predictor's exponent has been applied to each standard error.
        var norm = fit.ResidualNorm.Normalize();
        var sigma = norm.Value / Math.Sqrt(DegreesOfFreedom);
        AdjustedRSquared = 1 - unexplained * (DegreesOfFreedom + ModelDegreesOfFreedom) / DegreesOfFreedom;
        RawFStatistic = Square(fit.ModelNorm.Ratio(fit.ResidualNorm) *
            Math.Sqrt((double)DegreesOfFreedom / ModelDegreesOfFreedom));
        _sigma = new Scaled(sigma, norm.Exponent);
        _factor = CalculateCovariance(qr, fit.Estimates);

        // If the residuals are zero, the rounded weights give every response exactly, so they are the right ones.
        _rounding = norm.Value == 0 ? default
            : RegressionRounding.Measure(fit.Estimates, lengths, _factor, fit.ResidualNorm, DegreesOfFreedom);
        FStatistic = _rounding.AllowsTests ? RawFStatistic : double.NaN;
        FProbability = double.IsNaN(FStatistic) ? double.NaN
            : new FDistribution(ModelDegreesOfFreedom, DegreesOfFreedom).UpperProbability(FStatistic);
    }

    // The state that predictions and ApplyCovarianceFactor read, for saving. The factor is empty for a saturated fit.
    // These are views of the arrays, which nothing changes after the constructor.
    internal MultipleLinearRegressionPredictor Predictor => _predictor;

    internal ReadOnlyMemory<double> CovarianceFactor => _factor;

    internal ReadOnlyMemory<double> CovarianceMemory => _covariance;

    internal ReadOnlyMemory<double> StandardErrorMemory => _standardErrors;

    internal ReadOnlyMemory<double> StatisticMemory => _statistics;

    // The same as FStatistic, but a number even if the tests are refused. A saved file needs it.
    internal double RawFStatistic { get; }

    // The length of what the caller's rounding removed from the responses and the fit does not use, in residual standard
    // deviations.
    internal double LostResponse { get; init; }

    // Whether the fit uses what that rounding removed.
    internal bool RestoresResponse { get; init; }

    /// <summary>Whether the first coefficient is a fitted intercept.</summary>
    public bool HasIntercept => _predictor.HasIntercept;

    /// <summary>Estimated intercept, or zero for a fit through the origin.</summary>
    public double Intercept => _predictor.Intercept;

    /// <summary>Slopes in the original predictor order.</summary>
    public ReadOnlySpan<double> Slopes => _predictor.Slopes;

    /// <summary>Standard errors in coefficient order, including any intercept.</summary>
    public ReadOnlySpan<double> StandardErrors => _standardErrors;

    /// <summary>Estimated coefficient covariance matrix in row-major order, of shape Rank by Rank.</summary>
    public ReadOnlySpan<double> Covariance => _covariance;

    /// <summary>Sum of squared responses about their mean, or about zero without an intercept.</summary>
    public double TotalSumOfSquares { get; }

    /// <summary>Sum of squared fitted responses about the response mean, or about zero without an intercept.</summary>
    public double RegressionSumOfSquares { get; }

    /// <summary>Coefficient of determination, uncentered without an intercept. NaN for zero total variation.</summary>
    public double RSquared { get; }

    /// <summary>Coefficient of determination adjusted for residual and total degrees of freedom.</summary>
    public double AdjustedRSquared { get; }

    /// <summary>Number of slopes tested by the F statistic.</summary>
    public int ModelDegreesOfFreedom => Slopes.Length;

    /// <summary>Joint F statistic for all slopes equal to zero. NaN if rounding could change the tests.</summary>
    public double FStatistic { get; }

    /// <summary>Upper-tail p-value for the joint F statistic. NaN if rounding could change the tests.</summary>
    public double FProbability { get; }

    /// <summary>Tests a coefficient against zero. Index zero selects the intercept when fitted.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no coefficient with this index.</exception>
    /// <exception cref="InvalidOperationException">Rounding could change the test.</exception>
    public TTestResult GetCoefficientTest(int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Rank, nameof(index));
        RequireDigits();
        var t = _statistics[index];
        return new TTestResult
        {
            Estimate = Coefficients[index],
            StandardError = _standardErrors[index],
            DegreesOfFreedom = DegreesOfFreedom,
            Alternative = AlternativeHypothesis.TwoSided,
            Statistic = t,
            PValue = StudentTInference.GetPValue(t, DegreesOfFreedom, AlternativeHypothesis.TwoSided),
        };
    }

    /// <summary>Predicts one response given one finite value per predictor, excluding any intercept.</summary>
    /// <remarks>A prediction outside the range of a double is infinite.</remarks>
    /// <exception cref="NumericsArgumentException">There is not one finite value per predictor.</exception>
    public double Predict(ReadOnlySpan<double> predictors) => _predictor.Predict(predictors);

    /// <summary>Evaluates a linear combination in fitted coordinates, including any intercept weight.</summary>
    /// <exception cref="NumericsArgumentException">There is not one finite weight per coefficient.</exception>
    public double EstimateLinearCombination(ReadOnlySpan<double> weights)
    {
        if (weights.Length != Rank)
        {
            throw new NumericsArgumentException("Supply one weight per coefficient.", nameof(weights));
        }

        if (!TensorPrimitives.IsFiniteAll(weights))
        {
            throw new NumericsArgumentException("Weights must be finite.", nameof(weights));
        }

        return HasIntercept ? _predictor.Evaluate(weights[1..], weights[0]) : _predictor.Evaluate(weights, 0);
    }

    /// <summary>Applies a row of coefficient weights to a square root of the estimated covariance.</summary>
    /// <remarks>
    /// Include the intercept weight when fitted. Both spans must have length Rank and may overlap.
    /// The dot product of two outputs is the estimated covariance of their linear combinations.
    /// Use the output norm for a standard error. Applying the weights in the QR coordinates avoids
    /// cancellation when predictors have large common origins.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">There is not one finite weight and one destination element per
    /// coefficient.</exception>
    /// <exception cref="InvalidOperationException">The fit has no residual degrees of freedom, or rounding could change its
    /// standard errors.</exception>
    public void ApplyCovarianceFactor(ReadOnlySpan<double> weights, Span<double> destination)
    {
        if (weights.Length != Rank)
        {
            throw new NumericsArgumentException("Supply one weight per coefficient.", nameof(weights));
        }

        if (destination.Length != Rank)
        {
            throw new NumericsArgumentException("Supply one destination element per coefficient.", nameof(destination));
        }

        if (_factor is null)
        {
            throw new InvalidOperationException("The covariance requires residual degrees of freedom.");
        }

        RequireDigits();
        ApplyCovarianceFactor(weights, destination, _factor, _predictor.Origins, _predictor.Exponents, _sigma, HasIntercept);
    }

    // A saved regression has the same state without the observations. Every span and array has one entry per
    // coefficient, except the factor, which has one row per coefficient.
    internal static void ApplyCovarianceFactor(ReadOnlySpan<double> weights, Span<double> destination,
        ReadOnlySpan<double> factor, double[] origins, int[] exponents, Scaled sigma, bool hasIntercept)
    {
        var rank = weights.Length;
        Span<Scaled> scaled = rank <= 128 ? stackalloc Scaled[rank] : new Scaled[rank];
        ScaleWeights(weights, scaled, origins, exponents, sigma, hasIntercept);

        // SpectralProduct retains exceptional exponents and retries overflowing products exactly.
        for (var j = 0; j < rank; j++)
        {
            destination[j] = SpectralProduct.Combine(factor, j, rank, scaled);
        }
    }

    // Writes the number that multiplies each row of the factor: the weight, moved to the origins of the predictors if
    // there is an intercept, in units of the residual standard deviation and the scale of the predictor.
    internal static void ScaleWeights(ReadOnlySpan<double> weights, Span<Scaled> scaled, double[] origins, int[] exponents,
        Scaled sigma, bool hasIntercept)
    {
        var interceptWeight = hasIntercept ? weights[0] : 0;
        for (var i = 0; i < weights.Length; i++)
        {
            if (!double.IsFinite(weights[i]))
            {
                throw new NumericsArgumentException("Weights must be finite.", nameof(weights));
            }

            // Combine the predictor and residual exponents before restoring units. For example,
            // an inverse predictor scale of 2^1074 can cancel a subnormal residual scale.
            var term = new Scaled(weights[i], -exponents[i]).Normalize();
            if (interceptWeight != 0 && origins[i] != 0)
            {
                var constant = new Scaled(interceptWeight, 0).Normalize();
                var origin = new Scaled(origins[i], 0).Normalize();
                var shift = constant.Exponent + origin.Exponent;
                var common = term.Value == 0 ? shift : Math.Max(term.Exponent, shift);
                term = new Scaled(Math.FusedMultiplyAdd(-constant.Value, Math.ScaleB(origin.Value, shift - common),
                    term.Restore(-common)), common);
            }

            var product = new Scaled(term.Value * sigma.Value, term.Exponent + sigma.Exponent);
            var value = product.Restore();
            scaled[i] = double.IsNormal(value) || product.Value == 0 ? new Scaled(value, 0) : product;
        }
    }

    private void RequireDigits()
    {
        if (!_rounding.AllowsTests)
        {
            throw new InvalidOperationException(_rounding.Factor <= RegressionRounding.Largest
                ? RegressionRounding.LostDigits + " If neither is the case, the model fits the response almost exactly."
                : RegressionRounding.DependentColumns);
        }
    }

    private double[] CalculateCovariance(QrFactorization qr, in LeastSquares.Estimates estimates)
    {
        // For the scaled design A P = Q R, the covariance factor is P R^-1.
        // Solve for its columns. Never form the normal equations or materialize Q.
        var factor = new double[_covariance.Length];
        var column = new double[Rank];
        var intercept = HasIntercept ? new double[Rank] : null;
        for (var j = 0; j < Rank; j++)
        {
            Array.Clear(column);
            column[j] = 1;
            qr.SolveR(column);
            for (var k = 0; k < Rank; k++)
            {
                factor[qr.ColumnPermutation[k] * Rank + j] = column[k];
            }

            if (intercept is not null)
            {
                // Translating a predictor also changes the intercept and its covariance.
                for (var k = 0; k < Rank; k++)
                {
                    column[k] = factor[k * Rank + j];
                }

                intercept[j] = LeastSquares.Difference(column[0], _predictor.Origins, column);
            }
        }

        // Combine the exponents after the products so the variance can be finite
        // even when the square of the scaled residual deviation is not representable.
        var (sigma, sigmaExponent) = _sigma;
        for (var i = 0; i < Rank; i++)
        {
            var row = i == 0 && intercept is not null ? intercept.AsSpan() : factor.AsSpan(i * Rank, Rank);
            var error = new Scaled(sigma * Math.Sqrt(TensorPrimitives.Dot<double>(row, row)), sigmaExponent);
            _standardErrors[i] = error.Restore(-_predictor.Exponents[i]);
            var estimate = HasIntercept && i == 0 ? new Scaled(Intercept, 0)
                : new Scaled(estimates.Weights[i], estimates.ResponseExponent)
                    .AddSmall(estimates.SmallWeights?[i] ?? 0);
            _statistics[i] = estimate.Ratio(error);
            for (var j = 0; j <= i; j++)
            {
                var other = j == 0 && intercept is not null ? intercept.AsSpan() : factor.AsSpan(j * Rank, Rank);
                var product = TensorPrimitives.Dot<double>(row, other);
                var covariance = Math.ScaleB(product * sigma * sigma, 2 * sigmaExponent - _predictor.Exponents[i] - _predictor.Exponents[j]);
                _covariance[i * Rank + j] = _covariance[j * Rank + i] = covariance;
            }
        }

        return factor;
    }

    private static double Square(double value) => value * value;
}
