// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

// Validates a plan on a table. Every fold reads the same bins and selects its rows by number.
internal static class TableValidation
{
    // The fit gets targets of 1 and 0 from a classifier. It must accept rows with weight 0.
    internal static CrossValidationResult<TModel> Run<TModel>(ValidationScores scores, LabelRule? rule, BinnedTable table,
        double[] targets, ValidationSplit split, FitOptions? options, Func<TableRows, FitOptions, TableFit<TModel>> fit,
        CancellationToken cancellationToken)
    {
        var settings = FitOptions.Resolve(options);

        // Validation gives each fold one worker. With more workers than folds, share the others out. That changes no result.
        var workers = Math.Max(1, settings.MaxDegreeOfParallelism / split.Folds);
        return Validation.RunRows<TModel>(scores, rule, targets, split, settings,
            (_, trainRows, trainTargets, testRows, foldOptions, measurements) =>
            {
                var weights = scores.FitWeights is null ? null : RowWeights.Select(scores.FitWeights, trainRows);
                measurements?.StartFit();
                var fitted = fit(new TableRows(trainRows, trainTargets, weights),
                    foldOptions with { MaxDegreeOfParallelism = workers });
                measurements?.StartPrediction();
                cancellationToken.ThrowIfCancellationRequested();
                var estimates = Predict(testRows);
                measurements?.EndPrediction();
                if (measurements is { IncludeTraining: true })
                {
                    measurements.TrainingPredictions = Predict(trainRows);
                }

                return (fitted.Model, estimates);

                double[] Predict(int[] rows)
                {
                    var predictions = fitted.Run.Predict(fitted.Trees, rows);
                    if (rule is not null)
                    {
                        LogOdds.ToProbabilities(predictions);
                    }
                    else if (!TensorPrimitives.IsFiniteAll<double>(predictions))
                    {
                        // As a regression model does when it predicts.
                        throw new OverflowException("A prediction is outside the finite double range.");
                    }

                    return predictions;
                }
            }, cancellationToken);
    }
}
