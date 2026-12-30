// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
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
    // The largest last step, relative to the residuals. Most fits meet it in two or three steps.
    private const double LargestRest = 1e-12;

    // If the steps no longer get shorter, the last one must be at most this share of the first.
    private const double LargestLastStep = 1e-9;

    private const int LargestCount = 50;

    /// <summary>Fits the model.</summary>
    /// <param name="spec">A Gaussian model without varying coefficients. It can have an offset.</param>
    /// <param name="covariance">The covariance of the errors. Its rows must have the order of the design. Only their number
    /// is checked, so rows in another order give wrong numbers and no error.</param>
    /// <param name="scale">Whether the covariance is known in full or only up to a common factor.</param>
    /// <param name="cancellationToken">Stops the fit between its steps.</param>
    /// <returns>
    /// The fit, <see cref="MissingData"/> or <see cref="RankDeficient"/>. No row and no column is dropped. The result is
    /// <see cref="NotConverged"/> if rounding prevents a reliable fit.
    /// </returns>
    /// <remarks>
    /// The covariance does not change which columns are combinations of others. So <see cref="RankDeficient.AliasedColumn"/>
    /// follows the rule of <see cref="DesignRank.Find"/>, as in <see cref="GeneralizedLinearModel.FitGaussian"/>. If the
    /// variances are so unequal that rounding hides a column, no column is named.
    /// </remarks>
    /// <exception cref="ArgumentException">The response is not Gaussian, a coefficient varies by group, or the covariance has
    /// another number of rows than the design.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scale"/> is not a named value.</exception>
    /// <exception cref="OverflowException">An adjusted response, a coefficient or a fitted mean is outside the range of a
    /// double, or the variances are too unequal for one.</exception>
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
        var columns = CenteredColumns.Create(spec.Design, covariance.Deviations);
        var whitened = columns.Whiten(covariance, out var exponents);
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>(whitened, [columns.RowCount, columns.Count]),
            pivotColumns: true);
        if (!qr.HasFullRank())
        {
            return new RankDeficient();
        }

        return Solve(spec, response, covariance, columns, whitened, exponents, qr, cancellationToken)
            .Then<GeneralizedLeastSquaresFit>(solution =>
                new GeneralizedLeastSquaresFit(spec, covariance, scale, solution, GetFactor(qr, columns, exponents)));
    }

    // Each step fits the residuals of the coefficients so far. The residuals come from the original rows with about 32 digits,
    // and only then are they whitened. So the digits that the first step lost come back, and the solution does not depend on
    // the size of the response or of a predictor. See section 7 of Golub and Wilkinson (1966),
    // https://doi.org/10.1007/BF02166032.
    private static FitResult<GlsSolution> Solve(RegressionSpec spec, GaussianResponse response,
        ObservationCovariance covariance, CenteredColumns columns, double[] whitened, int[] exponents, QrFactorization qr,
        CancellationToken cancellationToken)
    {
        var (n, p) = (columns.RowCount, columns.Count);
        var adjusted = new DoublePair[n];
        for (var i = 0; i < n; i++)
        {
            var (difference, removed) = GeneralizedLinearModel.SubtractOffset(response.Values[i], spec.OffsetAt(i));
            adjusted[i] = double.IsFinite(difference) ? new DoublePair(difference, removed)
                : throw new OverflowException($"The adjusted response overflowed at row {i}.");
        }

        // The unit of the response, a power of two. All these numbers are divided by it.
        var unit = GetExponent(adjusted);
        for (var i = 0; i < n; i++)
        {
            adjusted[i] = adjusted[i].Scale(-unit);
        }

        var coefficients = new DoublePair[p];
        var residuals = (DoublePair[])adjusted.Clone();
        var means = new DoublePair[n];
        var white = WhitenResiduals(residuals, covariance, out var exponent);
        var (first, secondLast, last) = (default(Scaled), default(Scaled), default(Scaled));
        for (var iteration = 1; iteration <= LargestCount; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var step = qr.Solve(white);
            var length = GetLength(whitened, step, exponent);
            for (var j = 0; j < p; j++)
            {
                coefficients[j] += new DoublePair(step[j]).Scale(exponent - exponents[j]);
            }

            for (var i = 0; i < n; i++)
            {
                means[i] = columns.Evaluate(i, coefficients);
                residuals[i] = adjusted[i] - means[i];
            }

            white = WhitenResiduals(residuals, covariance, out exponent);
            var size = new Scaled(DenseMatrix.Norm(white), exponent);
            var isDone = length.Value == 0 || size.Value == 0 || (iteration > 1 && length.Ratio(size) <= LargestRest);

            // In an exact fit the residuals are only rounding, so the steps stop getting shorter and never meet that test.
            // Compare each step with the second last one, because rounding can move the coefficients back and forth.
            if (!isDone && iteration > 2 && !(length.Ratio(secondLast) <= 0.5))
            {
                if (!(length.Ratio(first) <= LargestLastStep))
                {
                    return new NotConverged(iteration);
                }

                isDone = true;
            }

            if (isDone)
            {
                return new GlsSolution(iteration)
                {
                    Coefficients = columns.Restore(coefficients, unit),
                    Means = means,
                    Residuals = residuals,
                    White = white,
                    Unit = unit,
                    WhiteExponent = unit + exponent - covariance.Exponent,
                };
            }

            first = iteration == 1 ? length : first;
            (secondLast, last) = (last, length);
        }

        return new NotConverged(LargestCount);
    }

    // The length of the change in the whitened fitted values.
    private static Scaled GetLength(double[] whitened, double[] step, int exponent)
    {
        var changes = new double[whitened.Length / step.Length];
        for (var i = 0; i < changes.Length; i++)
        {
            changes[i] = PinnedPrimitives.Dot<double>(whitened.AsSpan(i * step.Length, step.Length), step);
        }

        return new Scaled(DenseMatrix.Norm(changes), exponent);
    }

    // Returns the whitened residuals, divided by two to the power of the exponent.
    private static double[] WhitenResiduals(DoublePair[] residuals, ObservationCovariance covariance, out int exponent)
    {
        exponent = GetExponent(residuals);
        var values = new double[residuals.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = residuals[i].Scale(-exponent).High;
        }

        covariance.Whiten(values);
        CheckRange(values);
        return values;
    }

    internal static void CheckRange(double[] whitened)
    {
        if (!VectorKernels.AllFinite(whitened))
        {
            throw new OverflowException("The variances of the errors are too unequal for the range of a double.");
        }
    }

    private static int GetExponent(DoublePair[] values)
    {
        var largest = 0.0;
        foreach (var value in values)
        {
            largest = Math.Max(largest, Math.Abs(value.High));
        }

        return largest == 0 ? 0 : Math.ILogB(largest);
    }

    // For the whitened design A P = Q R, the matrix P R⁻¹ is a square root of the inverse of Aᵀ A. Its rows belong to the
    // coefficients of the scaled and centered columns. Change them to those of the original columns.
    private static Scaled[] GetFactor(QrFactorization qr, CenteredColumns columns, int[] exponents)
    {
        var p = columns.Count;
        var factor = new double[checked(p * p)];
        var solution = new double[p];
        for (var j = 0; j < p; j++)
        {
            Array.Clear(solution);
            solution[j] = 1;
            qr.SolveR(solution);
            for (var k = 0; k < p; k++)
            {
                factor[qr.ColumnPermutation[k] * p + j] = solution[k];
            }
        }

        return columns.RestoreFactor(factor, exponents);
    }
}
