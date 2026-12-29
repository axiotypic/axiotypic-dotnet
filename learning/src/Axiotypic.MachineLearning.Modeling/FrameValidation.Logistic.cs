// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

public static partial class FrameValidation
{
    // Put scores first so F# can still infer the type of an unannotated ridge plan.
#pragma warning disable RS0026 // The required first arguments distinguish classifier and ridge calls.
    /// <summary>Scores the probabilities of the positive label on rows left out of each fit.</summary>
    /// <remarks>Metrics receive 1 for the positive label and 0 for the other label. If you keep the models,
    /// <c>FoldModels[FoldAssignments[i]]</c> made the prediction for tested row <c>i</c>.</remarks>
    /// <param name="scores">Measures and reporting options. Decision scores must use the classifier's labels.
    /// Use <see cref="WeightUse.ScoreOnly"/> to weight scores without changing any fit.</param>
    /// <param name="plan">The feature rules, classifier and positive label to use for each training set.</param>
    /// <param name="data">The frame in the row order used by the split.</param>
    /// <param name="target">The outcome column. Each training set must contain both labels.</param>
    /// <param name="split">A rule that holds each row out at most once.</param>
    /// <param name="options">Optional seed and positive worker limit.</param>
    /// <param name="splitKey">A column to exclude from predictors and outcome. The split determines the groups.</param>
    /// <param name="cancellationToken">A token for canceling validation.</param>
    /// <returns>Positive-label probabilities in source order, fold assignments, scores and any requested models
    /// and timings. Training-only rows have probability NaN and assignment −1.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The columns, labels, split, scores, weights or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fold failed to fit or predict, or the progress monitor was reused.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled validation.</exception>
    public static CrossValidationResult<FittedFrameLogistic> CrossValidate(ValidationScores scores,
        FrameLogisticPlan plan, IReadOnlyDataFrame data, ColumnRef<double> target, ValidationSplit split,
        FitOptions? options = null, ColumnRef? splitKey = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(split);
        var (rule, labels, fit) = Prepare(plan, data, target, splitKey, cancellationToken);
        return Validation.RunFrameClassifier(scores, rule, labels, split, options, fit, cancellationToken);
    }

    /// <summary>Fits a frame classifier on repeated or explicit training sets and scores each test set.</summary>
    /// <param name="scores">Measures and reporting options. Decision scores must use the classifier's labels.
    /// Use <see cref="WeightUse.ScoreOnly"/> to weight scores without changing any fit.</param>
    /// <param name="plan">The feature rules, classifier and positive label to use for each training set.</param>
    /// <param name="data">The frame in the row order used by the splits.</param>
    /// <param name="target">The outcome column. Each training set must contain both labels.</param>
    /// <param name="split">Repeated draws of a rule or explicit lists of training and test rows.</param>
    /// <param name="options">Optional seed and positive worker limit.</param>
    /// <param name="splitKey">A column to exclude from predictors and outcome. The split determines the groups.</param>
    /// <param name="cancellationToken">A token for canceling validation.</param>
    /// <returns>Each positive-label probability with its repetition, split and original row. The pooled score
    /// for a repetition uses the mean probability where several splits test the same row.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The columns, labels, splits, scores, weights or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fold failed to fit or predict, or the progress monitor was reused.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled validation.</exception>
    public static RepeatedValidationResult<FittedFrameLogistic> CrossValidateRepeated(
        ValidationScores scores, FrameLogisticPlan plan, IReadOnlyDataFrame data, ColumnRef<double> target,
        SplitSequence split, FitOptions? options = null, ColumnRef? splitKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(split);
        var (rule, labels, fit) = Prepare(plan, data, target, splitKey, cancellationToken);
        return Validation.RunRepeatedFrameClassifier(scores, rule, labels, split, options, fit, cancellationToken);
    }
#pragma warning restore RS0026

    private static (LabelRule Rule, double[] Labels, Validation.FoldFit<FittedFrameLogistic> Fit) Prepare(
        FrameLogisticPlan plan, IReadOnlyDataFrame data, ColumnRef<double> target, ColumnRef? splitKey,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        var columns = new ReadOnlySeries[plan.Features.Inputs.Fields.Count];
        plan.Features.Bind(data, target, splitKey, nameof(data), out var response, columns);
        var predictors = ReadOnlyDataFrame.Create(columns);
        var labels = response.ToArray();
        return (plan.LabelRule, labels, Fit);

        (FittedFrameLogistic, double[]) Fit(int fold, int[] trainRows, double[] _, int[] testRows,
            FitOptions options, Validation.FoldMeasurements? measurements)
        {
            var step = "training";
            try
            {
                // The runner scores 0 and 1. Fit on the original labels, even when 0 is the event.
                var training = new FrameColumnIndex(predictors.TakeRows(trainRows));
                var observed = RowWeights.Select(labels, trainRows);
                measurements?.StartFit();
                var fitted = plan.Fit(training, observed, options, trainRows, cancellationToken, out var matrix);
                measurements?.StartPrediction();
                cancellationToken.ThrowIfCancellationRequested();
                step = "predicting";
                var predictions = fitted.PredictProbabilities(predictors.TakeRows(testRows), testRows);
                measurements?.EndPrediction();
                if (measurements is { IncludeTraining: true })
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var probabilities = new double[trainRows.Length];
                    fitted.Model.PredictProbabilitiesInto(matrix.AsTensorSpan(), probabilities);
                    measurements.TrainingPredictions = probabilities;
                }

                return (fitted, predictions);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or ArithmeticException)
            {
                throw new InvalidOperationException($"Fold {fold} failed while {step}. {error.Message}", error);
            }
        }
    }
}
