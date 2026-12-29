// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Tests how well a ridge or binary logistic plan predicts rows left out of training.</summary>
/// <remarks>
/// Each fold has a training set and a test set. Learning the fill values, scales, levels and coefficients
/// on the training set alone keeps test observations from influencing the fit. To allow a level that
/// occurs only in the test set, declare it in advance or reserve an indicator for unseen values.
/// <para>Use <see cref="Splits.GroupKFold{T}"/> with group labels to keep related observations together.
/// Keep columns and comparers stable throughout the call. With multiple workers, metrics and comparers
/// must allow concurrent calls. Custom metric exceptions propagate. A failed fold stops the run.
/// Fold and source row numbers start at zero.</para>
/// </remarks>
public static partial class FrameValidation
{
#pragma warning disable RS0026 // The required first arguments distinguish ridge and classifier calls.
    /// <summary>Scores each fold and all held-out rows together.</summary>
    /// <param name="plan">The feature rules and ridge regressor to fit separately on each training set.</param>
    /// <param name="data">The nonempty frame in the row order used by the split.</param>
    /// <param name="target">A double response with a finite value in every row, including any omitted rows.</param>
    /// <param name="split">A rule that holds each row out at most once. Use <see cref="Splits.FromAssignments"/>
    /// to supply the test fold for each row.</param>
    /// <param name="metric">A function of observed and predicted responses, called per fold and on all test rows together.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="splitKey">Optional column to reserve for splitting. Its name must differ from the response
    /// and predictors. The supplied split determines which rows stay together.</param>
    /// <param name="cancellationToken">A token for canceling validation.</param>
    /// <returns>Predictions in source order, fold assignments and scores. A training-only row has assignment
    /// −1 and prediction NaN and contributes nothing to the scores.</returns>
    /// <remarks>
    /// <see cref="CrossValidationResult.MeanFoldScore"/> gives every fold equal weight.
    /// <see cref="CrossValidationResult.PooledScore"/> applies the metric once to all held-out predictions.
    /// For two one-row folds with errors 0 and 4, the mean of the fold root mean squared errors is 2.
    /// The pooled score is <c>sqrt((0² + 4²) / 2)</c>, about 2.83.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The columns, response values, split or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fold failed to fit or predict. The inner exception gives the cause.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled validation.</exception>
    public static CrossValidationResult CrossValidate(FrameRidgePlan plan, IReadOnlyDataFrame data,
        ColumnRef<double> target, ValidationSplit split, RegressionMetric metric, FitOptions? options = null,
        ColumnRef? splitKey = null, CancellationToken cancellationToken = default) =>
        Validate(plan, data, target, split, metric, options, splitKey, keepModels: false, cancellationToken);

    /// <summary>Scores held-out rows and keeps each fitted encoder and regression.</summary>
    /// <param name="plan">The feature rules and ridge regressor to fit separately on each training set.</param>
    /// <param name="data">The nonempty frame in the row order used by the split.</param>
    /// <param name="target">A double response with a finite value in every row, including any omitted rows.</param>
    /// <param name="split">A rule that holds each row out at most once. Use <see cref="Splits.FromAssignments"/>
    /// to supply the test fold for each row.</param>
    /// <param name="metric">A function of observed and predicted responses, called per fold and on all test rows together.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="splitKey">Optional column to reserve for splitting. Its name must differ from the response
    /// and predictors. The supplied split determines which rows stay together.</param>
    /// <param name="cancellationToken">A token for canceling validation.</param>
    /// <returns>Predictions in source order, validation scores and a model for each fold in fold order.
    /// For a tested row <c>i</c>,
    /// <c>FoldModels[FoldAssignments[i]]</c> made its prediction. Skip rows with assignment −1.</returns>
    /// <example>
    /// Train on the first two rows. The missing test value becomes their mean, 1. At that point the fitted
    /// line predicts the mean training score, 4. The single test score is 5, so the root mean squared error is 1.
    /// <code>
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    ///
    /// ReadOnlyDataFrame data =
    /// [
    ///     ReadOnlySeries.Create([0d, 2, double.NaN], "hours"),
    ///     ReadOnlySeries.Create([2d, 6, 5], "score")
    /// ];
    /// var plan = Features.Combine(Col.Named&lt;double&gt;("hours").ImputeMean())
    ///     .Then(Regressors.Ridge(penalty: 1));
    /// var result = FrameValidation.CrossValidateWithModels(plan, data, Col.Named&lt;double&gt;("score"),
    ///     Splits.FromAssignments([-1, -1, 0]), Metrics.RootMeanSquaredError);
    /// var prediction = result.Predictions[2]; // 4
    /// var error = result.PooledScore; // 1
    /// var encoder = result.FoldModels[0].Encoder;
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The columns, response values, split or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fold failed to fit or predict. The inner exception gives the cause.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled validation.</exception>
    public static CrossValidationResult<FittedFrameRidge> CrossValidateWithModels(FrameRidgePlan plan,
        IReadOnlyDataFrame data, ColumnRef<double> target, ValidationSplit split, RegressionMetric metric,
        FitOptions? options = null, ColumnRef? splitKey = null, CancellationToken cancellationToken = default) =>
        (CrossValidationResult<FittedFrameRidge>)Validate(plan, data, target, split, metric, options, splitKey,
            keepModels: true, cancellationToken);

