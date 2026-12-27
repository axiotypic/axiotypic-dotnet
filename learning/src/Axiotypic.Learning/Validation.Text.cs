// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Learning;

public static partial class Validation
{
    // These have optional parameters and low priorities for the same reasons as the overloads for a classifier.
#pragma warning disable RS0026 // The types of the plan and the documents tell a call from the other overloads.

    /// <summary>Fits and tests a plan on each fold of a split of documents, and scores it with root mean squared
    /// error.</summary>
    /// <remarks>Each fold learns its words from its own training documents.</remarks>
    /// <exception cref="ArgumentException">The split does not suit the number of documents, a document is null, the
    /// number of targets differs from the number of documents, a target is not finite, or no word occurs in enough
    /// training documents of a fold.</exception>
    [OverloadResolutionPriority(-11)]
    public static CrossValidationResult CrossValidate<TModel>(TextRegressionPipeline<TModel> plan,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, documents, targets, split, Metrics.RootMeanSquaredError, options, cancellationToken);

    /// <summary>Fits and tests a plan on each fold of a split of documents, and scores each fold and all the predictions
    /// together.</summary>
    /// <remarks>
    /// Each fold learns its words, any scales and its model from its own training documents, in source order. The same
    /// seed and split hold out the same rows as for dense features. The rules for rows that no fold holds out, several
    /// workers, failed folds and cancellation are the same too.
    /// </remarks>
    /// <exception cref="ArgumentException">The split does not suit the number of documents, a document is null, the
    /// number of targets differs from the number of documents, a target is not finite, or no word occurs in enough
    /// training documents of a fold.</exception>
    [OverloadResolutionPriority(-12)]
    public static CrossValidationResult CrossValidate<TModel>(TextRegressionPipeline<TModel> plan,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        ArgumentNullException.ThrowIfNull(metric);
        cancellationToken.ThrowIfCancellationRequested();

        // An F# list finds an item by walking to it, so copy the references once.
        var run = FitOptions.Resolve(options);
        string[] all = [.. documents];
        TextRegressionPipeline<TModel>.CheckTraining(all.Length, targets);
        for (var row = 0; row < all.Length; row++)
        {
            FittedWordCounter.Check(all[row], row, nameof(documents));
        }

        return Run<TModel>(all.Length, targets, split, (actual, predicted, _) => metric(actual, predicted), run,
            FitAndPredict, keepModels: false, cancellationToken);

        (TModel, double[]) FitAndPredict(int fold, int[] trainRows, double[] trainTargets, int[] testRows,
            FitOptions fitOptions, FoldMeasurements? measurements)
        {
            var model = plan.Fit(Select(trainRows), trainTargets, fitOptions, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var estimates = new double[testRows.Length];
            model.PredictInto(Select(testRows), estimates);
            return (model.Model, estimates);
        }

        string[] Select(int[] rows) => Array.ConvertAll(rows, row => all[row]);
    }
#pragma warning restore RS0026
}
