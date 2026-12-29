// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Predicts the log odds, the probability and the label of a yes-or-no outcome with a sequence of trees.</summary>
/// <remarks>The log odds are a starting value plus the value of the leaf that a row reaches in each tree. The model owns its
/// state, so several threads can predict at once.</remarks>
public sealed class BoostedTreesClassificationModel : BinaryClassificationModel
{
    private readonly BoostedEnsemble _ensemble;

    internal BoostedTreesClassificationModel(BoostedEnsemble ensemble, LabelRule labelRule,
        EarlyStoppingClassificationReport? report) : base(ensemble.FeatureCount, labelRule)
    {
        _ensemble = ensemble;
        EarlyStopping = report;
    }

    /// <summary>Gets the number of trees that a prediction uses.</summary>
    public int TreeCount => _ensemble.Roots.Length;

    /// <summary>Gets the log odds before the first tree, which are those of the positive share of the training weight.</summary>
    /// <remarks>That weight includes <see cref="BoostedTreesClassifier.PositiveWeight"/>. A model without trees gives every row
    /// this share as its probability.</remarks>
    public double StartingLogOdds => _ensemble.Start;

    /// <summary>Gets the total gain of the splits on each column, in column order.</summary>
    /// <remarks>
    /// <para>The gain of a split is about twice the decrease in the summed log loss of the training rows, if the model used the
    /// tree's whole correction. It comes from the slope and the curvature of the loss, and includes the penalties. Compare
    /// gains within one model, and not with those of a regression.</para>
    /// <para>A column with many different values offers more cuts, so it can collect gains by chance. Two columns that
    /// carry the same information share their gains.</para>
    /// </remarks>
    public ReadOnlySpan<double> TotalGains => _ensemble.TotalGains;

    /// <summary>Gets the number of splits on each column, in column order.</summary>
    public ReadOnlySpan<int> SplitCounts => _ensemble.SplitCounts;

    /// <summary>Gets the scores that decided the number of trees and which one ended the fit, or null for a fit without early
    /// stopping.</summary>
    public EarlyStoppingClassificationReport? EarlyStopping { get; }

    /// <summary>Gets the categories that the training rows had, for each column marked as a category, in column order.</summary>
    public IReadOnlyList<TrainingCategories> Categories => _ensemble.Categories;

    /// <inheritdoc/>
    public override bool AcceptsMissingFeatures => true;

    internal BoostedEnsemble Ensemble => _ensemble;

    /// <summary>Counts the rows with a category that the training rows did not have. Predictions treat it as missing.</summary>
    /// <exception cref="ArgumentException">The matrix has the wrong shape, or a value is infinite or not a valid
    /// category.</exception>
    public NewCategoryCounts CountNewCategories(Tensor<double> features) => _ensemble.CountNewCategories(features);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">A value in a column of categories is not a whole number from 0 to
    /// <see cref="int.MaxValue"/>, or NaN.</exception>
    protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
        _ensemble.Predict(features, destination);
}
