// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Predicts a binary outcome as log odds, a positive-label probability or a label.</summary>
/// <remarks>Add each tree's leaf value to <see cref="StartingLogOdds"/> to get the log odds <c>f</c>.
/// The leaf values already include the learning rate. The probability is <c>1 / (1 + exp(−f))</c>.
/// For example, log odds of 2 give about 0.881. The label rule compares this probability with its
/// threshold. The model owns its state and supports concurrent predictions.</remarks>
public sealed class BoostedTreesClassificationModel : BinaryClassificationModel, ISaveWithLabelRule
{
    private readonly BoostedEnsemble _ensemble;

    internal BoostedTreesClassificationModel(BoostedEnsemble ensemble, LabelRule labelRule,
        EarlyStoppingClassificationReport? report) : base(ensemble.FeatureCount, labelRule)
    {
        _ensemble = ensemble;
        EarlyStopping = report;
    }

    /// <summary>Gets the number of trees used for prediction. Zero means the starting prediction won early stopping.</summary>
    public int TreeCount => _ensemble.Roots.Length;

    /// <summary>Gets the natural logarithm of the total positive training weight divided by the total
    /// negative training weight.</summary>
    /// <remarks>The positive total includes <see cref="BoostedTreesClassifier.PositiveWeight"/>.
    /// Equal totals give zero log odds and a starting probability of 0.5.</remarks>
    public double StartingLogOdds => _ensemble.Start;

    /// <summary>Gets the sum of split gains for each feature across the retained trees, in input column order.</summary>
    /// <remarks>
    /// The split search approximates log loss by a quadratic using its slope and curvature at the current
    /// predictions. Gain measures improvement in this approximation, including penalties, before the learning
    /// rate scales the correction. The observed change in log loss can differ.
    /// <para>Features with many possible cuts have more chances to gain by accident. Similar features
    /// can substitute for one another, so one may receive all the credit. Gains do not measure causation.</para>
    /// </remarks>
    public ReadOnlySpan<double> TotalGains => _ensemble.TotalGains;

    /// <summary>Gets the number of splits on each feature across the retained trees, in input column order.</summary>
    public ReadOnlySpan<int> SplitCounts => _ensemble.SplitCounts;

    /// <summary>Gets the scores that decided the number of trees and which one ended the fit, or null for a fit without early
    /// stopping and for a model from a file.</summary>
    public EarlyStoppingClassificationReport? EarlyStopping { get; }

    /// <summary>Gets the training data classification of the saved model.</summary>
    /// <remarks>The file reports <see cref="SavedTrainingData.Derived"/> when it includes trees. Numeric
    /// cuts and leaf values can reveal details of small training samples, including labels. With zero trees the
    /// file reports <see cref="SavedTrainingData.None"/> but still stores the log odds of the positive share.
    /// In both cases it lists the codes in <see cref="Categories"/>.</remarks>
    public SavedTrainingData TrainingData => _ensemble.TrainingData;

    /// <summary>Gets the training codes for each marked column in increasing column order.
    /// The list is empty when every column is numeric.</summary>
    public IReadOnlyList<TrainingCategories> Categories => _ensemble.Categories;

    /// <summary>Gets whether a feature may be missing. NaN follows the learned direction at each split.
    /// Infinity is invalid.</summary>
    public override bool AcceptsMissingFeatures => true;

    internal BoostedEnsemble Ensemble => _ensemble;

    /// <summary>Reads a saved boosted classifier from the current stream position to the end.</summary>
    /// <remarks>The model has the original log odds, labels, threshold and tie rule, and no early stopping
    /// report. Training cannot resume. The last digits of a probability can depend on the processor and the version of
    /// .NET, as they do without a file. A probability at the threshold can then get the other label.</remarks>
    /// <param name="source">A readable stream positioned at the first byte of the model. It stays open.</param>
    /// <param name="limits">File limits to enforce, or null for the defaults.</param>
    /// <returns>A model for prediction.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="FormatException">The file is damaged, has an unknown version, exceeds a limit
    /// or contains a different kind of model. A boosted regression model is a different kind.</exception>
    public static BoostedTreesClassificationModel Load(Stream source, SavedFileLimits? limits = null) =>
        BoostedTreesFormat.LoadClassifier(source, limits ?? SavedFileLimits.Default);

    /// <summary>Counts rows containing category codes that the model never saw during training.</summary>
    /// <param name="features">A matrix with the training columns in their original order and the same category codes.</param>
    /// <returns>Counts by column and the number of distinct rows affected. Missing values and known codes
    /// pooled with missing values do not count as new.</returns>
    /// <remarks>New codes follow the missing branch during prediction. This check leaves the model unchanged.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is null.</exception>
    /// <exception cref="ArgumentException">The matrix has the wrong shape, a feature is infinite or a marked
    /// column contains a value other than NaN or an integer from zero to <see cref="int.MaxValue"/>.</exception>
    public NewCategoryCounts CountNewCategories(Tensor<double> features) => _ensemble.CountNewCategories(features);

    /// <summary>Writes the classifier with its label rule for prediction and leaves the stream open.</summary>
    /// <param name="destination">A writable stream positioned where the model should start.</param>
    /// <param name="limits">File limits to enforce, or null for the defaults.</param>
    /// <remarks>The file omits <see cref="EarlyStopping"/>. Keep the feature order and units for prediction.
    /// The file has the codes in <see cref="Categories"/> but no names for them, so keep those separately.
    /// Check <see cref="TrainingData"/> before sharing. A limit violation leaves the destination untouched.
    /// <para>After a search for a threshold, call <see cref="ThresholdSelection{TModel}.Save"/> instead to save
    /// the chosen rule.</para></remarks>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    /// <exception cref="NotSupportedException">The file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        BoostedTreesFormat.Save(destination, _ensemble, LabelRule, limits ?? SavedFileLimits.Default);

    void ISaveWithLabelRule.Save(Stream destination, SavedFileLimits limits, LabelRule rule) =>
        BoostedTreesFormat.Save(destination, _ensemble, rule, limits);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">A marked column contains a value other than NaN or an integer
    /// from zero to <see cref="int.MaxValue"/>.</exception>
    protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
        _ensemble.Predict(features, destination);
}
