// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Fits a linear model whose errors have a covariance that the caller knows.</summary>
/// <remarks>
/// <para>
/// Ordinary least squares takes the errors as independent and equally variable. If they are not, its usual standard errors
/// are wrong, and other coefficients use the data better. This fit takes the covariance of the errors into account, so its
/// coefficients differ from the ordinary ones. <see cref="RegressionFit.WithErrors"/> is another remedy. It needs no
/// covariance, keeps the ordinary coefficients and changes only their standard errors.
/// </para>
/// <para>
/// The estimates minimize <c>(y − Xb)ᵀ Σ⁻¹ (y − Xb)</c>, where Σ is the covariance and y is the response less any offset. See
/// <see href="https://doi.org/10.1017/S0370164600014346">Aitken (1936)</see>. For a factor <c>Σ = L Lᵀ</c>, multiplying y and
/// X by <c>L⁻¹</c> gives a problem with independent errors of equal variance, which least squares solves. That is called
/// whitening.
/// </para>
/// </remarks>
public static class GeneralizedLeastSquares
{
    // The largest last step, relative to the residuals and also in standard deviations of the errors.
    private const double LargestRest = 1e-12;

    // The sum of the terms of a row is right to about this many bits of the largest one.
    private const int DigitBits = 100;

    // A residual can be only rounding if it is smaller than the largest term of its row by this many bits. Rounding in the
    // coefficients adds to that in the sum.
    private const int RoundingBits = 94;

    // Rounding in a coefficient does not matter if it changes a mean by less than the largest response by this many bits.
    private const int SmallBits = 40;

    private const int LargestCount = 50;

    /// <summary>Fits the model.</summary>
    /// <param name="spec">A Gaussian model without varying coefficients. It can have an offset.</param>
    /// <param name="covariance">The covariance of the errors. Its rows must have the order of the design. Only their number
    /// is checked, so rows in another order give wrong numbers and no error.</param>
    /// <param name="scale">Whether the covariance is known in full or only up to a common factor.</param>
    /// <param name="cancellationToken">Stops the fit between its steps.</param>
    /// <returns>
    /// The fit, <see cref="MissingData"/> or <see cref="RankDeficient"/>. No row and no column is dropped. The result is
    /// <see cref="NotConverged"/> if rounding prevents a reliable fit. That takes a residual or a term of the model that is
    /// more than about 1e24 standard deviations of its error, or a column whose values differ as much in size.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The calculation has about 32 digits. If the coefficients give every response exactly, all residuals are zero. That is
    /// proved with whole numbers, and not with a limit that could hide a small residual. If a coefficient such as 1/3 has no
    /// exact double, every row must instead agree to about 28 digits.
    /// </para>
    /// <para>
    /// The covariance does not change which columns are combinations of others. So <see cref="RankDeficient.AliasedColumn"/>
    /// follows the rule of <see cref="DesignRank.Find"/>, as in <see cref="GeneralizedLinearModel.FitGaussian"/>. If the
    /// variances are so unequal that rounding hides a column, no column is named.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The response is not Gaussian, a coefficient varies by group, or the covariance has
    /// another number of rows than the design.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scale"/> is not a named value.</exception>
    /// <exception cref="OverflowException">An adjusted response, a coefficient or a fitted mean is outside the range of a
    /// double.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    /// <example>
    /// The errors of neighboring rows are correlated. Ordinary least squares gives a slope of 1.46 for these data.
    /// <code language="csharp">
    /// using Axiotypic.Numerics.LinearAlgebra;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// var design = new DesignMatrixBuilder().Intercept().Continuous("hours", [0d, 1, 2, 4]).Build();
    /// var spec = new RegressionSpec(design, Response.Gaussian([1d, 3, 4, 7]), Link.Identity);
    /// var errors = new NumericMatrix&lt;double&gt;([[4d, 2, 0, 0], [2, 5, 2, 0], [0, 2, 2, 1], [0, 0, 1, 3]]);
    /// var covariance = ObservationCovariance.Full(errors.AsReadOnlyTensorSpan());
    /// var fit = GeneralizedLeastSquares.Fit(spec, covariance, CovarianceScale.Known).GetFitOrThrow();
    /// double slope = fit.Coefficients[1];    // 134 / 85, about 1.58
    /// double error = fit.StandardErrors[1];  // sqrt(29 / 85), about 0.58
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Numerics.LinearAlgebra
    /// open Axiotypic.Statistics.Modeling
    /// open Axiotypic.Statistics.Regression
    ///
    /// let hours = ReadOnlySpan [| 0.; 1.; 2.; 4. |]
    /// let design = DesignMatrixBuilder().Intercept().Continuous("hours", hours).Build()
    /// let spec = RegressionSpec(design, Response.Gaussian(ReadOnlySpan [| 1.; 3.; 4.; 7. |]), Link.Identity)
    /// let errors = NumericMatrix [| [| 4.; 2.; 0.; 0. |]; [| 2.; 5.; 2.; 0. |]; [| 0.; 2.; 2.; 1. |]; [| 0.; 0.; 1.; 3. |] |]
    /// let view = errors.AsReadOnlyTensorSpan()
    /// let covariance = ObservationCovariance.Full &amp;view
    /// let fit = GeneralizedLeastSquares.Fit(spec, covariance, CovarianceScale.Known).GetFitOrThrow()
    /// let slope = fit.Coefficients[1] // 134 / 85, about 1.58
    /// </code>
    /// </example>
    public static FitResult<GeneralizedLeastSquaresFit> Fit(RegressionSpec spec, ObservationCovariance covariance,
        CovarianceScale scale, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(covariance);
        if (!Enum.IsDefined(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale));
        }

