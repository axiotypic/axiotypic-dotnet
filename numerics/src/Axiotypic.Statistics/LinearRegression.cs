// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>Fits a line <c>y = intercept + slope × x</c> to predict a response y from one predictor x.</summary>
/// <remarks>
/// <para>
/// Each observation contributes a residual, its observed y minus the fitted y. Ordinary least squares chooses the
/// line that minimizes the sum of squared residuals. The slope describes a change in the fitted response per unit
/// of x. A fitted relationship alone cannot establish cause and effect.
/// </para>
/// The tests and intervals assume independent, normally distributed errors of equal variance. A missing or infinite
/// value on either side gives NaN for the fitted coefficients and statistics. Results are in double precision.
/// <para>
/// A <see cref="BigInteger"/> or <see cref="Decimal128"/>, for example, can be too large for a <see cref="double"/>. A
/// fit with an intercept can still give a slope if the differences fit in a <see cref="double"/>. For such inputs,
/// a fit through the origin gives NaN for its slope and statistics.
/// </para>
/// <para>
/// The intercept of such a line needs types that can be read exactly. The caller's own type cannot if it holds
/// fractions or does not convert to <see cref="BigInteger"/>. Then the intercept is NaN if every value of a sample is
/// too large, and so is its standard error if that sample is the predictor.
/// </para>
/// </remarks>
public static class LinearRegression
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the observations separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Fits a straight line to paired values and tests whether its slope is zero.</summary>
    /// <param name="x">Predictor values, at least two.</param>
    /// <param name="y">One response for each predictor value.</param>
    /// <param name="alternative">The alternative hypothesis about the slope.</param>
    /// <param name="includeIntercept">Whether to estimate the intercept. Set to false to fix it at zero.</param>
    /// <remarks>Two points determine a line with an intercept but leave no degrees of freedom for inference.
    /// Its standard errors, statistic, p-value and confidence limits are NaN.</remarks>
    /// <exception cref="NumericsArgumentException">Lengths differ, there are fewer than two pairs, or the predictor
    /// is constant (all zero for a fit through the origin).</exception>
    /// <exception cref="ArgumentOutOfRangeException">The alternative is not a named one.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] hours = [1, 2, 3];
    /// double[] distance = [3, 5, 10];
    /// var fit = LinearRegression.Fit&lt;double, double&gt;(hours, distance);
    /// double speed = fit.Slope;         // 3.5 distance units per hour
    /// double predicted = fit.Predict(1.5); // 4.25 distance units
    /// </code>
    /// The fitted intercept is −1. Interpreting it as a physical distance at time zero would extend the model beyond
    /// the observed times.
    /// </example>
    public static LinearRegressionResult Fit<TX, TY>(
        ReadOnlySpan<TX> x,
        ReadOnlySpan<TY> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        bool includeIntercept = true)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        StudentTInference.Validate(alternative);
        ValidatePairs(x.Length, y.Length);

        var centerX = new SampleCenter<TX, double>(x, aboutZero: !includeIntercept);
        var centerY = new SampleCenter<TY, double>(y, aboutZero: !includeIntercept);
        var squaresX = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var squaresY = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var products = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var lostPrecision = false;
        var lostCentering = Stats.HasSmallSum(centerX.MeanOffset, x.Length) || Stats.HasSmallSum(centerY.MeanOffset, y.Length);
        for (var i = 0; i < x.Length; i++)
        {
            var xi = centerX.GetValue(x[i]);
            var yi = centerY.GetValue(y[i]);
            lostPrecision |= centerX.Underflows(x[i], xi) || centerY.Underflows(y[i], yi);
            var dx = xi - centerX.MeanOffset;
            var dy = yi - centerY.MeanOffset;
            lostCentering |= Stats.LostSmallOffset(xi, centerX.MeanOffset, dx)
                || Stats.LostSmallOffset(yi, centerY.MeanOffset, dy);
            var product = dx * dy;
            // A small value that survives the scaling can still have a product that does not.
            lostPrecision |= !double.IsNormal(product) && dx != 0.0 && dy != 0.0;
            squaresX.Add(dx * dx);
            squaresY.Add(dy * dy);
            products.Add(product);
        }

        var xx = squaresX.GetSum();
        var yy = squaresY.GetSum();
        var xy = products.GetSum();
        if (xx == 0.0 && double.IsFinite(yy))
        {
            NumericsArgumentException.Throw(includeIntercept
                ? "The predictor must have at least two distinct values."
                : "The predictor must have a nonzero value.");
        }

        var degrees = x.Length - (includeIntercept ? 2 : 1);
        var slope = double.IsFinite(xx) && double.IsFinite(yy) ? xy / xx : double.NaN;
        var slopeExponent = centerY.Exponent - centerX.Exponent;
        var correlation = Math.Clamp(xy / Math.Sqrt(xx * yy), -1.0, 1.0);

        // A near-perfect fit can lose all the significant digits in the residuals. Scaling can also erase a small
        // value or product that determines a coefficient. The intercept needs the origins. If a value is too large for
        // a double, so can the origin be, and one just below the largest double loses digits when it is converted. So does
        // one that is too small for a double. In each case use the original observations.
        var originX = GetOrigin(centerX);
        var originY = GetOrigin(centerY);
        // If large products cancel, the part lost when subtracting the mean can decide the slope.
        lostPrecision |= lostCentering && Math.Abs(correlation) < Stats.SmallOffset;
        var needsExact = centerX.ExceedsResult || centerY.ExceedsResult || centerX.IsBelowResult || centerY.IsBelowResult
            ? double.IsFinite(slope)
            : double.IsFinite(correlation) && (degrees == 0 || lostPrecision || Math.Abs(correlation) >= 1.0 - 1e-14);
        if (needsExact && ExactLinearRegression.CanFit(x, y, includeIntercept))
        {
            return ExactLinearRegression.Fit(x, y, alternative, includeIntercept);
        }

        // Work in the two scaled coordinate systems until the last step. A slope and its standard error can
        // both overflow (or both round to zero) while their ratio is well determined.
        var intercept = 0.0;
        var interceptFactor = double.NaN;
        var offset = 0.0;
        if (includeIntercept)
        {
            // Average the differences directly to avoid subtracting two rounded means.
            var offsets = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
            for (var i = 0; i < x.Length; i++)
            {
                offsets.Add(Math.FusedMultiplyAdd(-slope, centerX.GetValue(x[i]), centerY.GetValue(y[i])));
            }

            offset = offsets.GetSum() / x.Length;
            var originDifference = Math.FusedMultiplyAdd(-slope, originX, originY);
            var remainder = Math.FusedMultiplyAdd(-slope, GetOriginRemainder(centerX), GetOriginRemainder(centerY));
            var scaledIntercept = originDifference + (remainder + offset);
            var meanX = originX + centerX.MeanOffset;
            // Multiplying the rounding error of the slope by a large mean can erase a small intercept,
            // even on a scattered fit. Retry if the subtraction loses half the significant bits.
            var contribution = slope * meanX;
            if (contribution != 0 && Math.Abs(scaledIntercept) <= Math.Abs(contribution) / (1 << 26)
                && ExactUnits<TX>.IsExact && ExactUnits<TY>.IsExact)
            {
                return ExactLinearRegression.Fit(x, y, alternative, includeIntercept);
            }

            intercept = Math.ScaleB(scaledIntercept, centerY.Exponent);
            interceptFactor = double.Hypot(1.0 / Math.Sqrt(x.Length), meanX / Math.Sqrt(xx));
        }

        // Summing the squared errors avoids the cancellation in 1 - r² for strong correlations.
        var errors = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < x.Length; i++)
        {
            var error = Math.FusedMultiplyAdd(-slope, centerX.GetValue(x[i]), centerY.GetValue(y[i])) - offset;
            errors.Add(error * error);
        }

        var residual = degrees == 0 ? double.NaN : Math.Sqrt(errors.GetSum() / degrees);
        var slopeError = residual / Math.Sqrt(xx);
        var statistic = slope / slopeError;
        return new LinearRegressionResult
        {
            Slope = Math.ScaleB(slope, slopeExponent),
            SlopeStandardError = Math.ScaleB(slopeError, slopeExponent),
            HasIntercept = includeIntercept,
            Intercept = intercept,
            InterceptStandardError = Math.ScaleB(residual * interceptFactor, centerY.Exponent),
            Correlation = correlation,
            ResidualStandardDeviation = Math.ScaleB(residual, centerY.Exponent),
            Alternative = alternative,
            DegreesOfFreedom = degrees,
            Statistic = statistic,
            PValue = StudentTInference.GetPValue(statistic, degrees, alternative),
        };
    }

    /// <summary>Fits a straight line to a rank-two tensor with X in column zero and Y in column one.</summary>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two, at least two rows and exactly
    /// two columns, or the predictor is constant (all zero for a fit through the origin).</exception>
    /// <exception cref="ArgumentOutOfRangeException">The alternative is not a named one.</exception>
    [OverloadResolutionPriority(-1)]
    public static LinearRegressionResult Fit<T>(
        ReadOnlyTensorSpan<T> points,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        bool includeIntercept = true)
        where T : struct, INumberBase<T>
    {
        var (rows, columns) = TensorViews.Dimensions(points);
        if (rows < 2 || columns != 2)
        {
            NumericsArgumentException.Throw("A fit needs at least two rows and exactly two columns.");
        }

        var x = points.Slice([0.., 0..1]).SqueezeDimension(1);
        var y = points.Slice([0.., 1..2]).SqueezeDimension(1);
        return Fit(x, y, alternative, includeIntercept);
    }

    /// <inheritdoc cref="Fit{T}(ReadOnlyTensorSpan{T}, AlternativeHypothesis, bool)"/>
    [OverloadResolutionPriority(-1)]
    public static LinearRegressionResult Fit<T>(
        TensorSpan<T> points,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        bool includeIntercept = true)
        where T : struct, INumberBase<T>
    {
        return Fit(points.AsReadOnlyTensorSpan(), alternative, includeIntercept);
    }

    /// <summary>Fits a straight line to two rank-one tensors.</summary>
    /// <inheritdoc cref="Fit{TX, TY}(ReadOnlySpan{TX}, ReadOnlySpan{TY}, AlternativeHypothesis, bool)"/>
    [OverloadResolutionPriority(-1)]
    public static LinearRegressionResult Fit<TX, TY>(
        ReadOnlyTensorSpan<TX> x,
        ReadOnlyTensorSpan<TY> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        bool includeIntercept = true)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        StudentTInference.Validate(alternative);
        ValidatePairs(TensorViews.VectorLength(x), TensorViews.VectorLength(y));
        using var first = new TensorSample<TX>(x);
        using var second = new TensorSample<TY>(y);
        return Fit(first.Values, second.Values, alternative, includeIntercept);
    }

    /// <inheritdoc cref="Fit{TX, TY}(ReadOnlySpan{TX}, ReadOnlySpan{TY}, AlternativeHypothesis, bool)"/>
    public static LinearRegressionResult Fit<TX, TY>(
        IReadOnlySeries<TX> x,
        IReadOnlySeries<TY> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        bool includeIntercept = true)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Fit(x.AsReadOnlySpan(), y.AsReadOnlySpan(), alternative, includeIntercept);
    }

    private static void ValidatePairs(int xLength, int yLength)
    {
        if (xLength != yLength || xLength < 2)
        {
            NumericsArgumentException.Throw("A fit needs two samples of equal length with at least two pairs.");
        }
    }

    // An origin too large for a double gives NaN, so that whatever depends on it is NaN too.
    private static double GetOrigin<T>(SampleCenter<T, double> center)
        where T : struct, INumberBase<T>
    {
        if (center.IsBelowResult)
        {
            return center.GetSmallDistance(center.Origin, T.Zero);
        }

        var origin = NumericsNumberHelper.ConvertInputChecked<T, double>(center.Origin);
        return double.IsFinite(origin) ? Math.ScaleB(origin, -center.Exponent) : double.NaN;
    }

    // Preserve the low bits of a large integer origin when the two origins nearly cancel in the intercept. This needs a
    // conversion from double, which the caller's own number type may not have.
    private static double GetOriginRemainder<T>(SampleCenter<T, double> center)
        where T : struct, INumberBase<T>
    {
        // GetOrigin keeps as many digits of a small decimal origin as the slope has.
        if (NumericsNumberHelper.ConvertsExactlyToDouble<T>() || T.IsZero(center.Origin) || center.IsBelowResult)
        {
            return 0;
        }

        var origin = NumericsNumberHelper.ConvertInputChecked<T, double>(center.Origin);
        if (double.IsFinite(origin) && !INumberConversion<double>.ToSaturating<T>(origin, out _))
        {
            // A custom type may only convert in one direction. Recover the low bits if it supplies
            // exact units, or keep its rounded origin and the differences measured in its own type.
            var rest = ExactUnits<T>.IsExact ? ExactUnits.Subtract(center.Origin, origin, 1.0) : 0.0;
            return Math.ScaleB(rest, -center.Exponent);
        }

        return Math.ScaleB(NumericsNumberHelper.GetDistance(center.Origin, origin, 1.0), -center.Exponent);
    }

#pragma warning restore RS0026
}
