// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Conditioning;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>A straight-line trend whose intercept and slopes have a normal prior.</summary>
/// <remarks>
/// The trend at a feature row x is b₀ + b₁x₁ + b₂x₂ + …. Every vector and matrix here lists the intercept b₀ first, then
/// one slope per feature in the order of the feature columns. A coefficient with variance zero is fixed
/// at its mean. Use finite variances in squared coefficient units. For example, a prior standard
/// deviation of 3 for the slope means a slope variance of 9.
/// <para>
/// The coefficients refer to the features that the model is fitted to. After a standardizer in a pipeline, a slope is
/// the change in the trend for a one-standard-deviation increase in that feature, holding the others fixed.
/// The process around the trend can also change.
/// </para>
/// </remarks>
public sealed class LinearTrend
{
    private readonly double[] _mean;
    private readonly double[] _covariance;
    private readonly bool _hasMean;

    private LinearTrend(double[] mean, double[] covariance)
    {
        _mean = mean;
        _covariance = covariance;
        _hasMean = mean.AsSpan().ContainsAnyExcept(0.0);
    }

    /// <summary>Number of feature columns that the trend needs, one less than the number of coefficients.</summary>
    public int FeatureCount => _mean.Length - 1;

    /// <summary>Prior means of the intercept and then each slope.</summary>
    public ReadOnlySpan<double> Mean => _mean;

    /// <summary>Prior covariance matrix of the coefficients, with the intercept in the first row and column.</summary>
    /// <remarks>Diagonal entries are variances. Entry [0, 1] is the covariance of the intercept
    /// and first slope. With <see cref="GaussianProcessRegressors.UnknownScale"/>, multiply this matrix
    /// by the common variance to get the coefficient covariance conditional on that variance.</remarks>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance, [_mean.Length, _mean.Length]);

    /// <summary>Describes a trend whose coefficients are independent before the data are seen.</summary>
    /// <param name="means">Prior mean of the intercept, then of each slope.</param>
    /// <param name="variances">Prior variance of the intercept, then of each slope. Zero fixes a coefficient at its
    /// mean.</param>
    /// <returns>A trend that copies both inputs and has zero covariance between distinct coefficients.</returns>
    /// <remarks>For example, <c>LinearTrend.Independent([5, 2], [0, 9])</c> fixes the intercept at 5.
    /// With the fixed-scale model, the slope has prior mean 2 and standard deviation 3.</remarks>
    /// <exception cref="ArgumentException">There is no slope, the lengths differ or a mean is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A variance is negative or not finite.</exception>
    public static LinearTrend Independent(ReadOnlySpan<double> means, ReadOnlySpan<double> variances)
    {
        CheckMeans(means);
        if (variances.Length != means.Length)
        {
            throw new ArgumentException($"Supply one variance per coefficient, {means.Length} in all.", nameof(variances));
        }

        var covariance = new double[checked(means.Length * means.Length)];
        for (var i = 0; i < means.Length; i++)
        {
            if (!double.IsFinite(variances[i]) || variances[i] < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(variances),
                    $"The variance of coefficient {i} must be finite and nonnegative.");
            }

            covariance[i * (means.Length + 1)] = variances[i];
        }

