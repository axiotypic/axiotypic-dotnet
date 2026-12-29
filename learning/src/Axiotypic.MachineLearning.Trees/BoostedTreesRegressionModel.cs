// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Predicts with a starting value and a sequence of trees. Each tree adds the value of the leaf that a row reaches.</summary>
/// <remarks>It owns its state, so several threads can predict at once.</remarks>
public sealed class BoostedTreesRegressionModel : RegressionModel
{
    private readonly int[] _roots;
    private readonly BoostedNode[] _nodes;
    private readonly double[] _gains;
    private readonly int[] _splitCounts;

    // Takes over the arrays, so the caller must not change them later.
    internal BoostedTreesRegressionModel(double start, int[] roots, BoostedNode[] nodes, double[] gains,
        EarlyStoppingReport? report) : base(gains.Length)
    {
        StartingValue = start;
        _roots = roots;
        _nodes = nodes;
        _gains = gains;
        _splitCounts = new int[gains.Length];
        foreach (var node in nodes)
        {
            if (node.Left != 0)
            {
                _splitCounts[node.Column]++;
            }
        }

        EarlyStopping = report;
    }

    /// <summary>Gets the number of trees that a prediction uses.</summary>
    public int TreeCount => _roots.Length;

    /// <summary>Gets the prediction before the first tree: the median of the training targets for the absolute loss, and
    /// their mean for the others.</summary>
    public double StartingValue { get; }

    /// <summary>Gets the total gain of the splits on each column, in column order.</summary>
    /// <remarks>
    /// <para>The gain of a split is the decrease in the total penalized squared error of what the tree learns, before the learning
    /// rate. A tree learns the errors that are left. The Huber loss first clips them at its threshold, and the
    /// absolute loss keeps only their signs. Compare gains within one model and not between losses. A gain that is too large
    /// for a double is infinite.</para>
    /// <para>A column with many different values offers more cuts, so it can collect gains by chance. Two columns that
    /// carry the same information share their gains.</para>
    /// </remarks>
    public ReadOnlySpan<double> TotalGains => _gains;

    /// <summary>Gets the number of splits on each column, in column order.</summary>
    public ReadOnlySpan<int> SplitCounts => _splitCounts;

    /// <summary>Gets the scores that decided the number of trees, or null for a fit without early stopping and for a model
    /// from a file.</summary>
    public EarlyStoppingReport? EarlyStopping { get; }

    /// <summary>Gets what a saved file of this model keeps from the training rows.</summary>
    /// <remarks>It is <see cref="SavedTrainingData.Derived"/>, unless the model has no trees. The file holds the cuts
    /// that the trees use. Each comes from the training values of a column: it lies halfway between two of them, equals
    /// one, or is the next double below one. A leaf with few rows can also reveal their targets.</remarks>
    public SavedTrainingData TrainingData => _nodes.Length > 0 ? SavedTrainingData.Derived : SavedTrainingData.None;

    /// <inheritdoc/>
    public override bool AcceptsMissingFeatures => true;

    internal ReadOnlySpan<int> Roots => _roots;

    internal ReadOnlySpan<BoostedNode> Nodes => _nodes;

    /// <summary>Reads one saved model to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>The new model gives exactly the predictions of the original. It cannot continue training.</remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version, exceeds a limit, or holds something
    /// else.</exception>
    public static BoostedTreesRegressionModel Load(Stream source, SavedFileLimits? limits = null) =>
        BoostedTreesFormat.Load(source, limits ?? SavedFileLimits.Default);

    /// <summary>Writes this model to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <remarks>The file leaves out <see cref="EarlyStopping"/>.</remarks>
    /// <param name="destination">Receives nothing if the file exceeds a limit.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        BoostedTreesFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <inheritdoc/>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        // Only a matrix with a stride between columns needs a copy of each row.
        var scratch = ArrayPool<double>.Shared.Rent(FeatureCount);
        try
        {
            for (var row = 0; row < destination.Length; row++)
            {
                var values = DenseData.ReadRow(features, row, scratch.AsSpan(0, FeatureCount));

                // Training adds the trees in the same order, so it gives the same bits.
                var prediction = StartingValue;
                foreach (var root in _roots)
                {
                    prediction += BoostedNode.GetValue(_nodes, root, values);
                }

                destination[row] = prediction;
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(scratch);
        }
    }
}

// One node of any tree. Left is the position of the first of two consecutive children among all the nodes, or 0 for a leaf.
// The number is the largest value that goes left, or what a leaf adds to a prediction.
internal readonly record struct BoostedNode(double Number, int Left, int Column, bool MissingLeft)
{
    internal static double GetValue(ReadOnlySpan<BoostedNode> nodes, int root, ReadOnlySpan<double> row)
    {
        ref readonly var node = ref nodes[root];
        while (node.Left != 0)
        {
            var value = row[node.Column];
            var left = double.IsNaN(value) ? node.MissingLeft : value <= node.Number;
            node = ref nodes[left ? node.Left : node.Left + 1];
        }

        return node.Number;
    }
}
