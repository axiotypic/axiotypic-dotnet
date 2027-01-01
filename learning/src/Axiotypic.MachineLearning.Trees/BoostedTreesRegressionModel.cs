// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Predicts a number by adding the retained trees' corrections to a starting value.</summary>
/// <remarks>Each tree contributes the value of the leaf reached by the row. The stored values already
/// include the learning rate. The model owns its state and supports concurrent predictions.</remarks>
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

    /// <summary>Gets the number of trees used for prediction. Zero means the starting prediction won early stopping.</summary>
    public int TreeCount => Roots.Length;

    /// <summary>Gets the prediction before the first tree. It is the training median for absolute loss
    /// and the training mean for squared and Huber loss, using row weights when supplied.</summary>
    public double StartingValue => _ensemble.Start;

    /// <summary>Gets the sum of split gains for each feature across the retained trees, in input column order.</summary>
    /// <remarks>
    /// Gain measures the reduction in penalized squared error for the values used to choose the split,
    /// before applying the learning rate. These are residuals for squared loss, clipped residuals for Huber
    /// loss and signs of residuals for absolute loss. Compare gains within a model. A gain too large for
    /// a double becomes infinite.
    /// <para>Features with many possible cuts have more chances to gain by accident. Similar features
    /// can substitute for one another, so one may receive all the credit. Gains do not measure causation.</para>
    /// </remarks>
    public ReadOnlySpan<double> TotalGains => _ensemble.TotalGains;

    /// <summary>Gets the number of splits on each feature across the retained trees, in input column order.</summary>
    public ReadOnlySpan<int> SplitCounts => _ensemble.SplitCounts;

    /// <summary>Gets the scores that decided the number of trees, or null for a fit without early stopping and for a model
    /// from a file.</summary>
    public EarlyStoppingReport? EarlyStopping { get; }

    /// <summary>Gets the training data classification of the saved model.</summary>
    /// <remarks>The file reports <see cref="SavedTrainingData.Derived"/> when it includes trees. Numeric
    /// cuts and leaf values can reveal details of small training samples. With zero trees the file reports
    /// <see cref="SavedTrainingData.None"/> but still stores the starting prediction, which can itself
    /// equal a training target. In both cases it lists the codes in <see cref="Categories"/>.</remarks>
    public SavedTrainingData TrainingData => Nodes.Length > 0 ? SavedTrainingData.Derived : SavedTrainingData.None;

    /// <summary>Gets the training codes for each marked column in increasing column order.
    /// The list is empty when every column is numeric.</summary>
    public IReadOnlyList<TrainingCategories> Categories => _ensemble.Categories;

    /// <summary>Gets whether a feature may be missing. NaN follows the learned direction at each split.
    /// Infinity is invalid.</summary>
    public override bool AcceptsMissingFeatures => true;

    internal BoostedEnsemble Ensemble => _ensemble;

    internal ReadOnlySpan<int> Roots => _ensemble.Roots;

    internal ReadOnlySpan<BoostedNode> Nodes => _ensemble.Nodes;

    internal ReadOnlySpan<CategoryBins> CategorySets => _ensemble.CategorySets;

    /// <summary>Reads a saved regression ensemble from the current stream position to the end.</summary>
    /// <param name="source">A readable stream positioned at the first byte of the model. It stays open.</param>
    /// <param name="limits">File limits to enforce, or null for the defaults.</param>
    /// <returns>A model with the original predictions and no early stopping report. Training cannot resume.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="FormatException">The file is damaged, has an unknown version, exceeds a limit
    /// or contains a different kind of model.</exception>
    public static BoostedTreesRegressionModel Load(Stream source, SavedFileLimits? limits = null) =>
        BoostedTreesFormat.Load(source, limits ?? SavedFileLimits.Default);

    /// <summary>Counts rows containing category codes that the model never saw during training.</summary>
    /// <param name="features">A matrix with the training columns in their original order and the same category codes.</param>
    /// <returns>Counts by column and the number of distinct rows affected. Missing values and known codes
    /// pooled with missing values do not count as new.</returns>
    /// <remarks>New codes follow the missing branch during prediction. This check leaves the model unchanged.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is null.</exception>
    /// <exception cref="ArgumentException">The matrix has the wrong shape, a feature is infinite or a marked
    /// column contains a value other than NaN or an integer from zero to <see cref="int.MaxValue"/>.</exception>
    public NewCategoryCounts CountNewCategories(Tensor<double> features) => _ensemble.CountNewCategories(features);

    /// <summary>Writes a boosted regression model for prediction and leaves the stream open.</summary>
    /// <param name="destination">A writable stream positioned where the model should start.</param>
    /// <param name="limits">File limits to enforce, or null for the defaults.</param>
    /// <remarks>The file omits <see cref="EarlyStopping"/>. Keep the feature order and units for prediction.
    /// The file has the codes in <see cref="Categories"/> but no names for them, so keep those separately.
    /// Check <see cref="TrainingData"/> before sharing. A limit violation leaves the destination untouched.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    /// <exception cref="NotSupportedException">The file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        BoostedTreesFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">A marked column contains a value other than NaN or an integer
    /// from zero to <see cref="int.MaxValue"/>.</exception>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
        _ensemble.Predict(features, destination);
}
