// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

public static partial class FrameValidation
{
    // Scores come first for positional F# calls. The ridge overload takes a plan first.
#pragma warning disable RS0026 // The required first arguments distinguish classifier and ridge calls.
    /// <summary>Scores the probabilities of the positive label on rows left out of each fit.</summary>
    /// <remarks>
    /// <para>
    /// Metrics receive 1 for the positive label and 0 for the other label, even when the
    /// original labels are different. A Brier score averages squared probability errors.
    /// For a positive case with predicted probability 0.6, the squared error is
    /// <c>(0.6 − 1)² = 0.16</c>. Accuracy instead counts that decision as correct at a
    /// threshold of 0.5. The first measure in <paramref name="scores"/> gives the pooled score.
    /// </para>
    /// <para>
    /// With <see cref="ValidationScores.KeepModels"/>, <c>FoldModels[FoldAssignments[i]]</c>
    /// made the prediction for tested row <c>i</c>. Skip rows with assignment −1.
    /// </para>
    /// </remarks>
    /// <param name="scores">Measures and reporting options. Decision scores must use the classifier's labels.
    /// Use <see cref="WeightUse.ScoreOnly"/> to weight scores without changing any fit.</param>
    /// <param name="classifier">The feature rules, classifier and positive label to use for each training set.</param>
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
        FrameLogisticPlan classifier, IReadOnlyDataFrame data, ColumnRef<double> target, ValidationSplit split,
        FitOptions? options = null, ColumnRef? splitKey = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(split);
        var (rule, labels, fit) = Prepare(classifier, data, target, splitKey, cancellationToken);
        return Validation.RunFrameClassifier(scores, rule, labels, split, options, fit(null), cancellationToken);
    }

    /// <summary>Scores the probabilities of the positive label on rows left out of each fit, with the default
    /// options.</summary>
    /// <remarks>
    /// This gives the same result as the overload with options. An F# function that passes on its arguments can leave out
    /// their types, and F# then infers a plan for two labels.
    /// </remarks>
    /// <param name="scores">Measures and reporting options. Decision scores must use the classifier's labels.
    /// Use <see cref="WeightUse.ScoreOnly"/> to weight scores without changing any fit.</param>
    /// <param name="classifier">The feature rules, classifier and positive label to use for each training set.</param>
    /// <param name="data">The frame in the row order used by the split.</param>
    /// <param name="target">The outcome column. Each training set must contain both labels.</param>
    /// <param name="split">A rule that holds each row out at most once.</param>
    /// <returns>Positive-label probabilities in source order, fold assignments, scores and any requested models
    /// and timings. Training-only rows have probability NaN and assignment −1.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The columns, labels, split, scores or weights are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fold failed to fit or predict, or the progress monitor was reused.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    public static CrossValidationResult<FittedFrameLogistic> CrossValidate(ValidationScores scores,
        FrameLogisticPlan classifier, IReadOnlyDataFrame data, ColumnRef<double> target, ValidationSplit split) =>
        CrossValidate(scores, classifier, data, target, split, options: null, splitKey: null, CancellationToken.None);

    /// <summary>Fits a frame classifier on repeated or explicit training sets and scores each test set.</summary>
    /// <remarks>
    /// Within a repetition the method averages probabilities for the same row before computing
    /// the pooled score. For example, probabilities 0.3 and 0.9 give 0.6. At the default threshold
    /// this gives a positive decision for the pooled accuracy, even though the two splits disagree.
    /// Each split still scores its own prediction. Both labels must occur in every training set.
    /// </remarks>
    /// <param name="scores">Measures and reporting options. Decision scores must use the classifier's labels.
    /// Use <see cref="WeightUse.ScoreOnly"/> to weight scores without changing any fit.</param>
    /// <param name="classifier">The feature rules, classifier and positive label to use for each training set.</param>
    /// <param name="data">The frame in the row order used by the splits.</param>
    /// <param name="target">The outcome column. Each training set must contain both labels.</param>
    /// <param name="split">Repeated draws of a rule, forward windows or explicit lists of training and test rows.</param>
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
        ValidationScores scores, FrameLogisticPlan classifier, IReadOnlyDataFrame data, ColumnRef<double> target,
        SplitSequence split, FitOptions? options = null, ColumnRef? splitKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(split);
        var (rule, labels, fit) = Prepare(classifier, data, target, splitKey, cancellationToken);
        return Validation.RunRepeatedFrameClassifier(scores, rule, labels, split, options, fit, cancellationToken);
    }
#pragma warning restore RS0026

    private static (LabelRule Rule, double[] Labels, Func<int?, Validation.FoldFit<FittedFrameLogistic>> Fit)
        Prepare(FrameLogisticPlan classifier, IReadOnlyDataFrame data, ColumnRef<double> target,
            ColumnRef? splitKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(target);
        var predictors = BindPredictors(classifier, data, target, splitKey, cancellationToken, out var response);
        var labels = response.ToArray();
        return (classifier.LabelRule, labels, FoldFits(classifier, predictors, labels, cancellationToken));
    }

    private static ReadOnlyDataFrame BindPredictors(FrameLogisticPlan classifier, IReadOnlyDataFrame data,
        ColumnRef<double> target, ColumnRef? splitKey, CancellationToken cancellationToken,
        out ReadOnlySpan<double> response)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var columns = new ReadOnlySeries[classifier.Features.Inputs.Fields.Count];
        classifier.Features.Bind(data, target, splitKey, nameof(data), out response, columns);
        return ReadOnlyDataFrame.Create(columns);
    }

    private static Func<int?, Validation.FoldFit<FittedFrameLogistic>> FoldFits(FrameLogisticPlan classifier,
        ReadOnlyDataFrame predictors, double[] labels, CancellationToken cancellationToken) =>
        repetition => FoldFitOf<double, FittedFrameLogistic>(predictors,
            (_, rows) => MulticlassTargets.Select<double>(labels, rows),
            (training, observed, options, rows, out matrix) =>
                classifier.Fit(training, observed, options, rows, cancellationToken, out matrix),
            (fitted, rows, sourceRows) => fitted.PredictProbabilities(rows, sourceRows),
            (fitted, matrix, _) =>
            {
                var probabilities = new double[matrix.RowCount];
                fitted.Model.PredictProbabilitiesInto(matrix.AsTensorSpan(), probabilities);
                return probabilities;
            },
            repetition, cancellationToken);
}
