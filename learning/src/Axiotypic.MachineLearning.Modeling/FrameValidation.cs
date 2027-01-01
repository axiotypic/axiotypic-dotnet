// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Tests how well a ridge or logistic plan predicts rows left out of training.</summary>
/// <remarks>
/// <para>
/// Each fold uses one set of rows for training and another for scoring. Some splits omit rows.
/// Pass an unfitted plan. Each fit learns the fill values, scales, any inferred levels and
/// regression coefficients using only that fold's training data. To allow a level that occurs
/// only in the test set, declare it in advance or reserve an indicator for unseen values.
/// </para>
/// <para>
/// Use <c>CrossValidate</c> for one prediction per tested row. To inspect the encoder
/// and coefficients behind each prediction, use <see cref="CrossValidateWithModels"/>
/// for ridge or set <see cref="ValidationScores.KeepModels"/> for a classifier.
/// Use <c>CrossValidateRepeated</c> for several predictions of the same row, a series
/// of tests over time or a custom list of training and test sets.
/// </para>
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
    /// <example>
    /// Check how well the model predicts visits from a new participant. Pass participant
    /// labels to the splitting rule to hold all visits from one person out together.
    /// The split key prevents the plan from also using the identifier as a predictor.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    ///
    /// string[] ids = ["P1", "P2", "P1", "P2"];
    /// ReadOnlyDataFrame visits =
    /// [
    ///     ReadOnlySeries.Create(ids, "id"),
    ///     ReadOnlySeries.Create([0d, 0, 2, 2], "hours"),
    ///     ReadOnlySeries.Create([2d, 3, 6, 7], "score")
    /// ];
    /// var plan = Features.Combine(Col.Named&lt;double&gt;("hours").ImputeMean())
    ///     .Then(Regressors.Ridge(penalty: 2));
    /// var split = Splits.GroupKFold(2, ids, shuffle: false);
    /// var report = FrameValidation.CrossValidate(plan, visits, Col.Named&lt;double&gt;("score"),
    ///     split, Metrics.MeanAbsoluteError, splitKey: Col.Named&lt;string&gt;("id"));
    ///
    /// bool together = report.FoldAssignments[0] == report.FoldAssignments[2]; // true
    /// double error = report.PooledScore; // (2 + 0 + 0 + 2) / 4 = 1
    /// </code>
    /// </example>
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
    /// <code language="csharp">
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
    /// double fill = ((FittedNumericFeature)encoder.Features[0]).FillValue; // 1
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
    /// <param name="split">Use <see cref="Splits.Repeat"/> to repeat a splitting rule,
    /// <see cref="Splits.Forward{T}"/> to train on earlier time points and test on later ones,
    /// or <see cref="Splits.FromRows"/> to supply explicit training and test indices.</param>
    /// <param name="scores">Unweighted regression measures and reporting options, or null for root mean squared
    /// error. Set <see cref="ValidationScores.KeepModels"/> to retain the fitted plans.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="splitKey">Optional column to reserve for splitting. Its name must differ from the response
    /// and predictors. The supplied split determines which rows stay together.</param>
    /// <param name="cancellationToken">A token for canceling validation.</param>
    /// <returns>Test predictions in repetition, split and test row order, counts per source row and scores
    /// per repetition. Rows never tested have a count of zero.</returns>
    /// <remarks>
    /// Within each repetition, the pooled score uses one prediction per tested row. If several
    /// splits test a row, the method averages its predictions before scoring. For example, if
    /// the predictions are 4 and 6 and the observed value is 5, the pooled error for that row
    /// is zero. Each split still scores its own prediction. Each repetition has equal weight
    /// in the mean pooled score. Repeating a fixed assignment reuses the same rows.
    /// </remarks>
    /// <example>
    /// Predict day 3 from days 1 and 2, then day 4 from days 1 through 3. Both fits give
    /// the line <c>score = 3 + hours</c>. Day 3 has missing hours and a score of 4, so its filled
    /// point (1, 4) lies on the first line. The two test errors are 0 and 1.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    ///
    /// ReadOnlyDataFrame history =
    /// [
    ///     ReadOnlySeries.Create([0d, 2, double.NaN, 3d], "hours"),
    ///     ReadOnlySeries.Create([2d, 6, 4, 7], "score")
    /// ];
    /// var plan = Features.Combine(Col.Named&lt;double&gt;("hours").ImputeMean())
    ///     .Then(Regressors.Ridge(penalty: 2));
    /// int[] days = [1, 2, 3, 4];
    /// var windows = Splits.Forward(days, initialTrainingSize: 2, testSize: 1, step: 1);
    /// var report = FrameValidation.CrossValidateRepeated(plan, history, Col.Named&lt;double&gt;("score"), windows);
    ///
    /// int firstTestRow = report.Predictions[0].Row; // 2
    /// double first = report.Predictions[0].Value; // 4
    /// double second = report.Predictions[1].Value; // 6
    /// double rmse = report.MeanPooledScore; // sqrt(1/2), about 0.707
    /// </code>
    /// </example>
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
        var targets = response.ToArray();
        return (targets, FoldFitOf<double, FittedFrameRidge>(ReadOnlyDataFrame.Create(columns),
            (trainTargets, _) => trainTargets,
            (training, observed, options, rows, out matrix) =>
                plan.Fit(training, observed, options, rows, cancellationToken, out matrix),
            (fitted, rows, sourceRows) => fitted.Predict(rows, sourceRows),
            (fitted, matrix, sourceRows) => fitted.Predict(matrix, new double[sourceRows.Length], sourceRows),
            repetition: null, cancellationToken));
    }

    private delegate TModel FitRows<TTarget, TModel>(FrameColumnIndex training, TTarget[] targets, FitOptions options,
        int[] sourceRows, out DesignMatrix matrix);

    // Every kind of plan learns from the training rows of a fold and predicts its test rows in the same steps. The runner
    // passes the training targets of the fold. A classifier selects its own, because the runner encodes labels for the
    // scores.
    private static Validation.FoldFit<TModel> FoldFitOf<TTarget, TModel>(ReadOnlyDataFrame predictors,
        Func<double[], int[], TTarget[]> targetsOf, FitRows<TTarget, TModel> fit,
        Func<TModel, ReadOnlyDataFrame, int[], double[]> predict,
        Func<TModel, DesignMatrix, int[], double[]> predictTraining, int? repetition, CancellationToken cancellationToken) =>
        (fold, trainRows, trainTargets, testRows, options, measurements) =>
        {
            var step = "training";
            try
            {
                var training = new FrameColumnIndex(predictors.TakeRows(trainRows));
                var observed = targetsOf(trainTargets, trainRows);
                measurements?.StartFit();
                var fitted = fit(training, observed, options, trainRows, out var matrix);
                measurements?.StartPrediction();
                cancellationToken.ThrowIfCancellationRequested();
                step = "predicting";
                var predictions = predict(fitted, predictors.TakeRows(testRows), testRows);
                measurements?.EndPrediction();
                if (measurements is { IncludeTraining: true })
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    measurements.TrainingPredictions = predictTraining(fitted, matrix, trainRows);
                }

                return (fitted, predictions);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or ArithmeticException)
            {
                var where = repetition is null ? $"Fold {fold}" : $"Repetition {repetition}, split {fold}";
                throw new InvalidOperationException($"{where} failed while {step}. {error.Message}", error);
            }
        };
}
