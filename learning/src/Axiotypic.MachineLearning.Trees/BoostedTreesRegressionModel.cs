// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Predicts with a starting value and a sequence of trees. Each tree adds the value of the leaf that a row reaches.</summary>
/// <remarks>It owns its state, so several threads can predict at once.</remarks>
public sealed class BoostedTreesRegressionModel : RegressionModel
{
    private readonly BoostedEnsemble _ensemble;

    // Takes over the arrays, so the caller must not change them later.
    internal BoostedTreesRegressionModel(double start, int[] roots, BoostedNode[] nodes, double[] gains,
        EarlyStoppingReport? report) : this(new BoostedEnsemble(start, roots, nodes, gains), report)
    {
    }

    internal BoostedTreesRegressionModel(BoostedEnsemble ensemble, EarlyStoppingReport? report) : base(ensemble.FeatureCount)
    {
        _ensemble = ensemble;
        EarlyStopping = report;
    }

    /// <summary>Gets the number of trees that a prediction uses.</summary>
    public int TreeCount => Roots.Length;

    /// <summary>Gets the prediction before the first tree: the median of the training targets for the absolute loss, and
    /// their mean for the others.</summary>
    public double StartingValue => _ensemble.Start;

    /// <summary>Gets the total gain of the splits on each column, in column order.</summary>
    /// <remarks>
    /// <para>The gain of a split is the decrease in the total penalized squared error of what the tree learns, before the learning
    /// rate. A tree learns the errors that are left. The Huber loss first clips them at its threshold, and the
    /// absolute loss keeps only their signs. Compare gains within one model and not between losses. A gain that is too large
    /// for a double is infinite.</para>
    /// <para>A column with many different values offers more cuts, so it can collect gains by chance. Two columns that
    /// carry the same information share their gains.</para>
    /// </remarks>
    public ReadOnlySpan<double> TotalGains => _ensemble.TotalGains;

    /// <summary>Gets the number of splits on each column, in column order.</summary>
    public ReadOnlySpan<int> SplitCounts => _ensemble.SplitCounts;

    /// <summary>Gets the scores that decided the number of trees, or null for a fit without early stopping and for a model
    /// from a file.</summary>
    public EarlyStoppingReport? EarlyStopping { get; }

    /// <summary>Gets what a saved file of this model keeps from the training rows.</summary>
    /// <remarks>It is <see cref="SavedTrainingData.Derived"/>, unless the model has no trees. The file holds the cuts
    /// that the trees use. Each comes from the training values of a column: it lies halfway between two of them, equals
    /// one, or is the next double below one. A leaf with few rows can also reveal their targets.</remarks>
    public SavedTrainingData TrainingData => Nodes.Length > 0 ? SavedTrainingData.Derived : SavedTrainingData.None;

    /// <summary>Gets the categories that the training rows had, for each column marked as a category, in column order.</summary>
    public IReadOnlyList<TrainingCategories> Categories => _ensemble.Categories;

    /// <inheritdoc/>
    public override bool AcceptsMissingFeatures => true;

    internal ReadOnlySpan<int> Roots => _ensemble.Roots;

    internal ReadOnlySpan<BoostedNode> Nodes => _ensemble.Nodes;

    internal ReadOnlySpan<CategoryBins> CategorySets => _ensemble.CategorySets;

    /// <summary>Reads one saved model to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>The new model gives exactly the predictions of the original. It cannot continue training.</remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version, exceeds a limit, or holds something
    /// else.</exception>
    public static BoostedTreesRegressionModel Load(Stream source, SavedFileLimits? limits = null) =>
        BoostedTreesFormat.Load(source, limits ?? SavedFileLimits.Default);

    /// <summary>Counts the rows with a category that the training rows did not have. Predictions treat it as missing.</summary>
    /// <exception cref="ArgumentException">The matrix has the wrong shape, or a value is infinite or not a valid
    /// category.</exception>
    public NewCategoryCounts CountNewCategories(Tensor<double> features) => _ensemble.CountNewCategories(features);

    /// <summary>Writes this model to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <remarks>The file leaves out <see cref="EarlyStopping"/>.</remarks>
    /// <param name="destination">Receives nothing if the file exceeds a limit.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The file exceeds a limit, or a column is marked as a category. Files cannot hold
    /// categories yet.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        BoostedTreesFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">A value in a column of categories is not a whole number from 0 to
    /// <see cref="int.MaxValue"/>, or NaN.</exception>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
        _ensemble.Predict(features, destination);
}
