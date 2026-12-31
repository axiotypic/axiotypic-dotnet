// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

/// <summary>Fitted linear coefficients and the scaling information needed for accurate prediction.</summary>
/// <remarks>Storage grows with the number of predictors, independently of the number of observations.</remarks>
public sealed class MultipleLinearRegressionPredictor
{
    private readonly LeastSquares.Estimates _estimates;
    private readonly double[] _origins;
    private readonly int[] _exponents;

    internal MultipleLinearRegressionPredictor(LeastSquares.Estimates estimates, bool intercept,
        double[] origins, int[] exponents)
    {
        _estimates = estimates;
        HasIntercept = intercept;
        _origins = origins;
        _exponents = exponents;
    }

    // The state that Predict reads, for saving. Coefficients are only a rounded summary of it.
    internal LeastSquares.Estimates Estimates => _estimates;

    internal double[] Origins => _origins;

    internal int[] Exponents => _exponents;

    /// <summary>Whether the model includes a fitted intercept.</summary>
    public bool HasIntercept { get; }

    /// <summary>Estimated intercept, or zero for a fit through the origin.</summary>
    public double Intercept => HasIntercept ? _estimates.Coefficients[0] : 0;

    /// <summary>Slopes in the original predictor order.</summary>
    public ReadOnlySpan<double> Slopes => _estimates.Coefficients.AsSpan(HasIntercept ? 1 : 0);

    // Preserve both parts and the scale when mapping a fitted slope to a different basis.
    internal ExactProductSum ExactSlope(int index)
    {
        var j = HasIntercept ? index + 1 : index;
        var sum = new ExactProductSum();
        sum.AddProduct(_estimates.Weights[j], 1, _estimates.ResponseExponent - _exponents[j]);
        if (_estimates.SmallWeights is { } small)
        {
            sum.AddProduct(small[j], 1, -Scaled.SplitExponent - _exponents[j]);
        }

        return sum;
    }

    /// <summary>Predicts one response given one finite value per predictor, excluding any intercept.</summary>
    /// <remarks>
    /// Supply the values in the same column order and units as in the original fit. The method adds any fitted
    /// intercept automatically.
    /// A prediction outside the range of a double is infinite.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">There is not one finite value per predictor.</exception>
    public double Predict(ReadOnlySpan<double> predictors)
    {
        if (predictors.Length != Slopes.Length)
        {
            throw new NumericsArgumentException("Expected one value per predictor.", nameof(predictors));
        }

        return Evaluate(predictors, HasIntercept ? 1 : 0);
    }

    // Subtracts a number that is near the prediction, such as an earlier estimate of it, and rounds only the result.
    internal double Evaluate(ReadOnlySpan<double> predictors, double interceptWeight, double subtracted = 0)
    {
        var scaled = Math.ScaleB(subtracted, -_estimates.ResponseExponent);
        var (origin, rest) = (_estimates.ResponseOrigin, scaled);
        if (interceptWeight == 1)
        {
            // Two large numbers that cancel would hide the other terms. Their difference and its rounding error do not.
            var difference = origin - scaled;
            (origin, rest) = (difference, -FloatingPointSummation<double>.RoundingError(origin, -scaled, difference));
        }

        var prediction = PredictPart(predictors, interceptWeight, _estimates.Weights, origin, rest);
        if (subtracted != 0 && !double.IsNormal(scaled))
        {
            // Scaling took digits from the number.
            prediction = double.NaN;
        }

        var extra = _estimates.SmallWeights is null ? 0
            : PredictPart(predictors, interceptWeight, _estimates.SmallWeights, 0, 0);
        if (!NeedsExactSum(prediction, extra, _estimates.ResponseExponent + Scaled.SplitExponent))
        {
            var restored = new Scaled(prediction, _estimates.ResponseExponent).AddSmall(extra).Restore();
            // Rounded subtotals can move the prediction to either side of the overflow midpoint.
            if (Math.Abs(restored) < double.MaxValue / 2)
            {
                return restored;
            }
        }

        var sum = ExactPrediction(predictors, interceptWeight);
        sum.AddProduct(-subtracted, 1);
        return sum.GetSum();
    }

    // Adds an offset to a prediction for the same row. A fit and a saved predictor both use it, so their bits are the same.
    internal double AddOffset(double prediction, ReadOnlySpan<double> predictors, double offset)
    {
        // Rounding the prediction first can hide the remainder after cancellation or put the sum on
        // the wrong side of the overflow boundary. Even an infinite prediction may come back into range.
        var sum = prediction + offset;
        return double.IsFinite(offset) && (Math.Abs(prediction) > 2 * Math.Abs(sum) || Math.Abs(sum) >= double.MaxValue / 2)
            ? Evaluate(predictors, HasIntercept ? 1 : 0, -offset)
            : sum;
    }

