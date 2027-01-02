// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    // These have optional parameters, unlike the overloads for a regressor. If a function in F# 11 passes on a plan
    // without a type, the compiler prefers an overload that leaves no parameter out. A call with features and a metric
    // then still means a regressor. The priorities are for C#, where null or new() as the fifth argument means the
    // options, and for the preview version of F#.
    //
    // RS0026 and RS0027 keep a call from matching two overloads if a later release adds a parameter to one of them.
    // The types of the plan and the features tell these apart, and so does the required metric.
#pragma warning disable RS0026, RS0027 // Overloads with optional parameters

    /// <summary>Fits and tests a classifier on each fold of a split, and scores its probabilities with root mean
    /// squared error.</summary>
    /// <remarks>The error of a row is its distance from 1 if the row has the positive label, and from 0 if it has the
    /// negative label. The square of the score is known as the Brier score. The report shows the name
    /// <c>RootMeanSquaredError</c>.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One original label per row. Both labels must occur in each training set.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out positive-label probabilities in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a target is not
    /// one of the two labels of the plan, a fold trains on one label only, a feature is infinite, or a feature is missing
    /// and the plan does not accept it.</exception>
    /// <exception cref="InvalidOperationException">A fitted classifier changed the label rule or returned
    /// an invalid probability.</exception>
    [OverloadResolutionPriority(-5)]
    public static CrossValidationResult CrossValidate<TModel>(IBinaryClassifier<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => Validate(plan, features, targets, split, DefaultScoring, options, cancellationToken);

    /// <summary>Fits and tests a classifier on each fold of a split, and scores each fold and all the probabilities
    /// together.</summary>
    /// <remarks>
    /// <para>
    /// <see cref="CrossValidationResult.Predictions"/> holds the probability of the positive label for each held-out row.
    /// The metric gets these probabilities. As targets it gets 1 for the positive label and 0 for the negative label,
    /// whatever the two labels are.
    /// </para>
    /// <para>
    /// A classifier needs training rows with both labels. If a fold would train on one label only, the call fails before
    /// it fits any fold, and the message names the first such fold. <see cref="Splits.StratifiedKFold"/> avoids this.
    /// </para>
    /// <para>
    /// The rules for rows that no fold holds out, several workers, failed folds and cancellation are the same as for a
    /// regressor.
    /// </para>
    /// </remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One original label per row. Both labels must occur in each training set.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores 0 or 1 against the probability of the positive label.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out positive-label probabilities in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a target is not
    /// one of the two labels of the plan, a fold trains on one label only, a feature is infinite, or a feature is missing
    /// and the plan does not accept it.</exception>
    /// <exception cref="InvalidOperationException">A fitted classifier changed the label rule or returned
    /// an invalid probability.</exception>
    [OverloadResolutionPriority(-6)]
    public static CrossValidationResult CrossValidate<TModel>(IBinaryClassifier<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split, RegressionMetric metric, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => Validate(plan, features, targets, split, Unnamed(metric), options, cancellationToken);

    /// <summary>Fits and tests a classifier on each fold of a split of sparse features, and scores its probabilities with
    /// root mean squared error.</summary>
    /// <remarks>The error of a row is its distance from 1 if the row has the positive label, and from 0 if it has the
    /// negative label. The square of the score is known as the Brier score. The report shows the name
    /// <c>RootMeanSquaredError</c>.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One original label per row. Both labels must occur in each training set.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out positive-label probabilities in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a target is not
    /// one of the two labels of the plan, a fold trains on one label only, a feature is infinite, or a feature is missing
    /// and the plan does not accept it.</exception>
    /// <exception cref="InvalidOperationException">A fitted classifier changed the label rule or returned
    /// an invalid probability.</exception>
    [OverloadResolutionPriority(-8)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseBinaryClassifier<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => Validate(plan, features, targets, split, DefaultScoring, options, cancellationToken);

    /// <summary>Fits and tests a classifier on each fold of a split of sparse features, and scores each fold and all the
    /// probabilities together.</summary>
    /// <remarks>
    /// The predictions, the metric and the refusal of a fold with one label are the same as for dense features. Each fit
    /// receives a sparse matrix with only the training rows, in source order. It keeps every column, including those with
    /// no entry in a training row.
    /// </remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One original label per row. Both labels must occur in each training set.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores 0 or 1 against the probability of the positive label.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out positive-label probabilities in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a target is not
    /// one of the two labels of the plan, a fold trains on one label only, a feature is infinite, or a feature is missing
    /// and the plan does not accept it.</exception>
    /// <exception cref="InvalidOperationException">A fitted classifier changed the label rule or returned
    /// an invalid probability.</exception>
    [OverloadResolutionPriority(-9)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseBinaryClassifier<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => Validate(plan, features, targets, split, Unnamed(metric), options, cancellationToken);
#pragma warning restore RS0026, RS0027

    private static CrossValidationResult Validate<TModel>(IBinaryClassifier<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split, Scoring scoring, FitOptions? options, CancellationToken cancellationToken)
        where TModel : IBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        cancellationToken.ThrowIfCancellationRequested();

        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(), acceptsMissingFeatures: plan.AcceptsMissingFeatures);
        var rule = plan.LabelRule;
        return RunClassifier(rule, targets, split, scoring, run,
            FoldFitOf(plan, rule, features, targets, cancellationToken), cancellationToken);
    }

    private static CrossValidationResult Validate<TModel>(ISparseBinaryClassifier<TModel> plan, SparseMatrix<double> features,
        double[] targets, ValidationSplit split, Scoring scoring, FitOptions? options, CancellationToken cancellationToken)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        cancellationToken.ThrowIfCancellationRequested();

        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features, plan.AcceptsMissingFeatures);
        var rule = plan.LabelRule;
        return RunClassifier(rule, targets, split, scoring, run,
            FoldFitOf(plan, rule, features, targets, cancellationToken), cancellationToken);
    }

    private static FoldFit<TModel> FoldFitOf<TModel>(IBinaryClassifier<TModel> plan, LabelRule rule,
        Tensor<double> features, double[] targets, CancellationToken cancellationToken, double[]? fitWeights = null)
        where TModel : IBinaryClassificationModel
        => FoldFitOf(rows => SelectRows(features, rows, cancellationToken),
            (_, training, labels, weights, options) =>
                FitPlan(plan, rule, training, labels, weights, options, cancellationToken),
            (model, rows, probabilities) => model.PredictProbabilitiesInto(rows.AsReadOnlyTensorSpan(), probabilities),
            cancellationToken, fitWeights, targets);

    private static FoldFit<TModel> FoldFitOf<TModel>(ISparseBinaryClassifier<TModel> plan, LabelRule rule,
        SparseMatrix<double> features, double[] targets, CancellationToken cancellationToken,
        double[]? fitWeights = null)
        where TModel : ISparseBinaryClassificationModel
        => FoldFitOf(rows => SelectRows(features, rows, cancellationToken),
            (_, training, labels, weights, options) =>
                FitPlan(plan, rule, training, labels, weights, options, cancellationToken),
            (model, rows, probabilities) => model.PredictProbabilitiesInto(rows, probabilities),
            cancellationToken, fitWeights, targets);

    private static void CheckProbabilities(double[] values, int[] rows, int fold, Exception? error = null)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] is not (>= 0 and <= 1))
            {
                throw new InvalidOperationException($"The classifier in fold {fold} returned {values[i]} for row {rows[i]}. "
                    + "A probability must be between 0 and 1.", error);
            }
        }
    }

    private static CrossValidationResult RunClassifier<TModel>(LabelRule rule, double[] targets, ValidationSplit split,
        Scoring scoring, FitOptions run, FoldFit<TModel> fitAndPredict, CancellationToken cancellationToken)
    {
        var encoded = BinaryTargets.EncodeTraining(rule, targets);
        return Run(encoded.Length, encoded, split, scoring, run, fitAndPredict,
            rule, keepModels: false, cancellationToken, assignments => CheckFoldLabels(rule, encoded, assignments, split));
    }

    // A classifier needs both labels in each training set. A regressor needs one row with a positive weight.
    private static void CheckFolds(LabelRule? rule, double[] targets, int[] assignments, ValidationSplit split,
        double[]? weights, [CallerArgumentExpression(nameof(split))] string? parameter = null)
    {
        if (rule is null)
        {
            CheckFoldWeights(weights, assignments, split.Folds);
        }
        else
        {
            CheckFoldLabels(rule, targets, assignments, split, weights, parameter);
        }
    }

    // Finds the first fold whose training rows all have one label, before any fold is fitted.
    private static void CheckFoldLabels(LabelRule rule, double[] encoded, int[] assignments, ValidationSplit split,
        double[]? weights = null, [CallerArgumentExpression(nameof(split))] string? parameter = null)
    {
        var heldOut = new int[split.Folds];
        var heldOutPositive = new int[split.Folds];
        var rows = 0;
        var positive = 0;
        for (var row = 0; row < assignments.Length; row++)
        {
            if (weights?[row] == 0)
            {
                continue;
            }

            rows++;
            positive += (int)encoded[row];
            if (assignments[row] is var fold and not FoldAssignment.NotHeldOut)
            {
                heldOut[fold]++;
                heldOutPositive[fold] += (int)encoded[row];
            }
        }

        for (var fold = 0; fold < split.Folds; fold++)
        {
            if (rows == heldOut[fold])
            {
                throw new ArgumentException($"Every training row of fold {fold} has weight 0.", nameof(weights));
            }

            if (rule.FindOnlyLabel(rows - heldOut[fold], positive - heldOutPositive[fold]) is { } label)
            {
                if (split is StratifiedGroupSplit)
                {
                    var missing = positive == heldOutPositive[fold] ? rule.PositiveLabel : rule.NegativeLabel;
                    var which = missing.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var weight = weights is null ? "" : " with positive weight";
                    throw new ArgumentException($"The training rows of fold {fold} have no examples of class {which}"
                        + $"{weight}. A classifier needs both labels. Keeping groups together can leave a class "
                        + "entirely in the test fold.", weights is null ? parameter : nameof(weights));
                }

                if (weights is not null)
                {
                    throw new ArgumentException($"Every training row with positive weight in fold {fold} has the label "
                        + $"{label}, but a classifier needs positive weight for both labels.", nameof(weights));
                }

                throw new ArgumentException($"Every row that fold {fold} trains on has the label {label}, but a "
                    + "classifier needs rows with both labels. A split by class, such as Splits.StratifiedKFold, keeps "
                    + "both in the training rows of every fold.", parameter);
            }
        }
    }
}
