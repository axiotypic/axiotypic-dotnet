// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Scaled = Axiotypic.Numerics.LeastSquares.Scaled;

namespace Axiotypic.Numerics;

/// <summary>A multiple linear regression with two-sided coefficient tests and a joint F test.</summary>
public sealed class MultipleLinearRegressionResult : LeastSquaresResult
{
    private readonly double[] _standardErrors;
    private readonly double[] _statistics;
    private readonly double[] _covariance;
    private readonly double[]? _factor;
    private readonly LeastSquares.Scaled _sigma;
    private readonly double[] _weights;
    private readonly double[]? _smallWeights;
    private readonly double[] _origins;
    private readonly int[] _exponents;
    private readonly int _responseExponent;
    private readonly double _responseOrigin;

    internal MultipleLinearRegressionResult(LeastSquares.Solution fit, bool intercept,
        double[] origins, int[] exponents, QrFactorization qr) : base(fit)
    {
        HasIntercept = intercept;
        _origins = origins;
        _exponents = exponents;
        _weights = fit.ScaledCoefficients;
        _smallWeights = fit.SmallCoefficients;
        _responseExponent = fit.ResponseExponent;
        _responseOrigin = fit.ResponseOrigin;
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
            AdjustedRSquared = FStatistic = FProbability = double.NaN;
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
        FStatistic = Square(fit.ModelNorm.Ratio(fit.ResidualNorm) *
            Math.Sqrt((double)DegreesOfFreedom / ModelDegreesOfFreedom));
        FProbability = double.IsNaN(FStatistic) ? double.NaN
            : new FDistribution(ModelDegreesOfFreedom, DegreesOfFreedom).UpperProbability(FStatistic);
        _sigma = new LeastSquares.Scaled(sigma, norm.Exponent);
        _factor = CalculateCovariance(qr, sigma, norm.Exponent);
    }

    /// <summary>Whether the first coefficient is a fitted intercept.</summary>
    public bool HasIntercept { get; }

    /// <summary>Estimated intercept, or zero for a fit through the origin.</summary>
    public double Intercept => HasIntercept ? Coefficients[0] : 0;

    /// <summary>Slopes in the original predictor order.</summary>
    public ReadOnlySpan<double> Slopes => Coefficients[(HasIntercept ? 1 : 0)..];

    /// <summary>Standard errors in coefficient order, including any intercept.</summary>
    public ReadOnlySpan<double> StandardErrors => _standardErrors;

    /// <summary>Estimated coefficient covariance matrix in row-major order, of shape Rank by Rank.</summary>
    public ReadOnlySpan<double> Covariance => _covariance;

    /// <summary>Sum of squared responses about their mean, or about zero without an intercept.</summary>
    public double TotalSumOfSquares { get; }

    /// <summary>Sum of squared fitted responses about the response mean, or about zero without an intercept.</summary>
    public double RegressionSumOfSquares { get; }

    /// <summary>Coefficient of determination, uncentred without an intercept. NaN for zero total variation.</summary>
    public double RSquared { get; }

    /// <summary>Coefficient of determination adjusted for residual and total degrees of freedom.</summary>
    public double AdjustedRSquared { get; }

    /// <summary>Number of slopes tested by the F statistic.</summary>
    public int ModelDegreesOfFreedom => Slopes.Length;

    /// <summary>Joint F statistic for all slopes equal to zero.</summary>
    public double FStatistic { get; }

    /// <summary>Upper-tail p-value for the joint F statistic.</summary>
    public double FProbability { get; }

