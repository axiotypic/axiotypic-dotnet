// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;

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

    // The centers, one complete row after another.
    internal double[] State => _centers;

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

    /// <summary>Gets what a saved file of this model keeps from the training rows.</summary>
    /// <remarks>It is always <see cref="SavedTrainingData.None"/>. That does not make a file anonymous. If a cluster
    /// had one training row before the last iteration, its center is that row. The last iteration can move rows, so the
    /// sizes of the clusters at the end do not rule this out.</remarks>
    public SavedTrainingData TrainingData { get; } = SavedTrainingData.None;

    /// <summary>Returns the zero-based number of the closest center for each row.</summary>
    /// <remarks>It calculates the squared distances in double precision and compares the results. If several are equal, the
    /// lowest number wins. Rounding can decide between centers that are equally close or almost so.</remarks>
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
        AssignValidated(view, output, 0, cancellationToken);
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
        AssignValidated(features, destination, 0, cancellationToken);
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

    /// <summary>Writes this model to a stream as one complete file, and leaves the stream open.</summary>
    /// <remarks>The file holds the centers in the order of the cluster numbers, <see cref="SumOfSquaredDistances"/> and
    /// <see cref="Iterations"/>. It holds no training rows and no names of columns. Other threads can assign rows meanwhile.
    /// Read the file with <see cref="Load"/>.</remarks>
    /// <param name="destination">Receives nothing if the file exceeds a limit.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        ClustersFormat.Save(destination, null, this, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one saved model to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>The new model assigns every row to the same cluster as the original. It cannot continue training. Use
    /// <see cref="FittedKMeansPipeline.Load"/> for clusters that were saved with a projection.</remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, or holds
    /// clusters after a projection.</exception>
    public static KMeansModel Load(Stream source, SavedFileLimits? limits = null) =>
        ClustersFormat.LoadModel(source, limits ?? SavedFileLimits.Default);

    // The features can be a block of a larger matrix. An error then counts its row from the first row of that matrix.
    internal void AssignValidated(in ReadOnlyTensorSpan<double> features, Span<int> destination,
        int firstRow, CancellationToken cancellationToken)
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
                    $"The squared distance from row {firstRow + start + far} to every center is outside the finite double range.");
            }
        }
    }
}