        GeneralizedLinearModel.RequireFixedEffects(spec);
        if (spec.Response is not GaussianResponse response)
        {
            throw new ArgumentException("Supply a Gaussian response with the identity link.", nameof(spec));
        }

        if (covariance.RowCount != spec.Design.RowCount)
        {
            throw new ArgumentException($"The covariance has {covariance.RowCount} rows, and the design has " +
                $"{spec.Design.RowCount}.", nameof(covariance));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (spec.Missing.Count != 0)
        {
            return new MissingData(spec.Missing);
        }

        if (spec.Design.ColumnCount > spec.Design.RowCount)
        {
            return new RankDeficient();
        }

        if (DesignRank.Find(spec.Design).AliasedColumns is [var column, ..])
        {
            return new RankDeficient { AliasedColumn = column };
        }

        cancellationToken.ThrowIfCancellationRequested();
        var columns = CenteredColumns.Create(spec.Design, covariance);
        if (PairQr.Create(columns.Whiten(covariance)) is not { } qr)
        {
            return new RankDeficient();
        }

        cancellationToken.ThrowIfCancellationRequested();
        var factor = qr.Invert();
        columns.Restore(factor);
        var result = Solve(spec, response, covariance, scale, columns, qr, factor, false, cancellationToken) ??
            Solve(spec, response, covariance, scale, columns, qr, factor, true, cancellationToken)!.Value;
        return result.Then<GeneralizedLeastSquaresFit>(solution =>
            new GeneralizedLeastSquaresFit(spec, covariance, scale, solution, factor));
    }

