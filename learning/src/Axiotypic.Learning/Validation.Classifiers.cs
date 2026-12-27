// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

public static partial class Validation
{
    // These have optional parameters, unlike the overloads for a regressor. If a function in F# 11 passes on a plan
    // without a type, the compiler prefers an overload that leaves no parameter out. A call with features and a metric
    // then still means a regressor. The priorities are for C#, where null or new() as the fifth argument means the
    // options, and for the preview version of F#.
    //
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // The types of the plan and the features tell these apart, and so does the required metric.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Fits and tests a classifier on each fold of a split, and scores its probabilities with root mean
    /// squared error.</summary>
    /// <remarks>The error of a row is its distance from 1 if the row has the positive label, and from 0 if it has the
    /// negative label. The square of the score is known as the Brier score.</remarks>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a target is not
    /// one of the two labels of the plan, a fold trains on one label only, a feature is infinite, or a feature is missing
    /// and the plan does not accept it.</exception>
    [OverloadResolutionPriority(-5)]
    public static CrossValidationResult CrossValidate<TModel>(IBinaryClassifier<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, options, cancellationToken);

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
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a target is not
    /// one of the two labels of the plan, a fold trains on one label only, a feature is infinite, or a feature is missing
    /// and the plan does not accept it.</exception>
    [OverloadResolutionPriority(-6)]
    public static CrossValidationResult CrossValidate<TModel>(IBinaryClassifier<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split, RegressionMetric metric, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        ArgumentNullException.ThrowIfNull(metric);
        cancellationToken.ThrowIfCancellationRequested();

        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(), acceptsMissingFeatures: plan.AcceptsMissingFeatures);
        return RunClassifier<TModel>(plan.LabelRule, targets, split, metric, run, FitAndPredict, cancellationToken);

        (TModel, double[]) FitAndPredict(int fold, int[] trainRows, double[] trainTargets, int[] testRows,
            FitOptions fitOptions)
        {
            var model = plan.Fit(SelectRows(features, trainRows, cancellationToken), trainTargets, fitOptions,
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var probabilities = new double[testRows.Length];
            model.PredictProbabilitiesInto(
                SelectRows(features, testRows, cancellationToken).AsReadOnlyTensorSpan(), probabilities);
            return (model, probabilities);
        }
    }

    /// <summary>Fits and tests a classifier on each fold of a split of sparse features, and scores its probabilities with
    /// root mean squared error.</summary>
    /// <remarks>The error of a row is its distance from 1 if the row has the positive label, and from 0 if it has the
    /// negative label. The square of the score is known as the Brier score.</remarks>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a target is not
    /// one of the two labels of the plan, a fold trains on one label only, a feature is infinite, or a feature is missing
    /// and the plan does not accept it.</exception>
    [OverloadResolutionPriority(-8)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseBinaryClassifier<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, options, cancellationToken);

    /// <summary>Fits and tests a classifier on each fold of a split of sparse features, and scores each fold and all the
    /// probabilities together.</summary>
    /// <remarks>
    /// The predictions, the metric and the refusal of a fold with one label are the same as for dense features. Each fit
    /// receives a sparse matrix with only the training rows, in source order. It keeps every column, including those with
    /// no entry in a training row.
    /// </remarks>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a target is not
    /// one of the two labels of the plan, a fold trains on one label only, a feature is infinite, or a feature is missing
    /// and the plan does not accept it.</exception>
    [OverloadResolutionPriority(-9)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseBinaryClassifier<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        ArgumentNullException.ThrowIfNull(metric);
        cancellationToken.ThrowIfCancellationRequested();

        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features, plan.AcceptsMissingFeatures);
        return RunClassifier<TModel>(plan.LabelRule, targets, split, metric, run, FitAndPredict, cancellationToken);

        (TModel, double[]) FitAndPredict(int fold, int[] trainRows, double[] trainTargets, int[] testRows,
            FitOptions fitOptions)
        {
            var model = plan.Fit(SelectRows(features, trainRows, cancellationToken), trainTargets, fitOptions,
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var probabilities = new double[testRows.Length];
            model.PredictProbabilitiesInto(SelectRows(features, testRows, cancellationToken), probabilities);
            return (model, probabilities);
        }
    }
#pragma warning restore RS0026

    // Scores with 1 and 0 in place of the labels, but fits each fold to the labels themselves.
    private static CrossValidationResult RunClassifier<TModel>(LabelRule rule, double[] targets, ValidationSplit split,
        RegressionMetric metric, FitOptions run, FoldFit<TModel> fitAndPredict, CancellationToken cancellationToken)
    {
        var encoded = BinaryTargets.EncodeTraining(rule, targets);
        return Run<TModel>(encoded.Length, encoded, split, (actual, predicted, _) => metric(actual, predicted), run,
            (fold, trainRows, _, testRows, options) =>
                fitAndPredict(fold, trainRows, Array.ConvertAll(trainRows, row => targets[row]), testRows, options),
            keepModels: false, cancellationToken, CheckFolds);

        // Finds the first fold whose training rows all have one label, before any fold is fitted.
        void CheckFolds(int[] assignments)
        {
            var heldOut = new int[split.Folds];
            var heldOutPositive = new int[split.Folds];
            for (var row = 0; row < assignments.Length; row++)
            {
                if (assignments[row] is var fold and not FoldAssignment.NotHeldOut)
                {
                    heldOut[fold]++;
                    heldOutPositive[fold] += (int)encoded[row];
                }
            }

            var positive = BinaryTargets.CountPositive(encoded);
            for (var fold = 0; fold < split.Folds; fold++)
            {
                if (rule.FindOnlyLabel(encoded.Length - heldOut[fold], positive - heldOutPositive[fold]) is { } label)
                {
                    throw new ArgumentException($"Every row that fold {fold} trains on has the label {label}, but a "
                        + "classifier needs rows with both labels. A split by class, such as Splits.StratifiedKFold, keeps "
                        + "both in the training rows of every fold.", nameof(split));
                }
            }
        }
    }
}