    /// <summary>Tests a coefficient against zero. Index zero selects the intercept when fitted.</summary>
    public TTestResult GetCoefficientTest(int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Rank, nameof(index));
        var t = _statistics[index];
        return new TTestResult
        {
            Estimate = Coefficients[index],
            StandardError = _standardErrors[index],
            DegreesOfFreedom = DegreesOfFreedom,
            Alternative = AlternativeHypothesis.TwoSided,
            Statistic = t,
            PValue = TTest.GetPValue(t, DegreesOfFreedom, AlternativeHypothesis.TwoSided),
        };
    }

    /// <summary>Predicts one response given one finite value per predictor, excluding any intercept.</summary>
    public double Predict(ReadOnlySpan<double> predictors)
    {
        if (predictors.Length != Slopes.Length)
        {
            throw new NumericsArgumentException("Expected one value per predictor.", nameof(predictors));
        }

        return Evaluate(predictors, HasIntercept ? 1 : 0);
    }

    /// <summary>Evaluates a linear combination in fitted coordinates, including any intercept weight.</summary>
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

        return HasIntercept ? Evaluate(weights[1..], weights[0]) : Evaluate(weights, 0);
    }

    private double Evaluate(ReadOnlySpan<double> predictors, double interceptWeight)
    {
        var prediction = PredictPart(predictors, interceptWeight, _weights, _responseOrigin);
        var extra = _smallWeights is null ? 0 : PredictPart(predictors, interceptWeight, _smallWeights, 0);
        if (double.IsFinite(prediction) && double.IsFinite(extra))
        {
            return new LeastSquares.Scaled(prediction, _responseExponent).AddSmall(extra).Restore();
        }

        return -LeastSquares.Difference(-interceptWeight * Intercept, predictors, Slopes);
    }

    private double PredictPart(ReadOnlySpan<double> predictors, double interceptWeight,
        ReadOnlySpan<double> weights, double origin)
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var first = HasIntercept ? 1 : 0;
        if (HasIntercept)
        {
            var constant = interceptWeight * weights[0];
            sum.Add(constant);
            sum.Add(Math.FusedMultiplyAdd(interceptWeight, weights[0], -constant));
        }

        // Transform and accumulate together so the product is computed only once.
        // Finish validating the row even when a term needs a retry in original units.
        var retry = false;
        for (var i = 0; i < predictors.Length; i++)
        {
            var value = predictors[i];
            if (!double.IsFinite(value))
            {
                throw new NumericsArgumentException("Predictors must be finite.", nameof(predictors));
            }

            var j = i + first;
            var scaled = Math.ScaleB(value, -_exponents[j]);
            var offset = Math.FusedMultiplyAdd(-interceptWeight, _origins[j], scaled);
            var product = offset * weights[j];
            if ((!double.IsNormal(scaled) && value != 0)
                || (!double.IsNormal(product) && offset != 0 && weights[j] != 0))
            {
                retry = true;
            }

            sum.Add(product);
            sum.Add(Math.FusedMultiplyAdd(offset, weights[j], -product));
        }

        var shift = interceptWeight * origin;
        sum.Add(shift);
        sum.Add(Math.FusedMultiplyAdd(interceptWeight, origin, -shift));
        return retry ? double.NaN : sum.GetSum();
    }

    /// <summary>Applies a row of coefficient weights to a square root of the estimated covariance.</summary>
    /// <remarks>
    /// Include the intercept weight when fitted. Both spans must have length Rank and may overlap.
    /// The dot product of two outputs is the estimated covariance of their linear combinations.
    /// Use the output norm for a standard error. Applying the weights in the QR coordinates avoids
    /// cancellation when predictors have large common origins. Requires residual degrees of freedom.
    /// </remarks>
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

        Span<Scaled> scaled = Rank <= 128 ? stackalloc Scaled[Rank] : new Scaled[Rank];
        var intercept = HasIntercept ? weights[0] : 0;
        for (var i = 0; i < Rank; i++)
        {
            if (!double.IsFinite(weights[i]))
            {
                throw new NumericsArgumentException("Weights must be finite.", nameof(weights));
            }

            // Combine the predictor and residual exponents before restoring units. For example,
            // an inverse predictor scale of 2^1074 can cancel a subnormal residual scale.
            var term = new Scaled(weights[i], -_exponents[i]).Normalize();
            if (intercept != 0 && _origins[i] != 0)
            {
                var constant = new Scaled(intercept, 0).Normalize();
                var origin = new Scaled(_origins[i], 0).Normalize();
                var shift = constant.Exponent + origin.Exponent;
                var common = term.Value == 0 ? shift : Math.Max(term.Exponent, shift);
                term = new Scaled(Math.FusedMultiplyAdd(-constant.Value, Math.ScaleB(origin.Value, shift - common),
                    term.Restore(-common)), common);
            }

            var product = new Scaled(term.Value * _sigma.Value, term.Exponent + _sigma.Exponent);
            var value = product.Restore();
            scaled[i] = double.IsNormal(value) || product.Value == 0 ? new Scaled(value, 0) : product;
        }

        // SpectralProduct retains exceptional exponents and retries overflowing products exactly.
        for (var j = 0; j < Rank; j++)
        {
            destination[j] = SpectralProduct.Combine(_factor, j, Rank, scaled);
        }
    }

    private double[] CalculateCovariance(QrFactorization qr, double sigma, int sigmaExponent)
    {
        // For the scaled design A P = Q R, the covariance factor is P R^-1.
        // Solve for its columns. Never form the normal equations or materialise Q.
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

                intercept[j] = LeastSquares.Difference(column[0], _origins, column);
            }
        }

        // Combine the exponents after the products so the variance can be finite
        // even when the square of the scaled residual deviation is not representable.
        for (var i = 0; i < Rank; i++)
        {
            var row = i == 0 && intercept is not null ? intercept.AsSpan() : factor.AsSpan(i * Rank, Rank);
            var error = new LeastSquares.Scaled(sigma * Math.Sqrt(TensorPrimitives.Dot<double>(row, row)), sigmaExponent);
            _standardErrors[i] = error.Restore(-_exponents[i]);
            var estimate = HasIntercept && i == 0 ? new LeastSquares.Scaled(Intercept, 0)
                : new LeastSquares.Scaled(_weights[i], _responseExponent).AddSmall(_smallWeights?[i] ?? 0);
            _statistics[i] = estimate.Ratio(error);
            for (var j = 0; j <= i; j++)
            {
                var other = j == 0 && intercept is not null ? intercept.AsSpan() : factor.AsSpan(j * Rank, Rank);
                var product = TensorPrimitives.Dot<double>(row, other);
                var covariance = Math.ScaleB(product * sigma * sigma, 2 * sigmaExponent - _exponents[i] - _exponents[j]);
                _covariance[i * Rank + j] = _covariance[j * Rank + i] = covariance;
            }
        }

        return factor;
    }

    private static double Square(double value) => value * value;
}