    // Each step fits the residuals of the coefficients so far. The residuals come from the original rows, and only then are they
    // whitened. So a row that is far more precise than the others keeps its digits. See section 7 of Golub and Wilkinson (1966),
    // https://doi.org/10.1007/BF02166032.
    //
    // The terms of a row can be so large, in standard deviations of its error, that even their rounding could matter. The result
    // is then null, unless the caller asks for residuals that round only the sum of the terms. Those take far longer.
    private static FitResult<GlsSolution>? Solve(RegressionSpec spec, GaussianResponse response,
        ObservationCovariance covariance, CovarianceScale scale, CenteredColumns columns, PairQr qr,
        WidePair[] factor, bool exactly, CancellationToken cancellationToken)
    {
        var (n, p) = (columns.RowCount, columns.Count);
        var adjusted = new WidePair[n];
        for (var i = 0; i < n; i++)
        {
            var (difference, removed) = GeneralizedLinearModel.SubtractOffset(response.Values[i], spec.OffsetAt(i));
            adjusted[i] = double.IsFinite(difference) ? WidePair.From(new DoublePair(difference, removed))
                : throw new OverflowException($"The adjusted response overflowed at row {i}.");
        }

        var coefficients = new WidePair[p];
        var residuals = (WidePair[])adjusted.Clone();
        var sizes = new WidePair[n];

        // The change of each coefficient for an error of one standard deviation is at most its standard error.
        var errors = new WidePair[p];
        for (var j = 0; j < p; j++)
        {
            var norm = new ScaledNorm();
            foreach (var value in factor.AsSpan(j * p, p))
            {
                norm.Add(new Scaled(value.Value.High, value.Exponent));
            }

            errors[j] = WidePair.From(new DoublePair(norm.Length.Value), norm.Length.Exponent);
        }

        var white = Whiten(residuals, covariance);
        var (secondLast, last) = (default(Scaled), default(Scaled));
        for (var iteration = 1; iteration <= LargestCount; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var before = white.Copy();
            var step = qr.Solve(white);
            var length = before.MeasureDifference(white);
            for (var j = 0; j < p; j++)
            {
                coefficients[j] += step[j];
            }

            for (var i = 0; i < n; i++)
            {
                if (exactly)
                {
                    residuals[i] = sizes[i] =
                        columns.SubtractExactly(i, coefficients, response.Values[i], spec.OffsetAt(i));
                }
                else
                {
                    residuals[i] = adjusted[i] - columns.Evaluate(i, coefficients, out sizes[i]);
                }
            }

            var restored = (WidePair[])coefficients.Clone();
            columns.Restore(restored);
            var rounding = MeasureRounding(sizes, covariance);
            if (FindExact(spec, response, adjusted, restored, Array.ConvertAll(errors, error => error * rounding)) is { } exact)
            {
                Array.Clear(residuals);
                return new GlsSolution(iteration, exact, adjusted, residuals, Whiten(residuals, covariance));
            }

            white = Whiten(residuals, covariance);
            var whole = white.Measure(0);
            var isDone = length.Value == 0 ||
                (iteration > 1 && length.Ratio(whole) <= LargestRest && length.Restore() <= LargestRest);

            // The steps stop getting shorter if the residuals are many orders of magnitude larger than the errors should be.
            if (isDone || (iteration > 2 && !(length.Ratio(secondLast) <= 0.5)))
            {
                // The last step and the rounding of the rows show how far an estimate can still be from the solution. The unit is
                // the standard deviation of an error. An estimate then moves by at most as many of its standard errors.
                var unit = scale == CovarianceScale.Known ? new Scaled(1, 0)
                    : whole with { Value = whole.Value / Math.Sqrt(Math.Max(1, n - p)) };
                if (!(new Scaled(rounding.Value.High, rounding.Exponent).Ratio(unit) <= RegressionRounding.Unfinished))
                {
                    if (exactly)
                    {
                        return new NotConverged(iteration);
                    }

                    return null;
                }

                return length.Ratio(unit) <= RegressionRounding.Unfinished
                    ? new GlsSolution(iteration, Round(restored), adjusted, residuals, white) : new NotConverged(iteration);
            }

            (secondLast, last) = (last, length);
        }

        return new NotConverged(LargestCount);
    }

