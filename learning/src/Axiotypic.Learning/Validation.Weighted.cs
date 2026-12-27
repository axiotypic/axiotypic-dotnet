// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>Where cross-validation uses the row weights.</summary>
public enum WeightUse
{
    /// <summary>Both the fits and the scores use the weights.</summary>
    FitAndScore,

    /// <summary>Only the fits use the weights. In a score, every held-out row counts once.</summary>
    FitOnly,

    /// <summary>Only the scores use the weights. In a fit, every training row counts once, so any plan can be
    /// used.</summary>
    ScoreOnly,
}

public static partial class Validation
{
    /// <summary>
    /// Fits and tests a plan on each fold of a split, with rows that count for more or less than others.
    /// </summary>
    /// <remarks>
    /// <para>One set of weights serves for both the fits and the scores, unless <paramref name="weightUse"/> says otherwise.
    /// The weights do not affect the split, so the folds are those of <c>CrossValidate</c> with the same seed. The rules
    /// for failures, cancellation and workers are also the same.</para>
    /// <para>If every held-out row of a fold has weight 0, that fold has no score. Its place in
    /// <see cref="CrossValidationResult.FoldScores"/> is NaN, and so is <see cref="CrossValidationResult.MeanFoldScore"/>.
    /// The mean of the fold scores gives each fold the same weight. <see cref="CrossValidationResult.PooledScore"/> uses
    /// the weight of every held-out row.</para>
    /// </remarks>
    /// <param name="plan">The regressor or pipeline to evaluate.</param>
    /// <param name="features">One row per observation.</param>
    /// <param name="targets">One target per row.</param>
    /// <param name="weights">One finite weight of 0 or more per row, with at least one above 0.</param>
    /// <param name="split">The rows that each fold holds out.</param>
    /// <param name="metric">The score, or null for <c>Metrics.RootMeanSquaredError</c>.</param>
    /// <param name="weightUse">Whether the fits, the scores or both use the weights.</param>
    /// <param name="options">Settings for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <exception cref="NotSupportedException">The fits need weights, and the plan does not support them. No fold is
    /// fitted.</exception>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a value or a
    /// weight is not valid, or every training row of a fold has weight 0.</exception>
    public static CrossValidationResult CrossValidateWeighted<TModel>(IRegressor<TModel> plan, Tensor<double> features,
        double[] targets, double[] weights, ValidationSplit split, WeightedRegressionMetric? metric = null,
        WeightUse weightUse = WeightUse.FitAndScore, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(weights);
        ArgumentNullException.ThrowIfNull(split);
        if (!Enum.IsDefined(weightUse))
        {
            throw new ArgumentOutOfRangeException(nameof(weightUse), weightUse, "The use of the weights is unknown.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var weighted = weightUse == WeightUse.ScoreOnly ? null
            : plan is IWeightedRegressor<TModel> { AcceptsWeights: true } supported ? supported
            : throw RowWeights.NotSupported(plan is Regressor<TModel> regressor ? regressor.Last : plan);
        metric ??= Metrics.RootMeanSquaredError;
        var run = FitOptions.Resolve(options);
        var (rows, _) = DenseData.ValidateTraining(features.AsReadOnlyTensorSpan(), targets, plan.AcceptsMissingFeatures);
        RowWeights.Check(weights, rows);
        return Run<TModel>(rows, targets, split, Score, run, FitAndPredict, keepModels: false, cancellationToken);

        (TModel, double[]) FitAndPredict(int fold, int[] trainRows, double[] trainTargets, int[] testRows,
            FitOptions fitOptions)
        {
            var training = SelectRows(features, trainRows, cancellationToken);
            TModel model;
            if (weighted is null)
            {
                model = plan.Fit(training, trainTargets, fitOptions, cancellationToken);
            }
            else
            {
                var trainWeights = RowWeights.Select(weights, trainRows);
                if (!trainWeights.AsSpan().ContainsAnyExcept(0))
                {
                    throw new ArgumentException($"Every training row of fold {fold} has weight 0.", nameof(weights));
                }

                model = weighted.FitWeighted(training, trainTargets, trainWeights, fitOptions, cancellationToken);
            }

            return (model, Predict(model, features, testRows, cancellationToken));
        }

        double Score(double[] actual, double[] predicted, int[] selected)
        {
            var scoreWeights = new double[selected.Length];
            if (weightUse == WeightUse.FitOnly)
            {
                Array.Fill(scoreWeights, 1);
            }
            else
            {
                scoreWeights = RowWeights.Select(weights, selected);
            }

            return scoreWeights.AsSpan().ContainsAnyExcept(0) ? metric(actual, predicted, scoreWeights) : double.NaN;
        }
    }
}