    /// <summary>Evaluates repeated splits or explicit lists of training and test rows.</summary>
    /// <param name="plan">The feature rules and ridge regressor to fit separately on each training set.</param>
    /// <param name="data">The nonempty frame in the row order used by the split.</param>
    /// <param name="target">A double response with a finite value in every row, including any omitted rows.</param>
    /// <param name="split">A sequence from <see cref="Splits.Repeat"/> or <see cref="Splits.FromRows"/>.
    /// For a gap between training and testing, omit those rows from both lists in a <see cref="RowSplit"/>.</param>
    /// <param name="scores">Unweighted regression measures and reporting options, or null for root mean squared
    /// error. Set <see cref="ValidationScores.KeepModels"/> to retain the fitted plans.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="splitKey">Optional column to reserve for splitting. Its name must differ from the response
    /// and predictors. The supplied split determines which rows stay together.</param>
    /// <param name="cancellationToken">A token for canceling validation.</param>
    /// <returns>Test predictions in repetition, split and test row order, counts per source row and scores
    /// per repetition. Rows never tested have a count of zero.</returns>
    /// <remarks>Each repetition contributes equally to the mean pooled score. Repeated predictions for the
    /// same row are dependent, so counting them as independent observations would overstate the sample size.</remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The columns, response values, splits, scores or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split failed to fit or predict, or the progress monitor was reused.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting or scoring weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled validation.</exception>
    public static RepeatedValidationResult<FittedFrameRidge> CrossValidateRepeated(FrameRidgePlan plan,
        IReadOnlyDataFrame data, ColumnRef<double> target, SplitSequence split, ValidationScores? scores = null,
        FitOptions? options = null, ColumnRef? splitKey = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(split);
        var (targets, fit) = Prepare(plan, data, target, splitKey, cancellationToken);
        return Validation.RunUnweightedRegression(targets, split, scores, options, fit, cancellationToken);
    }

#pragma warning restore RS0026

    private static CrossValidationResult Validate(FrameRidgePlan plan, IReadOnlyDataFrame data,
        ColumnRef<double> target, ValidationSplit split, RegressionMetric metric, FitOptions? options,
        ColumnRef? splitKey, bool keepModels, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(split);
        ArgumentNullException.ThrowIfNull(metric);
        var (targets, fit) = Prepare(plan, data, target, splitKey, cancellationToken);
        return Validation.RunRegression(targets, split, metric, FitOptions.Resolve(options), fit, keepModels,
            cancellationToken);
    }

    private static (double[] Targets, Validation.FoldFit<FittedFrameRidge> Fit) Prepare(FrameRidgePlan plan,
        IReadOnlyDataFrame data, ColumnRef<double> target, ColumnRef? splitKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        // Bind once. Each fold copies only the predictors and the runner selects the matching targets.
        var columns = new ReadOnlySeries[plan.Features.Inputs.Fields.Count];
        plan.Features.Bind(data, target, splitKey, nameof(data), out var response, columns);
        var predictors = ReadOnlyDataFrame.Create(columns);
        return (response.ToArray(), Fit);

        (FittedFrameRidge, double[]) Fit(int fold, int[] trainRows, double[] trainTargets, int[] testRows,
            FitOptions options, Validation.FoldMeasurements? measurements)
        {
            var step = "training";
            try
            {
                var training = new FrameColumnIndex(predictors.TakeRows(trainRows));
                measurements?.StartFit();
                var fitted = plan.Fit(training, trainTargets, options, trainRows, cancellationToken, out var matrix);
                measurements?.StartPrediction();
                cancellationToken.ThrowIfCancellationRequested();
                step = "predicting";
                var predictions = fitted.Predict(predictors.TakeRows(testRows), testRows);
                measurements?.EndPrediction();
                if (measurements is { IncludeTraining: true })
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    measurements.TrainingPredictions = fitted.Predict(matrix, new double[trainRows.Length], trainRows);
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
