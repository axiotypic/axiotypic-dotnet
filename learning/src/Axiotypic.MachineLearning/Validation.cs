// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Axiotypic.MachineLearning;

/// <summary>Estimates how well a plan predicts new observations by testing it on rows left out of fitting.</summary>
/// <remarks>
/// <para>In each fold, fit on the training rows and predict the held-out rows. Give <c>CrossValidate</c> the entire
/// plan, including any transforms, so that the test rows cannot influence the learned scales or vocabulary.</para>
/// <para>Use <c>SelectBest</c> to compare several plans on the same folds and refit the winner on all rows. To test
/// this selection procedure, use <c>EvaluateSelection</c>. It repeats the search within each outer training set and
/// reserves the outer test rows for evaluation.</para>
/// <para>For a binary classifier, validation checks that each fitted model uses its plan's labels, threshold
/// and tie rule. It checks that each probability is finite and between 0 and 1 before passing it to a score.
/// A model that breaks either rule causes an <see cref="InvalidOperationException"/>.</para>
/// </remarks>
/// <example>
/// A baseline predicts the mean of the other pair. The first two rows get 6 and the last two get 2. Their absolute
/// errors are 5, 3, 3 and 5.
/// <code>
/// using Axiotypic.MachineLearning;
/// using System.Numerics.Tensors;
///
/// var x = Tensor.Create(new double[] { 1, 2, 3, 4 }, [4, 1]);
/// double[] y = [1, 3, 5, 7];
/// var scores = new ValidationScores(ValidationScore.MeanAbsoluteError);
/// var split = Splits.KFold(2, shuffle: false);
/// var report = Validation.CrossValidate(scores, Regressors.Mean(), x, y, split);
/// double error = report.PooledScore; // 4
/// </code>
/// A named score specifies both the measure and how to combine the fold results, and the report shows its name. Pass the
/// plan so each fold learns its own mean. The same calls in F#:
/// <code language="fsharp">
/// open System
/// open System.Numerics.Tensors
/// open Axiotypic.MachineLearning
///
/// let x = Tensor.Create([| 1.; 2.; 3.; 4. |], ReadOnlySpan&lt;nativeint&gt;([| 4n; 1n |]))
/// let y = [| 1.; 3.; 5.; 7. |]
/// let scores = ValidationScores(ValidationScore.MeanAbsoluteError)
/// let split = Splits.KFold(2, shuffle = false)
/// let report = Validation.CrossValidate(scores, Regressors.Mean(), x, y, split)
/// let error = report.PooledScore // 4
/// </code>
/// </example>
public static partial class Validation
{
    /// <summary>Fits and tests a plan on each fold of a split, and scores it with root mean squared error.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split)
        where TModel : IRegressionModel
        => Validate(plan, features, targets, split, DefaultScoring, null, keepModels: false, default);