    // Gets the length of the rounding errors of the residuals, in standard deviations. A term can be far larger than the
    // residual, for example if a column has values of 1e60 and of 1.
    private static WidePair MeasureRounding(WidePair[] sizes, ObservationCovariance covariance)
    {
        var norm = new ScaledNorm();
        for (var i = 0; i < sizes.Length; i++)
        {
            var size = sizes[i] / covariance.GetDeviation(i);
            norm.Add(new Scaled(size.Value.High, size.Exponent - DigitBits + covariance.GrowthBits));
        }

        return WidePair.From(new DoublePair(norm.Length.Value), norm.Length.Exponent);
    }

    // The solution is unique, so coefficients that give every row exactly are the solution. This returns them, or null if there
    // are none. No fixed limit can replace this, because a real residual can be far smaller than any rounding of the response.
    private static double[]? FindExact(RegressionSpec spec, GaussianResponse response, WidePair[] adjusted,
        WidePair[] coefficients, WidePair[] rounding)
    {
        // Rounding leaves a tiny number in place of a zero.
        var candidates = new WidePair[coefficients.Length];
        for (var j = 0; j < candidates.Length; j++)
        {
            candidates[j] = coefficients[j].CompareMagnitude(rounding[j]) <= 0 ? default : coefficients[j];
        }

        var rounded = Array.ConvertAll(candidates, value => value.Restore());
        return VectorKernels.AllFinite(rounded) &&
            (IsExact(spec, response, rounded) || HasOnlyRounding(spec.Design, adjusted, candidates, rounding)) ? rounded : null;
    }

    // Uses whole numbers of any size, so no digit is lost. Most fits fail at the first row.
    private static bool IsExact(RegressionSpec spec, GaussianResponse response, double[] coefficients)
    {
        for (var i = 0; i < response.Values.Length; i++)
        {
            var sum = default(ExactProductSum);
            sum.AddProduct(response.Values[i], 1);
            sum.AddProduct(-spec.OffsetAt(i), 1);
            var row = spec.Design.RowSpan(i);
            for (var j = 0; j < row.Length; j++)
            {
                sum.AddProduct(-row[j], coefficients[j]);
            }

            if (sum.Sign != 0)
            {
                return false;
            }
        }

        return true;
    }

    // An exact slope such as 1/3 is not a double. Then every row must agree to about 28 digits of its own largest term, and
    // rounding in a coefficient must not matter next to the responses.
    private static bool HasOnlyRounding(DesignMatrix design, WidePair[] adjusted, WidePair[] coefficients, WidePair[] rounding)
    {
        var (response, change) = (default(WidePair), default(WidePair));
        for (var i = 0; i < adjusted.Length; i++)
        {
            var row = design.RowSpan(i);
            var (sum, size) = (adjusted[i], adjusted[i]);
            for (var j = 0; j < row.Length; j++)
            {
                var term = WidePair.From(row[j]) * coefficients[j];
                sum -= term;
                size = size.GetLarger(term);
                change = change.GetLarger(WidePair.From(row[j]) * rounding[j]);
            }

            if (!sum.IsZero && sum.Exponent > size.Exponent - RoundingBits)
            {
                return false;
            }

            response = response.GetLarger(adjusted[i]);
        }

        return response.IsZero || change.IsZero || change.Exponent <= response.Exponent - SmallBits;
    }

    private static PairColumns Whiten(WidePair[] residuals, ObservationCovariance covariance)
    {
        // Divide each row by its standard deviation before the rows share an exponent. A response that is far smaller than the
        // others can still be many standard deviations long.
        var values = new WidePair[residuals.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = residuals[i] / covariance.GetDeviation(i);
        }

        var result = new PairColumns(values.Length, 1);
        result.Set(0, values);
        covariance.RemoveCorrelations(result);
        return result;
    }

    private static double[] Round(WidePair[] coefficients)
    {
        var result = Array.ConvertAll(coefficients, value => value.Restore());
        return VectorKernels.AllFinite(result) ? result : throw new OverflowException("A coefficient overflowed.");
    }
}
