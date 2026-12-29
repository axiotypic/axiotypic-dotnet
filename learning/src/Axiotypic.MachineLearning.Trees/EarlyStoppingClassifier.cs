// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Fits a boosted classifier to most of the rows, and uses the others to decide how many trees to keep.</summary>
/// <remarks>
/// <para>Create a plan with <see cref="BoostedTreesClassifier.StopEarly"/>. The fitted model reports the scores in
/// <see cref="BoostedTreesClassificationModel.EarlyStopping"/>.</para>
/// <para>A split with labels, such as <see cref="Splits.StratifiedHoldout"/>, needs one for each row of the fit. Methods of
/// <see cref="Validation"/> fit a classifier to part of the rows, so they refuse such a split here. Use
/// <see cref="Splits.Holdout"/> there.</para>
/// </remarks>
public sealed class EarlyStoppingClassifier : IWeightedBinaryClassifier<BoostedTreesClassificationModel>
{
    private readonly ValidationScore[] _scores;

    internal EarlyStoppingClassifier(BoostedTreesClassifier plan, ValidationSplit holdout, int patience, ValidationScore[] scores)
    {
        Plan = plan;
        Holdout = holdout;
        Patience = patience;
        _scores = scores;
        Scores = Array.AsReadOnly(scores);
    }

    /// <summary>Gets the settings of the trees. Its number of trees is the largest that a fit can keep.</summary>
    public BoostedTreesClassifier Plan { get; }

    /// <summary>Gets the split that chooses the rows to hold out.</summary>
    public ValidationSplit Holdout { get; }

    /// <summary>Gets the number of trees in a row without a better value of a score that ends a fit.</summary>
    public int Patience { get; }

    /// <summary>Gets the scores that a fit watches.</summary>
    public IReadOnlyList<ValidationScore> Scores { get; }

    /// <inheritdoc/>
    public bool AcceptsMissingFeatures => true;

