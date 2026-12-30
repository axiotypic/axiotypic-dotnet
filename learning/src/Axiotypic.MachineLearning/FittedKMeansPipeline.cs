// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Fitted principal components and the clusters of the projected training rows. It projects each new row and
/// assigns it to the closest center.</summary>
/// <remarks>It keeps no training rows. Assigning rows never changes the means, the axes or the centers, and several threads
/// can do so at once. The training rows get the clusters that they had at the end of the fit.</remarks>
public sealed class FittedKMeansPipeline
{
    internal FittedKMeansPipeline(FittedPrincipalComponents components, KMeansModel model)
    {
        Components = components;
        Model = model;
    }

    /// <summary>The means and axes learned from the training rows.</summary>
    public FittedPrincipalComponents Components { get; }

    /// <summary>The clusters. Each center has one value per component, and the distances are between projected rows.</summary>
    public KMeansModel Model { get; }

    /// <summary>Number of training features, before the projection.</summary>
    public int FeatureCount => Components.FeatureCount;

    /// <summary>Gets what a saved file of this pipeline keeps from the training rows.</summary>
    /// <remarks>It is always <see cref="SavedTrainingData.None"/>. That does not make a file anonymous. If a cluster
    /// had one training row before the last iteration, its center holds the components of that row. The last iteration can
    /// move rows, so the sizes of the clusters at the end do not rule this out.</remarks>
    public SavedTrainingData TrainingData { get; } = SavedTrainingData.None;

    /// <summary>Projects each row and returns the zero-based number of the closest center.</summary>
    /// <remarks>It calculates the squared distances in double precision and compares the results. If several are equal, the
    /// lowest number wins. Rounding can decide between centers that are equally close or almost so.</remarks>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="cancellationToken">Stops the call before it reads the features, or between rows.</param>
    /// <exception cref="ArgumentException">The number of columns differs from the training data, or a value is not
    /// finite.</exception>
    /// <exception cref="OverflowException">A component is outside the finite double range, or so is the squared distance
    /// from a row to every center.</exception>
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

    /// <summary>Projects each row and writes the zero-based number of the closest center.</summary>
    /// <remarks>It checks the arguments before it writes. After an <see cref="OverflowException"/>, or a cancellation, the
    /// destination can hold results for some rows and values without meaning for others.</remarks>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A buffer with exactly one element per row. It must not overlap the features, but it can use
    /// padding between them.</param>
    /// <param name="cancellationToken">Stops the call before it reads the features, or between rows.</param>
    /// <exception cref="ArgumentException">The number of columns differs from the training data, a value is not finite, or
    /// the destination has the wrong length or overlaps the features.</exception>
    /// <exception cref="OverflowException">A component is outside the finite double range, or so is the squared distance
    /// from a row to every center.</exception>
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

    /// <summary>Writes this pipeline to a stream as one complete file, and leaves the stream open.</summary>
    /// <remarks>The file holds the means, the axes and the centers, in the order of the training columns and of the cluster
    /// numbers. It holds no training rows and no names of columns. Other threads can assign rows meanwhile. Read the file
    /// with <see cref="Load"/>.</remarks>
    /// <param name="destination">Receives nothing if the file exceeds a limit.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        ClustersFormat.Save(destination, Components, Model, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one saved pipeline to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>
    /// The new pipeline has exactly the axes and centers of the original, and the same rule for a tie. The last digits of
    /// a component can still depend on the processor and the version of .NET, as they do without a file. A row that is
    /// almost equally close to two centers can then get the other cluster.
    /// <para>The new pipeline cannot continue training. Use <see cref="KMeansModel.Load"/> for clusters that were saved
    /// without a projection.</para>
    /// </remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, or holds
    /// clusters without a projection.</exception>
    public static FittedKMeansPipeline Load(Stream source, SavedFileLimits? limits = null) =>
        ClustersFormat.LoadPipeline(source, limits ?? SavedFileLimits.Default);

    private void AssignChecked(in ReadOnlyTensorSpan<double> features, Span<int> destination,
        CancellationToken cancellationToken)
    {
        // Only the components of one block of rows exist at a time. The block does not affect a result.
        var columns = Components.ComponentCount;
        var size = Math.Min(ClosestCenters.BlockRows(columns), destination.Length);
        using var buffer = new PooledBuffer<double>(checked(size * columns));
        for (var start = 0; start < destination.Length; start += size)
        {
            var length = Math.Min(size, destination.Length - start);
            var block = buffer.Values[..(length * columns)];
            Components.TransformValidated(features.Slice([start..(start + length), 0..]), block, start, cancellationToken);
            Model.AssignValidated(new ReadOnlyTensorSpan<double>(block, [length, columns]),
                destination.Slice(start, length), start, cancellationToken);
        }
    }
}