    // A reported slope can round to zero even though its contribution is representable.
    // Keep the fitted weights and apply every power of two inside the exact sum.
    internal ExactProductSum ExactPrediction(ReadOnlySpan<double> predictors, double interceptWeight = 1)
    {
        var sum = new ExactProductSum();
        var intercept = new ExactProductSum();
        intercept.AddProduct(_estimates.ResponseOrigin, 1, _estimates.ResponseExponent);
        AddProducts(ref sum, ref intercept, predictors, _estimates.Weights, _estimates.ResponseExponent);
        if (_estimates.SmallWeights is { } small)
        {
            AddProducts(ref sum, ref intercept, predictors, small, -Scaled.SplitExponent);
        }

        // A contrast scales the entire intercept, including both origin shifts.
        intercept.Multiply(interceptWeight);
        sum.Add(intercept);
        return sum;
    }

    private double PredictPart(ReadOnlySpan<double> predictors, double interceptWeight,
        ReadOnlySpan<double> weights, double origin, double subtracted)
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var corrections = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        double magnitude = 0;
        double correctionMagnitude = 0;
        var first = HasIntercept ? 1 : 0;
        var retry = interceptWeight != 0 && !TryAddProduct(ref sum, ref magnitude, weights[0], interceptWeight);

        // Transform and accumulate together so the product is computed only once.
        // Finish validating the row even when a term needs an exact retry.
        for (var i = 0; i < predictors.Length; i++)
        {
            var value = predictors[i];
            if (!double.IsFinite(value))
            {
                throw new NumericsArgumentException("Predictors must be finite.", nameof(predictors));
            }

            var j = i + first;
            var weight = weights[j];
            if (weight == 0)
            {
                continue;
            }

            var scaled = Math.ScaleB(value, -_exponents[j]);
            var predictorOrigin = _origins[j] * interceptWeight;
            // FastTwoSum below assumes the shifted origin is exact.
            if (_origins[j] != 0 && interceptWeight != 0 && interceptWeight != 1 &&
                (!double.IsNormal(predictorOrigin) ||
                    Math.FusedMultiplyAdd(_origins[j], interceptWeight, -predictorOrigin) != 0))
            {
                retry = true;
                continue;
            }

            var offset = scaled - predictorOrigin;
            if ((!double.IsNormal(scaled) && value != 0) || !TryAddProduct(ref sum, ref magnitude, offset, weight))
            {
                retry = true;
                continue;
            }

            if (predictorOrigin != 0)
            {
                // Outside the training range, subtraction can lose the query or the origin.
                // Recover the rounding error with FastTwoSum and weight it separately.
                var error = FloatingPointSummation<double>.RoundingError(scaled, -predictorOrigin, offset);
                if (error != 0 && !TryAddProduct(ref corrections, ref correctionMagnitude, error, weight))
                {
                    retry = true;
                }
            }
        }

        if (interceptWeight != 0 && !TryAddProduct(ref sum, ref magnitude, origin, interceptWeight))
        {
            retry = true;
        }

        if (!TryAddProduct(ref sum, ref magnitude, -subtracted, 1))
        {
            retry = true;
        }

        // Let opposing product errors cancel before adding a much smaller correction.
        var main = sum.GetSum();
        var correction = corrections.GetSum();
        return retry || HasCancellation(main, magnitude) || HasCancellation(correction, correctionMagnitude)
            || NeedsExactSum(main, correction) ? double.NaN : main + correction;
    }

    // Smaller terms can cancel inside the compensation itself. Retry when
    // either subtotal loses about half the significand to opposing terms.
    private static bool HasCancellation(double subtotal, double magnitude) =>
        magnitude != 0 && Math.Abs(subtotal) <= Math.ScaleB(magnitude, -26);

    // Rounding the two subtotals separately can erase a small term that survives cancellation.
    // Opposing terms within a factor of two have equal or adjacent leading exponents.
    // Compare exponents in common units without rescaling either subtotal out of range.
    private static bool NeedsExactSum(double left, double right, int exponentDifference = 0)
    {
        return !double.IsFinite(left) || !double.IsFinite(right)
            || (right != 0 && left != 0 && double.IsNegative(left) != double.IsNegative(right)
                && Math.Abs(Math.ILogB(left) - Math.ILogB(right) + exponentDifference) <= 1);
    }

    private static bool TryAddProduct(ref FloatingPointSummation<double> sum, ref double magnitude,
        double value, double weight)
    {
        var product = value * weight;
        if (!double.IsNormal(product))
        {
            return value == 0;
        }

        magnitude += Math.Abs(product);
        sum.Add(product);
        sum.Add(Math.FusedMultiplyAdd(value, weight, -product));
        return true;
    }

    private void AddProducts(ref ExactProductSum sum, ref ExactProductSum intercept,
        ReadOnlySpan<double> predictors, ReadOnlySpan<double> weights, int exponent)
    {
        var first = HasIntercept ? 1 : 0;
        if (HasIntercept)
        {
            intercept.AddProduct(weights[0], 1, exponent);
        }

        for (var i = 0; i < predictors.Length; i++)
        {
            var j = i + first;
            sum.AddProduct(predictors[i], weights[j], exponent - _exponents[j]);
            intercept.AddProduct(-_origins[j], weights[j], exponent);
        }
    }
}