    /// <inheritdoc/>
    public LabelRule LabelRule => Plan.LabelRule;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split is for another number of rows, a value is not
    /// valid, or the rows to train on all have the same label.</exception>
    /// <exception cref="InvalidOperationException">A score gave NaN, so it cannot choose a number of trees. Average precision
    /// does so if no held-out row is positive.</exception>
    public BoostedTreesClassificationModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default) => FitCore(features, targets, null, null, options, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>Both the trees and the scores use the weights. A split without labels, such as <see cref="Splits.Holdout"/>,
    /// divides only the rows with a weight above 0, so the others have no effect. A split with labels divides every row, and those
    /// of weight 0 count toward the share to hold out.</remarks>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split is for another number of rows, a value is not
    /// valid, too few rows have a weight above 0 to train on some and hold out others, or the rows to train on all have the
    /// same label.</exception>
    /// <exception cref="InvalidOperationException">A score gave NaN, so it cannot choose a number of trees. Average precision
    /// does so if no held-out row is positive.</exception>
    /// <exception cref="NotSupportedException">A score cannot use weights.</exception>
    public BoostedTreesClassificationModel FitWeighted(Tensor<double> features, double[] targets, double[] weights,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(weights);
        return FitCore(features, targets, weights, null, options, cancellationToken);
    }

    /// <summary>Fits with early stopping and reports completed rounds and the first metric's best round so far.</summary>
    /// <remarks>
    /// This call borrows the inputs. Supply weights as for FitWeighted, or leave them null for an unweighted fit.
    /// A round completes after all held-out scores return. If another metric ends the fit, its best round determines
    /// <see cref="BoostedTreesClassificationModel.TreeCount"/>. See <see cref="EarlyStoppingClassificationReport.EndedBy"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The monitor already belongs to a fit or a score gave NaN.</exception>
    /// <exception cref="NotSupportedException">A score cannot use the supplied weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No model is returned.</exception>
    public BoostedTreesClassificationModel FitWithProgress(Tensor<double> features, double[] targets, BoostingProgress progress,
        double[]? weights = null, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        cancellationToken.ThrowIfCancellationRequested();
        progress.Begin(Plan.Trees);
        return FitCore(features, targets, weights, progress, options, cancellationToken);
    }

    private BoostedTreesClassificationModel FitCore(Tensor<double> features, double[] targets, double[]? weights,
        BoostingProgress? progress, FitOptions? options, CancellationToken cancellationToken)
    {
        if (weights is not null && Array.Find(_scores, item => !item.AcceptsWeights) is { } unsupported)
        {
            throw new NotSupportedException($"The score '{unsupported.Name}' does not support row weights.");
        }

        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        cancellationToken.ThrowIfCancellationRequested();
        var settings = FitOptions.Resolve(options);
        var view = features.AsReadOnlyTensorSpan();
        var (rows, width) = DenseData.TrainingShape(view.Lengths, targets.Length);
        DenseData.CheckFeatures(view, acceptsMissingFeatures: true);
        Plan.Tree.Categories?.Check(view);
        if (weights is not null)
        {
            RowWeights.Check(weights, rows);
        }

        var encoded = LabelRule.EncodeTargets(targets);
        var divided = StoppingRows.Divide(Holdout, features, weights, settings.Seed!.Value);
        var (training, heldOut) = divided;
        var trainingTargets = RowWeights.Select(encoded, training);
        if (LabelRule.FindOnlyLabel(training.Length, BinaryTargets.CountPositive(trainingTargets)) is { } label)
        {
            throw new ArgumentException($"Every row to train on has the label {label}, but a classifier needs rows with both "
                + "labels. A stratified holdout keeps some of each.", nameof(targets));
        }

        var run = new BoostingRun(Plan.Settings,
            DenseData.CopyRows(view, training, cancellationToken).AsReadOnlyTensorSpan([training.Length, width]),
            trainingTargets, Plan.WeighPositives(trainingTargets, divided.SelectTrainingWeights(weights)), settings,
            cancellationToken);
        var heldOutFeatures = DenseData.CopyRows(view, heldOut, cancellationToken);
        var newCategories = run.Encode(heldOutFeatures);
        var heldOutTargets = RowWeights.Select(encoded, heldOut);
        var heldOutWeights = weights is null ? null : RowWeights.Select(weights, heldOut);
        var logOdds = new double[heldOut.Length];
        Array.Fill(logOdds, run.Start);
        var probabilities = new double[heldOut.Length];
        var values = Array.ConvertAll(_scores, _ => new List<double>());
        var best = new int[_scores.Length];
        Score();
        progress?.Publish(0, values[0][0], 0, values[0][0]);
        var ended = -1;
        for (var trees = 1; trees <= Plan.Trees && ended < 0; trees++)
        {
            run.AddTree();
            run.AddLastTree(heldOutFeatures, logOdds);
            Score();
            for (var i = 0; i < best.Length; i++)
            {
                var (value, lead) = (values[i][trees], values[i][best[i]]);
                if (_scores[i].Best == BestScore.Largest ? value > lead : value < lead)
                {
                    best[i] = trees;
                }
                else if (ended < 0 && trees - best[i] >= Patience)
                {
                    ended = i;
                }
            }

            progress?.Publish(trees, values[0][trees], best[0], values[0][best[0]]);
        }

        var report = new EarlyStoppingClassificationReport(heldOut, [.. _scores], values, best,
            ended < 0 ? null : _scores[ended], newCategories);
        var model = new BoostedTreesClassificationModel(run.GetEnsemble(best[Math.Max(ended, 0)]), LabelRule, report);
        cancellationToken.ThrowIfCancellationRequested();
        return model;

        void Score()
        {
            logOdds.CopyTo(probabilities, 0);
            LogOdds.ToProbabilities(probabilities);

            // Scores that rank the rows, or count decisions by the same rule, share that work.
            ScoreRanking? ranking = null;
            Dictionary<LabelRule, ConfusionMatrix.Counts>? decisions = null;
            for (var i = 0; i < _scores.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var score = _scores[i].Measure(heldOutTargets, probabilities, heldOutWeights, ref ranking, ref decisions);
                if (score.UndefinedReason is { } reason)
                {
                    throw new InvalidOperationException($"The score '{_scores[i].Name}' is undefined after {values[i].Count} trees, "
                        + $"so it cannot choose a number of trees. {reason}");
                }

                values[i].Add(score.Value);
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
