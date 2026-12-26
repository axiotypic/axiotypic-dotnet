// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Axiotypic.Learning;

/// <summary>Evaluates a regressor by fitting it afresh on each training partition.</summary>
public static partial class Validation
{
    /// <summary>Runs K-fold cross-validation with root mean squared error.</summary>
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, KFoldSplit split)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError);

    /// <summary>Runs K-fold cross-validation with root mean squared error and the specified fit options.</summary>
    // C# can also read new() as a CancellationToken. The priority makes CrossValidate(..., new() { Seed = 42 }) compile.
    [OverloadResolutionPriority(1)]
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, KFoldSplit split, FitOptions? options)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, options);

    /// <summary>Runs cancelable K-fold cross-validation with root mean squared error.</summary>
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, KFoldSplit split, CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, null, cancellationToken);

    /// <summary>Runs cancelable K-fold cross-validation with root mean squared error and specified fit options.</summary>
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, KFoldSplit split, FitOptions? options, CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, options, cancellationToken);

    /// <summary>Runs K-fold cross-validation, scoring each fold and the complete set of predictions.</summary>
    /// <remarks>
    /// Each fit receives only training rows, in source order. With multiple workers the plan and metric
    /// must support concurrent calls. Each fit uses one worker. A failed fold aborts the run with its own
    /// exception. If several folds fail, the exception comes from the first of them in fold order,
    /// whatever the number of workers. A failure takes precedence over a cancellation. If the run is canceled as
    /// well, the exception comes from the first fold, in fold order, that failed before the run stopped. With multiple
    /// workers, an <see cref="OperationCanceledException"/> from a fold after the run is canceled counts as part of that
    /// cancellation and not as a failure.
    /// </remarks>
    public static CrossValidationResult CrossValidate<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, KFoldSplit split, RegressionMetric metric, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        ArgumentNullException.ThrowIfNull(metric);
        cancellationToken.ThrowIfCancellationRequested();

        var run = FitOptions.Resolve(options);
        var (rows, columns) = DenseData.ValidateTraining(features.AsReadOnlyTensorSpan(), targets);
        return Run(rows, targets, split, metric, run, FitAndPredict, cancellationToken);

        double[] FitAndPredict(int[] trainRows, double[] trainTargets, int[] testRows, FitOptions fitOptions)
        {
            var model = plan.Fit(SelectRows(trainRows), trainTargets, fitOptions, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var estimates = new double[testRows.Length];
            model.PredictInto(SelectRows(testRows).AsReadOnlyTensorSpan(), estimates);
            return estimates;
        }

        Tensor<double> SelectRows(int[] selected)
        {
            var source = features.AsReadOnlyTensorSpan();
            var copy = new double[checked(selected.Length * columns)];
            for (var i = 0; i < selected.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                DenseData.CopyRow(source, selected[i], copy.AsSpan(i * columns, columns));
            }

            return Tensor.Create(copy, [selected.Length, columns]);
        }
    }

    // Fits to the training rows and returns one prediction for each test row. Both sets of rows are in source order.
    private delegate double[] FoldFit(int[] trainRows, double[] trainTargets, int[] testRows, FitOptions fitOptions);

    // Runs the folds on data that are already checked. Every kind of features follows the same rules here.
    private static CrossValidationResult Run(int rows, double[] targets, KFoldSplit split, RegressionMetric metric,
        FitOptions run, FoldFit fitAndPredict, CancellationToken cancellationToken)
    {
        if (split.Folds > rows)
        {
            throw new ArgumentException("Each fold needs at least one held-out observation.", nameof(split));
        }

        var seed = run.Seed!.Value;
        var assignments = split.Assignments(rows, seed);
        var predictions = new double[rows];
        var scores = new double[split.Folds];
        var fitOptions = run with { MaxDegreeOfParallelism = 1 };
        if (run.MaxDegreeOfParallelism == 1)
        {
            for (var fold = 0; fold < split.Folds; fold++)
            {
                EvaluateFold(fold);
            }
        }
        else
        {
            var workers = new ParallelOptions
            {
                // Each fold checks the token. The loop's own exception would replace that of a failed fold.
                MaxDegreeOfParallelism = Math.Min(run.MaxDegreeOfParallelism, split.Folds),
            };
            var failures = new ExceptionDispatchInfo?[split.Folds];
            var loop = Parallel.For(0, split.Folds, workers, (fold, state) =>
            {
                try
                {
                    EvaluateFold(fold);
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

        // Reduce in source order after all disjoint writes have completed.
        cancellationToken.ThrowIfCancellationRequested();
        var pooled = metric(targets, predictions);
        cancellationToken.ThrowIfCancellationRequested();
        return new(seed, assignments, predictions, scores, pooled);

        void EvaluateFold(int fold)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var testCount = split.HeldOutCount(rows, fold);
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

            var estimates = fitAndPredict(trainRows, trainTargets, testRows, fitOptions);
            cancellationToken.ThrowIfCancellationRequested();
            scores[fold] = metric(testTargets, estimates);
            for (var i = 0; i < testCount; i++)
            {
                predictions[testRows[i]] = estimates[i];
            }
        }
    }
}
