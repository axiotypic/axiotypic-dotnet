// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The estimates of a fit with standard errors, tests and intervals from another method.</summary>
/// <remarks>
/// <para>
/// The calculation uses the variation in the observed residuals. For grouped errors the independent
/// units are groups. The estimated uncertainty can increase or decrease. The coefficients, fitted means
/// and residuals are unchanged.
/// </para>
/// <see cref="RegressionFit.WithErrors"/> creates it. The covariance, the degrees of freedom and the name always belong to
/// the same method. The object holds no training rows, apart from those that the fit itself holds.
/// </remarks>
/// <example>
/// In F#, unpack the two limits with a struct tuple. HC3 allows unequal variances across independent
/// rows. The estimated slope is still 1.7. Only its uncertainty and the tests based on it change.
/// <code language="fsharp">
/// open Axiotypic.DataFrames
/// open Axiotypic.Statistics.Modeling
/// open Axiotypic.Statistics.Regression
/// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
///
/// let x = Series.Create([| 1.; 2.; 3.; 4.; 5. |], name = "x")
/// let y = Series.Create([| 2.; 2.; 4.; 5.; 9. |], name = "score")
/// let spec = Gaussian(y).On(Intercept + Effect x)
/// let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()
/// let robust = fit.WithErrors(ErrorMethod.UnequalVariance())
/// let slope = robust.GetCoefficientTest 1
/// let struct (low, high) = slope.GetConfidenceInterval(level = 0.95)
/// </code>
/// </example>
public sealed class RobustInference : IContentSource
{
    private readonly RegressionFit _fit;
    private readonly double[] _parts;
    private readonly int _width;
    private readonly double[] _covariance;

    private readonly RoundingLimit _limit;

    // The smallest error to accept, as a part of the length that GetMovable returns for the same function.
    private readonly double _smallest;
    private readonly double[] _movements;

    internal RobustInference(RegressionFit fit, ErrorMethod method)
    {
        _fit = fit;
        Method = method;
        var scores = new FitScores(fit);
        var (parts, degreesOfFreedom, movements) = method.GetParts(scores);
        DegreesOfFreedom = degreesOfFreedom;
        var p = fit.Rank;
        var count = parts.Length / p;
        if (!TensorPrimitives.IsFiniteAll<double>(parts))
        {
            throw new InvalidOperationException($"The {method.Name} errors are too large for a double.");
        }

        // MᵀM = RᵀR, so the triangle can replace a longer M.
        _parts = RoundingLimit.Triangle(parts, p);
        _limit = new RoundingLimit(scores);

        // The fit compares the movement with the usual errors, which pool all rows. An error that depends on a few rows with
        // little variance can be far smaller, and the same movement then matters more. The tests of a count model lose less
        // than the limit even if the counts are near 2³¹, the largest that a response can hold.
        _smallest = fit is GaussianFit gaussian ? gaussian.Movement / RegressionFit.LargestMovement : 0;
        _movements = movements is null || _smallest == 0 ? [] : RoundingLimit.Triangle(movements, p);
        _width = Math.Min(count, p);

        var rows = new double[checked(p * _width)];
        var weights = new double[p];
        for (var i = 0; i < p; i++)
        {
            weights[i] = 1;
            _ = EstimateRow(weights, rows.AsSpan(i * _width, _width));
            weights[i] = 0;
        }

        _covariance = CoefficientFactor.GetCovariance(rows, p);
    }

    /// <summary>Gets the method used to estimate uncertainty, including any leverage correction or grouping.</summary>
    public ErrorMethod Method { get; }

    /// <summary>Gets the degrees of freedom of a t test, or null if the tests use a normal distribution.</summary>
    public int? DegreesOfFreedom { get; }

    /// <summary>Gets the coefficient covariance in schema order.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance, [_fit.Rank, _fit.Rank]);

    /// <summary>Tests one coefficient against zero.</summary>
    /// <param name="index">The position of the coefficient in the schema.</param>
    /// <exception cref="InvalidOperationException">The method leaves nothing to estimate this error from, or
    /// rounding could change the test.</exception>
    public RobustTest GetCoefficientTest(int index) => Test(Contrast.ForColumn(_fit.Schema.Columns[index]), 0, 0);

