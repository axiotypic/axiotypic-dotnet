// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Learning;

public static partial class Validation
{
    // The plan types distinguish the two optional signatures. Keep the published defaults for regressors.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters
    /// <summary>
    /// Fits and tests a plan on each fold of a split, with rows that count for more or less than others.
    /// </summary>
    /// <remarks>
    /// <para>One set of weights serves for both the fits and the scores, unless <paramref name="weightUse"/> says otherwise.
    /// The weights do not affect the split, so the folds are those of <c>CrossValidate</c> with the same seed. The rules
    /// for failures, cancellation and workers are also the same.</para>
    /// <para>If every held-out row of a fold has weight 0, that fold has no score. Its place in
    /// <see cref="CrossValidationResult.FoldScores"/> is NaN, and so is <see cref="CrossValidationResult.MeanFoldScore"/>.
    /// The mean of the fold scores gives each fold the same weight. <see cref="CrossValidationResult.PooledScore"/> uses
    /// the weight of every held-out row.</para>
    /// </remarks>
    /// <param name="plan">The regressor or pipeline to evaluate.</param>
    /// <param name="features">One row per observation.</param>
    /// <param name="targets">One target per row.</param>
    /// <param name="weights">One finite weight of 0 or more per row, with at least one above 0.</param>
    /// <param name="split">The rows that each fold holds out.</param>
    /// <param name="metric">The score, or null for <c>Metrics.RootMeanSquaredError</c>.</param>
    /// <param name="weightUse">Whether the fits, the scores or both use the weights.</param>
    /// <param name="options">Settings for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <exception cref="NotSupportedException">The fits need weights, and the plan does not support them. No fold is
    /// fitted.</exception>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a value or a
    /// weight is not valid, or every training row of a fold has weight 0.</exception>
    public static CrossValidationResult CrossValidateWeighted<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, double[] weights, ValidationSplit split, WeightedRegressionMetric? metric = null,
        WeightUse weightUse = WeightUse.FitAndScore, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
    {
        CheckWeightedInputs(plan, features, targets, weights, split, weightUse, cancellationToken);
        var weighted = weightUse == WeightUse.ScoreOnly ? null
            : plan is IWeightedRegressor<TModel> { AcceptsWeights: true } supported ? supported
            : throw RowWeights.NotSupported(plan is Regressor<TModel> regressor ? regressor.Last : plan);
        var run = FitOptions.Resolve(options);
        var (rows, _) = DenseData.ValidateTraining(features.AsReadOnlyTensorSpan(), targets, plan.AcceptsMissingFeatures);
        RowWeights.Check(weights, rows);
        return Run<TModel>(rows, targets, split, WeightedScore(metric, weights, weightUse), run, FitAndPredict,
            keepModels: false, cancellationToken);

        (TModel, double[]) FitAndPredict(int fold, int[] trainRows, double[] trainTargets, int[] testRows,
            FitOptions fitOptions, FoldMeasurements? measurements)
        {
            var training = SelectRows(features, trainRows, cancellationToken);
            TModel model;
            if (weighted is null)
            {
                model = plan.Fit(training, trainTargets, fitOptions, cancellationToken);
            }
            else
            {
                var trainWeights = RowWeights.Select(weights, trainRows);
                if (!trainWeights.AsSpan().ContainsAnyExcept(0))
                {
                    throw new ArgumentException($"Every training row of fold {fold} has weight 0.", nameof(weights));
                }

                model = weighted.FitWeighted(training, trainTargets, trainWeights, fitOptions, cancellationToken);
            }

            return (model, Predict(model, features, testRows, cancellationToken));
        }
    }

    /// <summary>Fits a classifier on each fold and scores its held-out probabilities with row weights.</summary>
    /// <remarks>
    /// The same weights apply to fitting and scoring unless <paramref name="weightUse"/> limits them to one.
    /// They do not change the split. The metric receives 1 for the positive label and 0 for the other label.
    /// The default is root mean squared error. A held-out set with no weight gets a score of NaN.
    /// Every training fold must contain both labels among the rows that count. All folds are checked before fitting.
    /// </remarks>
    /// <exception cref="NotSupportedException">The fits need weights and the plan cannot use them.</exception>
    /// <exception cref="ArgumentException">The shape, a feature, a label, a weight or the split is invalid, or a
    /// training fold lacks either label.</exception>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidateWeighted<TModel>(IBinaryClassifier<TModel> plan,
        Tensor<double> features, double[] targets, double[] weights, ValidationSplit split,
        WeightedRegressionMetric? metric = null, WeightUse weightUse = WeightUse.FitAndScore, FitOptions? options = null,
        CancellationToken cancellationToken = default) where TModel : IBinaryClassificationModel
    {
        CheckWeightedInputs(plan, features, targets, weights, split, weightUse, cancellationToken);
        var fitWeights = weightUse == WeightUse.ScoreOnly ? null : weights;
        if (fitWeights is not null && plan is not IWeightedBinaryClassifier<TModel> { AcceptsWeights: true })
        {
            throw RowWeights.ClassifierNotSupported(plan is BinaryClassifier<TModel> classifier ? classifier.Last : plan);
        }

        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(), acceptsMissingFeatures: plan.AcceptsMissingFeatures);
        RowWeights.Check(weights, targets.Length);
        var encoded = BinaryTargets.EncodeTraining(plan.LabelRule, targets);
        return Run(encoded.Length, encoded, split, WeightedScore(metric, weights, weightUse), run,
            FoldFitOf(plan, features, targets, cancellationToken, fitWeights), keepModels: false, cancellationToken,
            assignments => CheckFoldLabels(plan.LabelRule, encoded, assignments, split, fitWeights));
    }
#pragma warning restore RS0026

    private static void CheckWeightedInputs(object plan, Tensor<double> features, double[] targets, double[] weights,
        ValidationSplit split, WeightUse weightUse, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(weights);
        ArgumentNullException.ThrowIfNull(split);
        if (!Enum.IsDefined(weightUse))
        {
            throw new ArgumentOutOfRangeException(nameof(weightUse), weightUse, "The use of the weights is unknown.");
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private static RowMetric WeightedScore(WeightedRegressionMetric? metric, double[] weights, WeightUse weightUse)
    {
        metric ??= Metrics.RootMeanSquaredError;
        return (actual, predicted, selected) =>
        {
            if (weightUse == WeightUse.FitOnly)
            {
                var ones = new double[selected.Length];
                Array.Fill(ones, 1);
                return metric(actual, predicted, ones);
            }

            var scoreWeights = RowWeights.Select(weights, selected);
            return scoreWeights.AsSpan().ContainsAnyExcept(0) ? metric(actual, predicted, scoreWeights) : double.NaN;
        };
    }
}
