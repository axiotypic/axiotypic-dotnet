// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>The centers of clusters that a fit found. It assigns each new row to the closest one.</summary>
/// <remarks>It owns its state, so several threads can assign rows at once. It keeps no training rows. Assigning rows never
/// changes the centers. The training rows get the clusters that they had at the end of the fit.</remarks>
public sealed class KMeansModel
{
    private readonly double[] _centers;

    // Takes over the array, so the caller must not change it later.
    internal KMeansModel(double[] centers, int featureCount, double sumOfSquaredDistances, int iterations)
    {
        _centers = centers;
        FeatureCount = featureCount;
        ClusterCount = centers.Length / featureCount;
        SumOfSquaredDistances = sumOfSquaredDistances;
        Iterations = iterations;
    }

    /// <summary>Number of training features.</summary>
    public int FeatureCount { get; }

    /// <summary>Number of clusters.</summary>
    public int ClusterCount { get; }

    /// <summary>The centers, with one row per cluster and one column per feature. Row <c>i</c> belongs to cluster
    /// <c>i</c>.</summary>
    /// <remarks>Each center is the mean of the training rows that its cluster had before the last iteration. If that
    /// iteration moved no row, they are the rows that it has at the end.</remarks>
    public ReadOnlyTensorSpan<double> Centers => new(_centers, [ClusterCount, FeatureCount]);

    /// <summary>Sum of the squared distances from the training rows to the centers of their clusters.</summary>
    /// <remarks>It falls as the number of clusters grows, and reaches zero when every different row has its own. It
    /// therefore cannot choose the number of clusters by itself.</remarks>
    public double SumOfSquaredDistances { get; }

    /// <summary>Number of times that the best start assigned the training rows to centers.</summary>
    public int Iterations { get; }

    /// <summary>Returns the zero-based number of the closest center for each row.</summary>
    /// <remarks>It compares squared distances after rounding to double precision. If several are equal, the lowest number
    /// wins.</remarks>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="cancellationToken">Stops the call before it reads the features, or between blocks of rows.</param>
    /// <exception cref="ArgumentException">The number of columns differs from the training data, or a value is not
    /// finite.</exception>
    /// <exception cref="OverflowException">A row is so far from every center that no squared distance is a finite
    /// double.</exception>
    public int[] Assign(Tensor<double> features, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        var view = features.AsReadOnlyTensorSpan();
        var output = new int[DenseData.CheckWidth(view, FeatureCount)];
        DenseData.CheckFeatures(view);
        AssignChecked(view, output, cancellationToken);
        return output;
    }

    /// <summary>Writes the zero-based number of the closest center for each row.</summary>
    /// <remarks>It checks the arguments before it writes. After an <see cref="OverflowException"/>, or a cancellation
    /// between blocks, the destination can hold results for some rows and values without meaning for others.</remarks>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A buffer with exactly one element per row. It must not overlap the features, but it can use
    /// padding between them.</param>
    /// <param name="cancellationToken">Stops the call before it reads the features, or between blocks of rows.</param>
    /// <exception cref="ArgumentException">The number of columns differs from the training data, a value is not finite, or
    /// the destination has the wrong length or overlaps the features.</exception>
    /// <exception cref="OverflowException">A row is so far from every center that no squared distance is a finite
    /// double.</exception>
    public void AssignInto(in ReadOnlyTensorSpan<double> features, Span<int> destination,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (DenseData.CheckWidth(features, FeatureCount) != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        DenseData.CheckFeatures(features, destination);
        AssignChecked(features, destination, cancellationToken);
    }

    /// <summary>Returns the zero-based number of the closest center for each row of any number type.</summary>
    /// <remarks>It copies the features to double precision, which can round them.</remarks>
    /// <typeparam name="T">Numeric type of the feature values.</typeparam>
    /// <inheritdoc cref="Assign"/>
    public int[] AssignNumeric<T>(Tensor<T> features, CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        return Assign(PredictionFeatures.Prepare(features, FeatureCount, acceptsMissingFeatures: false, cancellationToken),
            cancellationToken);
    }

    private void AssignChecked(in ReadOnlyTensorSpan<double> features, Span<int> destination,
        CancellationToken cancellationToken)
    {
        // Only the smallest distances of one block of rows exist at a time.
        Span<double> squares = stackalloc double[ClosestCenters.BlockRows(FeatureCount)];
        for (var start = 0; start < destination.Length; start += squares.Length)
        {
            var length = Math.Min(squares.Length, destination.Length - start);
            var block = squares[..length];
            ClosestCenters.Find(features.Slice([start..(start + length), 0..]), Centers, destination.Slice(start, length),
                block, cancellationToken);
            var far = block.IndexOf(double.PositiveInfinity);
            if (far >= 0)
            {
                throw new OverflowException(
                    $"The squared distance from row {start + far} to every center is outside the finite double range.");
            }
        }
    }
}