        return new LinearTrend(means.ToArray(), covariance);
    }

    /// <summary>Describes a trend whose coefficients can be correlated before the data are seen.</summary>
    /// <param name="means">Prior mean of the intercept, then of each slope.</param>
    /// <param name="covariance">Prior covariance matrix in the same order. It must be symmetric and, within rounding,
    /// positive semidefinite. Every linear combination of the coefficients must have nonnegative variance.</param>
    /// <returns>A trend that copies the means and covariance.</returns>
    /// <example>
    /// The intercept and slope have variances 4 and 1. Their covariance is −1, so a higher
    /// intercept tends to go with a lower slope. At x = 1 the trend is their sum. Its variance
    /// is <c>4 + 1 + 2 × (−1) = 3</c>. A separate kernel adds another 1.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.GaussianProcesses;
    /// using Axiotypic.Statistics.GaussianProcesses;
    ///
    /// var covariance = Tensor.Create&lt;double&gt;([4, -1, -1, 1], [2, 2]);
    /// var trend = LinearTrend.Correlated([2, 1], covariance);
    /// var x = Tensor.Create&lt;double&gt;([1], [1, 1]);
    /// var kernel = Kernels.Exponential(variance: 1, lengthScale: 1);
    /// var model = GaussianProcessRegressors.Exact(kernel, noiseVariance: 1, trend: trend).Fit(x, [8.0]);
    /// var prediction = model.PredictLatent(x);
    /// Console.WriteLine(prediction.Mean[0]); // 3 + (4/5) × (8 - 3) = 7, up to rounding
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The covariance is null.</exception>
    /// <exception cref="ArgumentException">There is no slope, a mean is not finite, or the matrix has the wrong shape or
    /// is not a covariance matrix.</exception>
    public static LinearTrend Correlated(ReadOnlySpan<double> means, Tensor<double> covariance)
    {
        ArgumentNullException.ThrowIfNull(covariance);
        CheckMeans(means);
        var order = means.Length;
        if (covariance.Rank != 2 || covariance.Lengths[0] != order || covariance.Lengths[1] != order)
        {
            throw new ArgumentException($"Supply a {order} by {order} covariance matrix, one row per coefficient.",
                nameof(covariance));
        }

        if (!GaussianConditioning.IsCovariance(covariance.AsReadOnlyTensorSpan()))
        {
            throw new ArgumentException("The matrix must be finite, symmetric and positive semidefinite.",
                nameof(covariance));
        }

        var values = new double[checked(order * order)];
        covariance.FlattenTo(values);
        return new LinearTrend(means.ToArray(), values);
    }

    private static void CheckMeans(ReadOnlySpan<double> means)
    {
        if (means.Length < 2)
        {
            throw new ArgumentException("Supply the intercept and one slope per feature.", nameof(means));
        }

        if (!VectorKernels.AllFinite(means))
        {
            throw new ArgumentException("Every mean must be finite.", nameof(means));
        }
    }

    // The covariance between two values of the process, with the coefficients integrated out. A known trend adds none.
    internal Kernel AddCovariance(Kernel kernel) =>
        _covariance.AsSpan().ContainsAnyExcept(0.0) ? kernel + Kernels.Trend(_covariance, _mean.Length) : kernel;

    // Writes each response less the prior mean at its row.
    internal double[] Residuals(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets)
    {
        var residuals = targets.ToArray();
        if (!_hasMean)
        {
            return residuals;
        }

        using var rows = new MatrixLanes<double>(features, reread: false);
        for (var i = 0; i < residuals.Length; i++)
        {
            // Subtract from zero so that an exact fit leaves a positive zero.
            residuals[i] = 0 - AddMean(rows.Get(i), -residuals[i]);
            if (!double.IsFinite(residuals[i]))
            {
                throw new OverflowException(
                    $"The response less the trend at row {i} exceeded the range of double precision.");
            }
        }

        return residuals;
    }

    // Adds the prior mean at each row to a prediction of what the trend leaves.
    internal void AddMeans(in ReadOnlyTensorSpan<double> features, Span<double> values)
    {
        if (!_hasMean)
        {
            return;
        }

        using var rows = new MatrixLanes<double>(features, reread: false);
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = AddMean(rows.Get(i), values[i]);
            if (!double.IsFinite(values[i]))
            {
                throw new OverflowException("The prediction exceeded the range of double precision.");
            }
        }
    }

    // Returns value + (1, x)ᵀ mean. The result can be infinite. The compensated sum is enough unless the terms cancel
    // or leave the normal range.
    private double AddMean(ReadOnlySpan<double> row, double value)
    {
        const double ExactErrorLimit = 2.0041683600089728E-292; // 2^-969.
        var sum = new CompensatedSum();
        sum.Add(value);
        sum.Add(_mean[0]);
        for (var k = 0; k < row.Length; k++)
        {
            var product = _mean[k + 1] * row[k];
            if (product == 0 && (_mean[k + 1] == 0 || row[k] == 0))
            {
                continue;
            }

            if (!double.IsFinite(product) || Math.Abs(product) < ExactErrorLimit)
            {
                return AddMeanExactly(row, value);
            }

            sum.Add(product, Math.FusedMultiplyAdd(_mean[k + 1], row[k], -product));
        }

        return sum.TryGetSum(0, out var result) ? result : AddMeanExactly(row, value);
    }

    private double AddMeanExactly(ReadOnlySpan<double> row, double value)
    {
        var sum = ExactDotProduct.Compute(row, _mean.AsSpan(1));
        sum.AddProduct(_mean[0], 1);
        sum.AddProduct(value, 1);
        return sum.GetSum();
    }
}
