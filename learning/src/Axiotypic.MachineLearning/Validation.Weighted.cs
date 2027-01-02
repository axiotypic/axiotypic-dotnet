// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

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
        var fitWeights = weightUse == WeightUse.ScoreOnly ? null : weights;
        if (fitWeights is not null)
        {
            RequireWeightedFit(plan);
        }

        var run = FitOptions.Resolve(options);
        var (rows, _) = DenseData.ValidateTraining(features.AsReadOnlyTensorSpan(), targets, plan.AcceptsMissingFeatures);
        RowWeights.Check(weights, rows);
        return Run(rows, targets, split, WeightedScoring(metric, weights, weightUse), run,
            FoldFitOf(plan, features, cancellationToken, fitWeights: fitWeights), rule: null, keepModels: false,
            cancellationToken,
            assignments => CheckFoldWeights(fitWeights, assignments, split.Folds));
    }

    /// <summary>Fits a classifier on each fold and scores its held-out probabilities with row weights.</summary>
    /// <remarks>
    /// The same weights apply to fitting and scoring unless <paramref name="weightUse"/> limits them to one.
    /// They do not change the split. The metric receives 1 for the positive label and 0 for the other label.
    /// The default is root mean squared error. A held-out set with no weight gets a score of NaN.
    /// Every training fold must contain both labels among the rows that count. All folds are checked before fitting.
    /// </remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores encoded labels against positive-label probabilities. Null selects root mean
    /// squared error.</param>
    /// <param name="weightUse">Whether to weight fitting, scoring or both.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out positive-label probabilities in source order, fold scores and a pooled score.</returns>
    /// <exception cref="NotSupportedException">The fits need weights and the plan cannot use them.</exception>
    /// <exception cref="ArgumentException">The shape, a feature, a label, a weight or the split is invalid, or a
    /// training fold lacks either label.</exception>
    /// <exception cref="InvalidOperationException">A fitted classifier changed the label rule or returned
    /// an invalid probability.</exception>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidateWeighted<TModel>(IBinaryClassifier<TModel> plan,
        Tensor<double> features, double[] targets, double[] weights, ValidationSplit split,
        WeightedRegressionMetric? metric = null, WeightUse weightUse = WeightUse.FitAndScore, FitOptions? options = null,
        CancellationToken cancellationToken = default) where TModel : IBinaryClassificationModel
    {
        CheckWeightedInputs(plan, features, targets, weights, split, weightUse, cancellationToken);
        var fitWeights = weightUse == WeightUse.ScoreOnly ? null : weights;
        if (fitWeights is not null)
        {
            RequireWeightedFit(plan);
        }

        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(), acceptsMissingFeatures: plan.AcceptsMissingFeatures);
        RowWeights.Check(weights, targets.Length);
        var rule = plan.LabelRule;
        var encoded = BinaryTargets.EncodeTraining(rule, targets);
        return Run(encoded.Length, encoded, split, WeightedScoring(metric, weights, weightUse), run,
            FoldFitOf(plan, rule, features, targets, cancellationToken, fitWeights),
            rule, keepModels: false, cancellationToken,
            assignments => CheckFoldLabels(rule, encoded, assignments, split, fitWeights));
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

    private static void RequireWeightedFit<TModel>(IRegressor<TModel> plan)
        where TModel : IRegressionModel
    {
        if (plan is not IWeightedRegressor<TModel> { AcceptsWeights: true })
        {
            throw RowWeights.NotSupported(plan);
        }
    }

    private static void RequireWeightedFit<TModel>(IBinaryClassifier<TModel> plan)
        where TModel : IBinaryClassificationModel
    {
        if (plan is not IWeightedBinaryClassifier<TModel> { AcceptsWeights: true })
        {
            throw RowWeights.ClassifierNotSupported(plan);
        }
    }

    private static void RequireWeightedFit<TModel>(ISparseRegressor<TModel> plan)
        where TModel : ISparseRegressionModel
    {
        if (plan is not IWeightedSparseRegressor<TModel> { AcceptsWeights: true })
        {
            throw RowWeights.SparseNotSupported(plan);
        }
    }

    private static void RequireWeightedFit<TModel>(ISparseBinaryClassifier<TModel> plan)
        where TModel : ISparseBinaryClassificationModel
    {
        if (plan is not IWeightedSparseBinaryClassifier<TModel> { AcceptsWeights: true })
        {
            throw RowWeights.SparseNotSupported(plan);
        }
    }

    // Count positive rows instead of summing weights. Even a finite set of weights can overflow a sum.
    private static void CheckFoldWeights(double[]? weights, int[] assignments, int folds)
    {
        if (weights is null)
        {
            return;
        }

        var positive = 0;
        var heldOut = new int[folds];
        for (var row = 0; row < weights.Length; row++)
        {
            if (weights[row] > 0)
            {
                positive++;
                if (assignments[row] is var fold and not FoldAssignment.NotHeldOut)
                {
                    heldOut[fold]++;
                }
            }
        }

        for (var fold = 0; fold < folds; fold++)
        {
            if (heldOut[fold] == positive)
            {
                throw new ArgumentException($"Every training row of fold {fold} has weight 0.", nameof(weights));
            }
        }
    }

    private static TModel FitPlan<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, double[]? weights, FitOptions options, CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => weights is null ? plan.Fit(features, targets, options, cancellationToken)
            : ((IWeightedRegressor<TModel>)plan).FitWeighted(
                features, targets, weights, options, cancellationToken);

    private static TModel FitPlan<TModel>(IBinaryClassifier<TModel> plan, LabelRule rule, Tensor<double> features,
        double[] targets, double[]? weights, FitOptions options, CancellationToken cancellationToken)
        where TModel : IBinaryClassificationModel
    {
        var model = weights is null ? plan.Fit(features, targets, options, cancellationToken)
            : ((IWeightedBinaryClassifier<TModel>)plan).FitWeighted(
                features, targets, weights, options, cancellationToken);
        BinaryTargets.CheckRule(rule, model.LabelRule);
        return model;
    }

    private static TModel FitPlan<TModel>(ISparseRegressor<TModel> plan, SparseMatrix<double> features,
        double[] targets, double[]? weights, FitOptions options, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => weights is null ? plan.Fit(features, targets, options, cancellationToken)
            : ((IWeightedSparseRegressor<TModel>)plan).FitWeighted(
                features, targets, weights, options, cancellationToken);

    private static TModel FitPlan<TModel>(ISparseBinaryClassifier<TModel> plan, LabelRule rule,
        SparseMatrix<double> features, double[] targets, double[]? weights, FitOptions options,
        CancellationToken cancellationToken)
        where TModel : ISparseBinaryClassificationModel
    {
        var model = weights is null ? plan.Fit(features, targets, options, cancellationToken)
            : ((IWeightedSparseBinaryClassifier<TModel>)plan).FitWeighted(
                features, targets, weights, options, cancellationToken);
        BinaryTargets.CheckRule(rule, model.LabelRule);
        return model;
    }

    private static Scoring WeightedScoring(WeightedRegressionMetric? metric, double[] weights, WeightUse weightUse)
    {
        if (metric is null)
        {
            return new(s_defaultScores.WithWeights(weights, weightUse), classifier: false);
        }

        return new((actual, predicted, selected) =>
        {
            if (weightUse == WeightUse.FitOnly)
            {
                var ones = new double[selected.Length];
                Array.Fill(ones, 1);
                return metric(actual, predicted, ones);
            }

            var scoreWeights = RowWeights.Select(weights, selected);
            return scoreWeights.AsSpan().ContainsAnyExcept(0) ? metric(actual, predicted, scoreWeights) : double.NaN;
        });
    }
}