    /// <summary>Tests each row of a contrast against zero, on its own.</summary>
    /// <param name="contrast">Linear functions of the coefficients, from the schema of the fit.</param>
    /// <exception cref="ArgumentException">The contrast is from another schema.</exception>
    /// <exception cref="InvalidOperationException">The method leaves nothing to estimate an error from, or rounding could
    /// change a test.</exception>
    public IReadOnlyList<RobustTest> Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        _fit.CheckContrast(contrast, nameof(contrast));
        return Enumerable.Range(0, contrast.RowCount).Select(row => Test(contrast, row, 0)).ToImmutableArray();
    }

    /// <summary>Tests one linear restriction against the value that it gives.</summary>
    /// <param name="hypothesis">A single nonzero row and its target.</param>
    /// <exception cref="ArgumentException">There is more than one row, the row is zero or it is from another schema.</exception>
    /// <exception cref="InvalidOperationException">The method leaves nothing to estimate this error from, or
    /// rounding could change the test.</exception>
    public RobustTest TTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        if (hypothesis.Contrast.RowCount != 1 || hypothesis.Contrast.RowSpan(0).IndexOfAnyExcept(0d) < 0)
        {
            throw new ArgumentException("Supply one nonzero contrast row.", nameof(hypothesis));
        }

        _fit.CheckContrast(hypothesis.Contrast, nameof(hypothesis));
        return Test(hypothesis.Contrast, 0, hypothesis.Target[0]);
    }

    /// <summary>Tests several independent restrictions together.</summary>
    /// <remarks>One restriction gives the square of the corresponding t or z statistic and the same p-value.</remarks>
    /// <param name="hypothesis">One target per independent row. When degrees of freedom are reported, they also
    /// limit the number of restrictions.</param>
    /// <exception cref="ArgumentException">The restrictions are dependent, there are too many for the method, or they are
    /// from another schema.</exception>
    /// <exception cref="InvalidOperationException">The method leaves nothing to estimate an error from, or rounding could
    /// change a test.</exception>
    public RobustWaldTest WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        _fit.CheckContrast(hypothesis.Contrast, nameof(hypothesis));
        var count = hypothesis.Contrast.RowCount;
        var most = Math.Min(_width, DegreesOfFreedom ?? _width);
        if (count > most)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The {Method.Name} errors can test at most {most} restrictions together, not {count}."), nameof(hypothesis));
        }

        var restrictions = RegressionFit.KeepInRange(hypothesis, count > 1 ? MeasureTerms(hypothesis.Contrast) : []);

        // The statistic divides each restriction by its error, and the rounding that it carries grows as much.
        var tolerance = 1e-10;
        var errors = new double[count];
        for (var i = 0; i < count; i++)
        {
            var (_, error, limit) = EstimateError(restrictions.Contrast.RowSpan(i), Quote(hypothesis.Contrast.Labels[i]));
            tolerance = Math.Max(tolerance, limit / error);
            errors[i] = error;
        }

        AllowForErrors(restrictions.Sizes, errors, tolerance);
        var sum = RegressionFit.WaldStatistic(restrictions, _width, EstimateRow, tolerance) ??
            throw new ArgumentException($"The restrictions are dependent, or the {Method.Name} errors cannot tell them " +
                "apart. " + RegressionFit.OriginAdvice, nameof(hypothesis));
        if (count > 1 && !(GetSmallestRatio(restrictions.Contrast) >= _smallest))
        {
            throw LostDigits("the joint test");
        }

        if (DegreesOfFreedom is not int degrees)
        {
            return new RobustWaldTest(sum, count, null, 1, Method.Name);
        }

        var (denominator, scaling) = Method.GetJointReference(degrees, count);
        return new RobustWaldTest(sum, count, denominator, scaling, Method.Name);
    }

    /// <summary>Calculates an interval for the mean of each new row of a Gaussian fit.</summary>
    /// <remarks>
    /// Each interval is for one row alone. There are no intervals for new observations, because these methods do not say
    /// what the variance of a new row is.
    /// </remarks>
    /// <param name="rows">Rows that the schema of the fit has encoded.</param>
    /// <param name="offset">The known part of each mean, if the fit has an offset.</param>
    /// <param name="level">The confidence level, between 0 and 1.</param>
    /// <exception cref="InvalidOperationException">The fit is not Gaussian, the method leaves nothing to estimate an
    /// error from, or rounding could change an interval.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public FittedInterval[] GetConfidenceIntervals(DesignMatrix rows, Offset? offset = null, double level = 0.95)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (_fit is not GaussianFit)
        {
            throw new InvalidOperationException("Intervals for means need a Gaussian fit.");
        }

        StudentTInference.ValidateLevel(level);

        var means = _fit.PredictMean(rows, offset);
        var critical = StudentTInference.GetCentralQuantile(MarginalEstimate.Reference(DegreesOfFreedom), level);
        return Array.ConvertAll(Enumerable.Range(0, means.Length).ToArray(), i =>
        {
            if (double.IsNaN(means[i]))
            {
                return new FittedInterval(double.NaN, double.NaN, double.NaN);
            }

            var (_, error, _) = EstimateError(rows.RowSpan(i), $"row {i.ToString(CultureInfo.InvariantCulture)}");
            var (lower, upper) = StudentTInference.GetCentralInterval(means[i], error, critical);
            return new FittedInterval(means[i], lower, upper);
        });
    }

    /// <summary>Makes a table with a row for each coefficient.</summary>
    /// <returns>A frame with the columns <c>term</c>, <c>estimate</c>, <c>standardError</c>, <c>statistic</c>,
    /// <c>degreesOfFreedom</c>, <c>pValue</c>, <c>lower</c>, <c>upper</c> and <c>method</c>. The degrees of freedom are
    /// infinite for a normal distribution.</returns>
    /// <param name="level">The confidence level of the limits, between 0 and 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    /// <exception cref="InvalidOperationException">The method leaves nothing to estimate an error from, or rounding could
    /// change a test.</exception>
    public ReadOnlyDataFrame ToDataFrame(double level = 0.95)
    {
        var tests = Enumerable.Range(0, _fit.Rank).Select(GetCoefficientTest).ToArray();
        var limits = Array.ConvertAll(tests, test => test.GetConfidenceInterval(level));
        return ReadOnlyDataFrame.Create(
        [
            Text("term", test => test.Label),
            Number("estimate", test => test.Estimate),
            Number("standardError", test => test.StandardError),
            Number("statistic", test => test.Statistic),
            Number("degreesOfFreedom", test => test.DegreesOfFreedom ?? double.PositiveInfinity),
            Number("pValue", test => test.PValue),
            ReadOnlySeries.Create(Array.ConvertAll(limits, limit => limit.Lower), name: "lower"),
            ReadOnlySeries.Create(Array.ConvertAll(limits, limit => limit.Upper), name: "upper"),
            Text("method", test => test.Method),
        ]);

        ReadOnlySeries Text(string name, Converter<RobustTest, string> value) =>
            ReadOnlySeries.Create(Array.ConvertAll(tests, value), name: name);

        ReadOnlySeries Number(string name, Converter<RobustTest, double> value) =>
            ReadOnlySeries.Create(Array.ConvertAll(tests, value), name: name);
    }

    /// <summary>Describes the coefficients as a table, with the standard errors, tests and 95% intervals of this method.</summary>
    /// <remarks>
    /// The notes give the number of rows, the residual degrees of freedom of the fit and the name of the method. If the method
    /// refuses a test, its row has only the estimate and a warning gives the reason.
    /// </remarks>
    /// <param name="options">The culture and the number of digits. The table shows every coefficient, whatever
    /// <see cref="ContentOptions.MaxRows"/> says.</param>
    public RichContent ToContent(ContentOptions options) => FitContent.Describe(this, _fit, options);

    /// <summary>Writes the table from <see cref="ToContent"/> as text, in the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    private RobustTest Test(Contrast contrast, int row, double target)
    {
        var label = contrast.Labels[row];
        var (estimate, error, _) = EstimateError(contrast.RowSpan(row), Quote(label));
        return new RobustTest(label, estimate, error, target, DegreesOfFreedom, Method.Name);
    }

    private static string Quote(string label) => $"'{MessageText.Describe(label)}'";

    private (double Estimate, double Error, double Limit) EstimateError(ReadOnlySpan<double> weights, string what)
    {
        var usual = new double[_fit.Rank];
        var estimate = _fit.EstimateRow(weights, usual);
        var factor = new double[_width];
        Transform(usual, factor);
        var error = Length(factor);
        var limit = _limit.Get(usual);
        if (weights.IndexOfAnyExcept(0d) < 0)
        {
            return (estimate, error, limit);
        }

        if (error <= limit)
        {
            throw new InvalidOperationException(
                $"The {Method.Name} error of {what} cannot be estimated. The residuals that it depends on add up to zero, apart from rounding, as they do for a category that only one group or one row has.");
        }

        if (!(error >= _smallest * Length(GetMovable(usual))))
        {
            throw LostDigits($"the test of {what}");
        }

        return (estimate, error, limit);
    }

    private InvalidOperationException LostDigits(string what) => new($"Rounding could change {what} with {Method.Name} " +
        "errors. The fitted values add up from terms that are far larger than the residuals that those errors depend on. " +
        RegressionFit.OriginAdvice + RegressionFit.RepeatAdvice);

    // A vector as long as the estimate and its error can move, if rounding moves the fitted values by one residual standard
    // deviation. The first part is for the estimate, and the second is for the error.
    private double[] GetMovable(ReadOnlySpan<double> usual)
    {
        var p = usual.Length;
        var movable = new double[p + _movements.Length / p];
        usual.CopyTo(movable);
        for (var k = p; k < movable.Length; k++)
        {
            movable[k] = PinnedPrimitives.Dot(_movements.AsSpan((k - p) * p, p), usual);
        }

        return movable;
    }

    // The smallest error that any combination of independent rows has, as a part of the length from GetMovable.
    private double GetSmallestRatio(Contrast contrast)
    {
        var p = _fit.Rank;
        var count = contrast.RowCount;
        var height = p + _movements.Length / p;
        var movable = new double[checked(count * height)];
        var usual = new double[p];
        for (var i = 0; i < count; i++)
        {
            _ = _fit.EstimateRow(contrast.RowSpan(i), usual);
            var row = GetMovable(usual);
            PinnedPrimitives.Divide(row, Length(row), movable.AsSpan(i * height, height));
        }

        // Each column of Q belongs to a combination of the rows. The lengths of the combinations are one, and they are at
        // right angles. The first p numbers of a column are the usual factor of its combination.
        var q = QrFactorization.Create(new ReadOnlyTensorSpan<double>(movable, [height, count], [1, height]), pivotColumns: true).CopyQ();
        var errors = new double[checked(_width * count)];
        var factor = new double[_width];
        for (var j = 0; j < count; j++)
        {
            for (var i = 0; i < p; i++)
            {
                usual[i] = q[i * count + j];
            }

            Transform(usual, factor);
            for (var k = 0; k < _width; k++)
            {
                errors[k * count + j] = factor[k];
            }
        }

        return SvdFactorization.ComputeSingularValues(new ReadOnlyTensorSpan<double>(errors, [_width, count]))[^1];
    }

    private Scaled[] MeasureTerms(Contrast contrast)
    {
        // Transform adds a multiple of each column of the parts, so rounding in the usual factor of a row grows by the
        // lengths of the columns.
        var p = _fit.Rank;
        var scales = new double[p];
        for (var k = 0; k < _parts.Length; k++)
        {
            scales[k % p] = double.Hypot(scales[k % p], _parts[k]);
        }

        var sizes = new Scaled[contrast.RowCount];
        _fit.MeasureTerms(contrast, scales, sizes);
        return sizes;
    }

    // The size of a row is its error, or more if rounding in the terms of the row could exceed the limit for that error.
    private void AllowForErrors(Scaled[] sizes, double[] errors, double tolerance)
    {
        var share = RegressionFit.GetRoundingLimit(errors.Length, _fit.Rank) / tolerance;
        for (var i = 0; i < sizes.Length; i++)
        {
            var error = new Scaled(errors[i], 0);
            var terms = new Scaled(sizes[i].Value * share, sizes[i].Exponent);
            sizes[i] = terms.Ratio(error) > 1 ? terms : error;
        }
    }

    private double EstimateRow(ReadOnlySpan<double> weights, Span<double> factor)
    {
        var usual = new double[_fit.Rank];
        var estimate = _fit.EstimateRow(weights, usual);
        Transform(usual, factor);
        return estimate;
    }

    private void Transform(ReadOnlySpan<double> usual, Span<double> factor)
    {
        for (var k = 0; k < factor.Length; k++)
        {
            factor[k] = PinnedPrimitives.Dot(_parts.AsSpan(k * usual.Length, usual.Length), usual);
        }
    }

    internal static double Length(ReadOnlySpan<double> vector)
    {
        var length = 0.0;
        foreach (var value in vector)
        {
            length = double.Hypot(length, value);
        }

        return length;
    }
}
