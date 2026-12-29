// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Evaluates a ridge plan with a fresh encoder and model for every split.</summary>
/// <remarks>Every target must be finite, even on omitted rows. The optional split key reserves a column name.
/// Supply the split separately, for example with <see cref="Splits.GroupKFold{T}"/> for related rows.
/// A failed fold stops the run. Fold and source row numbers start at zero. Keep the input columns and their
/// comparers stable for the duration of the call. With multiple workers, metrics and comparers must allow
/// concurrent calls. Exceptions from a custom metric propagate to the caller.</remarks>
public static class FrameValidation
{
    /// <summary>Scores each fold and all held-out rows together. Predictions follow source order.</summary>
    /// <remarks>Rows never held out have a prediction of NaN and take no part in scoring.</remarks>
    /// <exception cref="ArgumentException">The roles, target values or split are invalid for the frame.</exception>
    /// <exception cref="InvalidOperationException">A fold failed to fit or predict.</exception>
    public static CrossValidationResult CrossValidate(FrameRidgePlan plan, IReadOnlyDataFrame data,
        ColumnRef<double> target, ValidationSplit split, RegressionMetric metric, FitOptions? options = null,
        ColumnRef? splitKey = null, CancellationToken cancellationToken = default) =>
        Validate(plan, data, target, split, metric, options, splitKey, keepModels: false, cancellationToken);

    /// <summary>Also keeps each fitted encoder and ridge model in fold order.</summary>
    /// <exception cref="ArgumentException">The roles, target values or split are invalid for the frame.</exception>
    /// <exception cref="InvalidOperationException">A fold failed to fit or predict.</exception>
    public static CrossValidationResult<FittedFrameRidge> CrossValidateWithModels(FrameRidgePlan plan,
        IReadOnlyDataFrame data, ColumnRef<double> target, ValidationSplit split, RegressionMetric metric,
        FitOptions? options = null, ColumnRef? splitKey = null, CancellationToken cancellationToken = default) =>
        (CrossValidationResult<FittedFrameRidge>)Validate(plan, data, target, split, metric, options, splitKey,
            keepModels: true, cancellationToken);

    /// <summary>Evaluates repeated or explicit splits, including gaps between training and test rows.</summary>
    /// <remarks>The default measure is root mean squared error. Set <see cref="ValidationScores.KeepModels"/>
    /// to inspect the fitted plans. Frame plans do not accept fitting or scoring weights.</remarks>
    /// <exception cref="ArgumentException">The roles, target values, splits or scores are incompatible.</exception>
    /// <exception cref="InvalidOperationException">A split failed to fit or predict.</exception>
    /// <exception cref="NotSupportedException">The scores specify weights.</exception>
    public static RepeatedValidationResult<FittedFrameRidge> CrossValidateRepeated(FrameRidgePlan plan,
        IReadOnlyDataFrame data, ColumnRef<double> target, SplitSequence split, ValidationScores? scores = null,
        FitOptions? options = null, ColumnRef? splitKey = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(split);
        var (targets, fit) = Prepare(plan, data, target, splitKey, cancellationToken);
        return Validation.RunUnweightedRegression(targets, split, scores, options, fit, cancellationToken);
    }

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