    /// <summary>Fits and tests a plan on each fold with the specified options, and scores it with root mean squared error.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    // C# can also read new() as a CancellationToken. The priority makes CrossValidate(..., new() { Seed = 42 }) compile.
    [OverloadResolutionPriority(1)]
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split, FitOptions? options)
        where TModel : IRegressionModel
        => Validate(plan, features, targets, split, DefaultScoring, options, keepModels: false, default);

    /// <summary>Fits and tests a plan on each fold, unless canceled, and scores it with root mean squared error.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split, CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => Validate(plan, features, targets, split, DefaultScoring, null, keepModels: false, cancellationToken);

    /// <summary>
    /// Fits and tests a plan on each fold with the specified options, unless canceled, and scores it with root mean squared
    /// error.
    /// </summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    // In a call ending in null and a token, null still means the default fit options.
    [OverloadResolutionPriority(2)]
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split, FitOptions? options, CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => Validate(plan, features, targets, split, DefaultScoring, options, keepModels: false, cancellationToken);

    /// <summary>Fits and scores each fold and all held-out rows with the specified metric.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split, RegressionMetric metric)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, split, metric, null, default);

    /// <summary>Fits and scores each fold and all held-out rows with the specified metric and options.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    [OverloadResolutionPriority(1)]
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split, RegressionMetric metric, FitOptions? options)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, split, metric, options, default);

    /// <summary>Fits and scores each fold and all held-out rows with the specified metric, unless canceled.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split, RegressionMetric metric, CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, split, metric, null, cancellationToken);

    /// <summary>Fits and tests a plan on each fold of a split, and scores each fold and all the predictions together.</summary>
    /// <remarks>
    /// Each fit receives only training rows, in source order. A split such as a holdout can leave rows that no fold holds
    /// out. They have no prediction and no part in any score. With multiple workers the plan and metric
    /// must support concurrent calls. Each fit uses one worker. A failed fold aborts the run with its own
    /// exception. If several folds fail, the exception comes from the first of them in fold order,
    /// whatever the number of workers. A failure takes precedence over a cancellation. If the run is canceled as
    /// well, the exception comes from the first fold, in fold order, that failed before the run stopped. With multiple
    /// workers, an <see cref="OperationCanceledException"/> from a fold after the run is canceled counts as part of that
    /// cancellation and not as a failure.
    /// </remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split, RegressionMetric metric, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => Validate(plan, features, targets, split, Unnamed(metric), options, keepModels: false, cancellationToken);

    /// <summary>Scores a plan with the specified metric and keeps each fold's fitted model.</summary>
    /// <remarks>
    /// The split, fitting, scoring and cancellation rules are the same as for <c>CrossValidate</c>. Each model stays
    /// in memory as long as the result does. Use <c>CrossValidate</c> if you only need the predictions and scores.
    /// </remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a target
    /// is not finite, a feature is infinite, or a feature is missing and the plan does not accept it.</exception>
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options, CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => (CrossValidationResult<TModel>)Validate(plan, features, targets, split, Unnamed(metric), options,
            keepModels: true, cancellationToken);

    private static CrossValidationResult Validate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, ValidationSplit split, Scoring scoring, FitOptions? options, bool keepModels,
        CancellationToken cancellationToken)
        where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        cancellationToken.ThrowIfCancellationRequested();

        var run = FitOptions.Resolve(options);
        DenseData.ValidateTraining(features.AsReadOnlyTensorSpan(), targets, plan.AcceptsMissingFeatures);
        return Run(targets.Length, targets, split, scoring, run,
            FoldFitOf(plan, features, cancellationToken), rule: null, keepModels, cancellationToken);
    }

    // Tensor and frame fits use the same row assignments, worker limits and pooled scores.
    internal static CrossValidationResult RunRegression<TModel>(double[] targets, ValidationSplit split,
        RegressionMetric metric, FitOptions run, FoldFit<TModel> fit, bool keepModels, CancellationToken cancellationToken) =>
        Run(targets.Length, targets, split, Unnamed(metric), run,
            fit, rule: null, keepModels, cancellationToken);

    private static FoldFit<TModel> FoldFitOf<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        CancellationToken cancellationToken, double[]? fitWeights = null)
        where TModel : IRegressionModel
        => FoldFitOf(rows => SelectRows(features, rows, cancellationToken),
            (rows, training, targets, weights, options) => FitPlan(plan is IRowSubsetRegressor<TModel> subset
                ? subset.ForRows((int)features.Lengths[0], rows) : plan, training, targets, weights, options, cancellationToken),
            (model, rows, estimates) => model.PredictInto(rows.AsReadOnlyTensorSpan(), estimates),
            cancellationToken, fitWeights);

    // Every kind of plan selects, fits and predicts in this order. A classifier fits to the labels themselves,
    // in place of the 1 and 0 that the metric gets.
    private static FoldFit<TModel> FoldFitOf<TRows, TModel>(Func<int[], TRows> select,
        Func<int[], TRows, double[], double[]?, FitOptions, TModel> fit, Action<TModel, TRows, double[]> predict,
        CancellationToken cancellationToken, double[]? fitWeights = null, double[]? binaryLabels = null, int outputs = 1)
        => (fold, trainRows, trainTargets, testRows, fitOptions, measurements) =>
        {
            var targets = binaryLabels is null ? trainTargets : RowWeights.Select(binaryLabels, trainRows);
            var training = select(trainRows);
            var weights = fitWeights is null ? null : RowWeights.Select(fitWeights, trainRows);
            measurements?.StartFit();
            var model = fit(trainRows, training, targets, weights, fitOptions);
            measurements?.StartPrediction();
            cancellationToken.ThrowIfCancellationRequested();
            var estimates = Predict(select(testRows), testRows);
            measurements?.EndPrediction();
            if (measurements is { IncludeTraining: true })
            {
                cancellationToken.ThrowIfCancellationRequested();
                measurements.TrainingPredictions = Predict(training, trainRows);
            }

            return (model, estimates);

            double[] Predict(TRows data, int[] rows)
            {
                var values = new double[checked(rows.Length * outputs)];
                try
                {
                    predict(model, data, values);
                }
                catch (OverflowException error) when (binaryLabels is not null
                    && BinaryClassificationModel.HasNaNProbability(error))
                {
                    CheckProbabilities(values, rows, fold, error);
                    throw;
                }

                if (binaryLabels is not null)
                {
                    CheckProbabilities(values, rows, fold);
                }

                return values;
            }
        };

    private static Tensor<double> SelectRows(Tensor<double> features, int[] rows, CancellationToken cancellationToken) =>
        Tensor.Create(DenseData.CopyRows(features.AsReadOnlyTensorSpan(), rows, cancellationToken),
            [rows.Length, features.Lengths[1]]);

    // Fits to the training rows and predicts the test rows, in the order supplied by the split. With several classes, each
    // row has one prediction per class.
    internal delegate (TModel, double[]) FoldFit<TModel>(int fold, int[] trainRows, double[] trainTargets, int[] testRows,
        FitOptions fitOptions, FoldMeasurements? measurements);

    // Scores the predictions for some rows, which are in source order. The positions of the rows give their weights.
    private delegate double RowMetric(double[] targets, double[] predictions, int[] rows);

    // The report names the default measure. An unnamed delegate stays unnamed, even if it is the same method.
    private static Scoring DefaultScoring => new(s_defaultScores, classifier: false);

    private static Scoring Unnamed(RegressionMetric metric)
    {
        ArgumentNullException.ThrowIfNull(metric);
        return new((actual, predicted, _) => metric(actual, predicted));
    }

    // Runs the folds on data that are already checked. Every kind of features follows the same rules here.
    private static CrossValidationResult Run<TModel>(int rows, double[] targets, ValidationSplit split, Scoring scoring,
        FitOptions run, FoldFit<TModel> fitAndPredict, LabelRule? rule, bool keepModels,
        CancellationToken cancellationToken,
        Action<int[]>? checkAssignments = null)
    {
        var seed = run.Seed!.Value;
        var assignments = AssignFolds(split, rows, seed);
        checkAssignments?.Invoke(assignments);
        return RunFolds(assignments, split.Folds, targets, scoring, run, fitAndPredict, rule, keepModels,
            planIndex: null, cancellationToken, typed: keepModels);
    }

    internal static int[] AssignFolds(ValidationSplit split, int rows, ulong seed,
        [CallerArgumentExpression(nameof(split))] string? parameter = null)
    {
        if (split.RowCount is { } expected && expected != rows)
        {
            throw new ArgumentException($"The split is for {expected} rows, but the data have {rows}.", parameter);
        }

        if (rows < Math.Max(split.Folds, 2))
        {
            throw new ArgumentException("Each fold needs at least one row to hold out and one to train on, but the data have "
                + $"{rows}.", parameter);
        }

        return split.Assign(rows, seed);
    }

    // Runs one plan on folds that are already drawn. A plan index is given if the run is one of several that are compared.
    // A failure then names the plan and the fold, and a score of NaN is a failure. The rule of a classifier for two labels
    // goes into the result, which must identify the event even if it keeps no models. A call that promises no models gets
    // the type without them.
    private static CrossValidationResult RunFolds<TModel>(int[] assignments, int folds, double[] targets, Scoring scoring,
        FitOptions run, FoldFit<TModel> fitAndPredict, LabelRule? rule, bool keepModels, int? planIndex,
        CancellationToken cancellationToken, FoldSelection[]? selections = null, int? search = null, bool typed = true)
    {
        var progress = scoring.Scores?.Progress;
        // A threshold is common to all folds. Defer their scores until the pooled probabilities are available.
        var deferred = scoring.Search is null ? null : new int[folds][];
        var details = deferred is null && scoring.Scores is { } measures
            ? new ScoreRun(measures, folds, planIndex.HasValue, classes: scoring.Classes) : null;
        var rows = assignments.Length;
        var outputs = scoring.Outputs;
        var heldOutCounts = FoldAssignment.CountHeldOut(assignments, folds);
        var predictions = new double[checked(rows * outputs)];
        Array.Fill(predictions, double.NaN);
        var scores = new double[folds];
        var models = keepModels ? new TModel[folds] : null;
        var fitOptions = run with { MaxDegreeOfParallelism = 1 };
        RunFoldJobs(folds, run.MaxDegreeOfParallelism, RunFold, cancellationToken);

        // Reduce in source order after all disjoint writes have completed.
        int[] heldOut = [.. Enumerable.Range(0, rows).Where(row => assignments[row] != FoldAssignment.NotHeldOut)];
        if (scoring.Search is { } thresholdSearch)
        {
            return scoring.NameFailure(planIndex!.Value, "when choosing the threshold", () =>
                ScoreThresholds(thresholdSearch, targets, predictions, scoring.ScoreWeights, assignments, heldOut,
                    deferred!, run.Seed!.Value, rule, cancellationToken), cancellationToken);
        }

        var pooled = scoring.Score(planIndex, "on the held-out rows of all folds together", () => heldOut.Length == rows
            ? Measure(targets, predictions, heldOut, null)
            : Measure(RowWeights.Select(targets, heldOut), SelectPredictions(predictions, heldOut, outputs), heldOut, null),
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return models is null && (details is null || !typed)
            ? new CrossValidationResult(run.Seed!.Value, assignments, predictions, scores, pooled, details?.Results(),
                details?.Timings)
            { Labels = rule }
            : new CrossValidationResult<TModel>(run.Seed!.Value, assignments, predictions, scores, pooled, models ?? [],
                details?.Results(), details?.Timings)
            { Labels = rule };

        double Measure(double[] actual, double[] estimates, int[] indices, int? fold, bool training = false)
        {
            try
            {
                if (scoring.Single is { } metric)
                {
                    return metric(actual, estimates, indices);
                }

                var weights = scoring.ScoreWeights is { } source ? RowWeights.Select(source, indices) : null;
                return details!.Measure(actual, estimates, weights, fold, training, cancellationToken);
            }
            catch (Exception error) when (selections is not null
                && (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested))
            {
                var place = fold is { } i ? $"outer fold {i} for the plan at index {scoring.DescribePlan(selections[i].BestIndex)}"
                    : "the pooled outer predictions";
                var rowsScored = training ? $"the training rows of {place}" : place;
                throw new InvalidOperationException($"Scoring {rowsScored} failed: {error.Message}", error);
            }
        }

        void RunFold(int fold)
        {
            var place = $"on fold {fold}";
            scores[fold] = deferred is null
                ? scoring.Score(planIndex, place, () => EvaluateFold(fold), cancellationToken)
                : scoring.NameFailure(planIndex!.Value, place, () => EvaluateFold(fold), cancellationToken);
            progress?.CompleteFold(search);
        }

        double EvaluateFold(int fold)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var testCount = heldOutCounts[fold];
            var trainRows = new int[rows - testCount];
            var trainTargets = new double[trainRows.Length];
            var testRows = new int[testCount];
            var testTargets = new double[testCount];
            var trainIndex = 0;
            var testIndex = 0;
            for (var row = 0; row < rows; row++)
            {
                if (assignments[row] == fold)
                {
                    testRows[testIndex] = row;
                    testTargets[testIndex++] = targets[row];
                }
                else
                {
                    trainRows[trainIndex] = row;
                    trainTargets[trainIndex++] = targets[row];
                }
            }

            var measurements = details?.StartFold(fold, selections is null ? null : progress);
            var (model, estimates) = fitAndPredict(fold, trainRows, trainTargets, testRows, fitOptions, measurements);
            cancellationToken.ThrowIfCancellationRequested();
            if (models is not null)
            {
                models[fold] = model;
            }

            for (var i = 0; i < testCount; i++)
            {
                estimates.AsSpan(i * outputs, outputs).CopyTo(predictions.AsSpan(testRows[i] * outputs));
            }

            if (deferred is not null)
            {
                deferred[fold] = testRows;
                return double.NaN;
            }

            var result = Measure(testTargets, estimates, testRows, fold);
            if (measurements?.TrainingPredictions is { } training)
            {
                Measure(trainTargets, training, trainRows, fold, training: true);
            }

            return result;
        }
    }

    // Selects whole rows from predictions that hold one value per output.
    private static double[] SelectPredictions(double[] predictions, int[] rows, int outputs)
    {
        var selected = new double[checked(rows.Length * outputs)];
        for (var i = 0; i < rows.Length; i++)
        {
            predictions.AsSpan(rows[i] * outputs, outputs).CopyTo(selected.AsSpan(i * outputs));
        }

        return selected;
    }

    // Break on the first failure in fold order, independent of how the workers were scheduled.
    private static void RunFoldJobs(int folds, int workerLimit, Action<int> evaluate, CancellationToken cancellationToken)
    {
        if (workerLimit == 1)
        {
            for (var fold = 0; fold < folds; fold++)
            {
                evaluate(fold);
            }
        }
        else
        {
            var workers = new ParallelOptions
            {
                // Each fold checks the token. The loop's own exception would replace that of a failed fold.
                MaxDegreeOfParallelism = Math.Min(workerLimit, folds),
            };
            var failures = new ExceptionDispatchInfo?[folds];
            var loop = Parallel.For(0, folds, workers, (fold, state) =>
            {
                try
                {
                    evaluate(fold);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // Not a failure of this fold. The check after the loop reports it, unless a fold failed.
                }
#pragma warning disable CA1031 // The exception is rethrown after the loop.
                catch (Exception error)
#pragma warning restore CA1031
                {
                    // Break still runs every earlier fold, so timing cannot change which failure is reported.
                    failures[fold] = ExceptionDispatchInfo.Capture(error);
                    state.Break();
                }
            });
            if (loop.LowestBreakIteration is { } first)
            {
                failures[first]!.Throw();
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    // Keep the five signatures used by compiled callers. Give them lower priority so F# infers ValidationSplit
    // for an unannotated parameter and the same function can accept both a K-fold split and a holdout.
    /// <summary>Scores a K-fold split with root mean squared error.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Partitions that hold out every row exactly once.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, KFoldSplit split)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, (ValidationSplit)split);

    /// <summary>Scores a K-fold split with root mean squared error and the specified fit options.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Partitions that hold out every row exactly once.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, KFoldSplit split, FitOptions? options)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, (ValidationSplit)split, options);

    /// <summary>Scores a K-fold split with root mean squared error, unless canceled.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Partitions that hold out every row exactly once.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, KFoldSplit split, CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, (ValidationSplit)split, cancellationToken);

    /// <summary>Scores a K-fold split with root mean squared error and the specified fit options, unless canceled.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Partitions that hold out every row exactly once.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, KFoldSplit split, FitOptions? options, CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, (ValidationSplit)split, options, cancellationToken);

    /// <summary>Scores a K-fold split with the specified metric and fit options, unless canceled.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Partitions that hold out every row exactly once.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, KFoldSplit split, RegressionMetric metric, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, (ValidationSplit)split, metric, options, cancellationToken);
}
