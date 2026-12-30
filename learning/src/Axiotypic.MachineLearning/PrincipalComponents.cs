// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Finds the directions in which the training rows vary most, and keeps a fixed number of them.</summary>
/// <remarks>
/// <para>This is principal component analysis (PCA). The fit subtracts each column's training mean. The first axis is the
/// direction along which the centered rows have the largest variance. Each later axis has the largest variance among
/// the directions at right angles to the axes before it.</para>
/// <para>A column in larger units varies more, so it pulls the axes toward itself. Use
/// <see cref="Transforms.Standardize"/> first if the units of the columns are not comparable.</para>
/// <para>The axes come from a singular value decomposition of the centered rows. That avoids forming their covariance
/// matrix, which would lose digits of the small variances.</para>
/// </remarks>
public sealed class PrincipalComponents
{
    internal PrincipalComponents(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ComponentCount = count;
    }

    /// <summary>Number of components to keep.</summary>
    public int ComponentCount { get; }

    /// <summary>Learns the column means and the axes from the training rows.</summary>
    /// <param name="features">A matrix with one row per observation and one column per feature.</param>
    /// <param name="cancellationToken">Requests cancellation. The fit checks it before and after the decomposition, but
    /// not during it.</param>
    /// <returns>The means and axes to reuse on new rows.</returns>
    /// <exception cref="ArgumentException">There are no rows or no columns, or a value is not finite.</exception>
    /// <exception cref="InvalidOperationException">The rows do not determine <see cref="ComponentCount"/> axes, because
    /// there are too few rows or columns, or because the centered rows have a lower rank. Or the decomposition did not
    /// converge.</exception>
    /// <exception cref="OverflowException">A centered value or a variance is outside the range of normal
    /// doubles.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public FittedPrincipalComponents Fit(Tensor<double> features, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        return FitSpan(features.AsReadOnlyTensorSpan(), cancellationToken);
    }

    /// <summary>Learns the column means and the axes from a borrowed matrix.</summary>
    /// <inheritdoc cref="Fit"/>
    public FittedPrincipalComponents FitSpan(in ReadOnlyTensorSpan<double> features,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (rows, columns) = DenseData.TrainingShape(features.Lengths);
        DenseData.CheckFeatures(features);
        // Centered rows add up to zero, so at most rows - 1 of them are independent.
        if (ComponentCount > Math.Min(columns, rows - 1))
        {
            throw new InvalidOperationException($"The number of components, {ComponentCount}, must be at most the number of " +
                $"columns, {columns}, and less than the number of rows, {rows}.");
        }

        var (means, remainders) = FindMeans(features, rows, columns, cancellationToken);
        var centered = Center(features, means, remainders, rows, columns, cancellationToken);
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(centered, [rows, columns]));
        cancellationToken.ThrowIfCancellationRequested();
        // A caller can use the rank as the next count, so it must never exceed the limit above.
        var rank = Math.Min(svd.Rank, rows - 1);
        if (ComponentCount > rank)
        {
            throw new InvalidOperationException($"The centered training rows have rank {rank}, so they do not determine " +
                $"component {rank + 1} of {ComponentCount}.");
        }

        var (variances, total) = FindVariances(svd.SingularValues, rows);
        var vectors = svd.GetVT();
        var axes = new double[ComponentCount * columns];
        for (var k = 0; k < ComponentCount; k++)
        {
            var axis = axes.AsSpan(k * columns, columns);
            vectors.RowSpan(k).CopyTo(axis);
            ChooseSign(axis);
        }

        return new FittedPrincipalComponents(means, remainders, axes, variances, total, rank);
    }

    private static (double[] Means, double[] Remainders) FindMeans(in ReadOnlyTensorSpan<double> features, int rows,
        int columns, CancellationToken cancellationToken)
    {
        var means = new double[columns];
        var remainders = new double[columns];
        var buffer = ArrayPool<double>.Shared.Rent(rows);
        try
        {
            var scratch = buffer.AsSpan(0, rows);
            for (var j = 0; j < columns; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                (means[j], remainders[j]) = TrainingMean.Compute(DenseData.ReadColumn(features, j, scratch), scratch);
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }

        return (means, remainders);
    }

    private static double[] Center(in ReadOnlyTensorSpan<double> features, double[] means, double[] remainders, int rows,
        int columns, CancellationToken cancellationToken)
    {
        var centered = new double[checked(rows * columns)];
        for (var row = 0; row < rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var output = centered.AsSpan(row * columns, columns);
            FittedPrincipalComponents.Center(DenseData.ReadRow(features, row, output), means, remainders, 1, output);
            if (!TensorPrimitives.IsFiniteAll((ReadOnlySpan<double>)output))
            {
                throw new OverflowException($"Row {row} is too far from the training means. Use smaller units.");
            }
        }

        return centered;
    }

    private (double[] Variances, double Total) FindVariances(ReadOnlySpan<double> singularValues, int rows)
    {
        var variances = new double[ComponentCount];
        var total = 0.0;
        for (var k = 0; k < singularValues.Length; k++)
        {
            // Divide first, because the square alone can overflow.
            var variance = singularValues[k] * (singularValues[k] / rows);
            total += variance;
            if (k >= variances.Length)
            {
                continue;
            }

            // Below the normal range a variance has lost digits, or is zero although the rows do vary.
            variances[k] = double.IsNormal(variance) ? variance : throw new OverflowException(
                $"The variance of component {k} is outside the range of normal doubles. Use other units.");
        }

        return double.IsFinite(total)
            ? (variances, total)
            : throw new OverflowException("The total variance is outside the range of a double. Use smaller units.");
    }

    // Both signs of a singular vector are correct. Make the largest entry positive, so that fits to similar rows give
    // similar axes. If several entries have the largest size, rounding decides which is ahead, and that can differ
    // between processors. So take the first one that is about as large.
    private static void ChooseSign(Span<double> axis)
    {
        var threshold = Math.Abs(axis[TensorPrimitives.IndexOfMaxMagnitude<double>(axis)]) * (1 - 1e-8);
        var first = 0;
        while (Math.Abs(axis[first]) < threshold)
        {
            first++;
        }

        if (axis[first] < 0)
        {
            // A subtraction from zero keeps the zeros of constant columns positive.
            PinnedPrimitives.Subtract(0, axis, axis);
        }
    }
}
