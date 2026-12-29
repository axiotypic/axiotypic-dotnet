// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
#pragma warning disable RS0026 // The plan and feature types distinguish the four calls, as for SelectBest.
    /// <summary>Tests the choice of regressors on rows excluded from each search.</summary>
    /// <remarks>
    /// <para>Each outer fold compares all plans on the same inner split and refits the winner on the outer training rows.
    /// The first plan wins a tie. Run <c>SelectBest</c> separately for a final model on all development rows.</para>
    /// <para>The inner split builder receives the original indices of the outer training rows in source order.
    /// It returns a split numbered from zero within those rows. The plans, builder and metric must support concurrent calls
    /// when several workers run outer folds.</para>
    /// </remarks>
    /// <param name="plans">The plans to compare, in order of preference for ties. The list is copied.</param>
    /// <param name="features">One row per observation. The call borrows the features and targets.</param>
    /// <param name="targets">One outcome per row.</param>
    /// <param name="outerSplit">Which rows to set aside to test each choice.</param>
    /// <param name="innerSplit">Builds one split per search from the source indices of its training rows.</param>
    /// <param name="metric">Scores both levels. A NaN stops an inner search but can appear in the outer report.</param>
    /// <param name="best">Whether to choose the smallest or largest score.</param>
    /// <param name="compared">Whether to compare pooled scores or means of the inner fold scores.</param>
    /// <param name="options">Seed and worker limit for the whole evaluation.</param>
    /// <param name="cancellationToken">Stops the run without returning a partial result.</param>
    /// <exception cref="ArgumentException">The list, data, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit, prediction or metric failed. A failed
    /// candidate fit names the outer fold, plan and inner fold.</exception>
    public static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<IRegressor<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => Candidates(plans, features, targets, new Scoring(metric, best, compared), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests the choice of sparse regressors on rows excluded from each search.</summary>
    /// <remarks>
    /// <para>Each outer fold compares all plans on the same inner split and refits the winner on the outer training rows.
    /// The first plan wins a tie. Run <c>SelectBest</c> separately for a final model on all development rows.</para>
    /// <para>The inner split builder receives the original indices of the outer training rows in source order.
    /// It returns a split numbered from zero within those rows. The plans, builder and metric must support concurrent calls
    /// when several workers run outer folds.</para>
    /// </remarks>
    /// <param name="plans">The plans to compare, in order of preference for ties. The list is copied.</param>
    /// <param name="features">One row per observation. The call borrows the features and targets.</param>
    /// <param name="targets">One outcome per row.</param>
    /// <param name="outerSplit">Which rows to set aside to test each choice.</param>
    /// <param name="innerSplit">Builds one split per search from the source indices of its training rows.</param>
    /// <param name="metric">Scores both levels. A NaN stops an inner search but can appear in the outer report.</param>
    /// <param name="best">Whether to choose the smallest or largest score.</param>
    /// <param name="compared">Whether to compare pooled scores or means of the inner fold scores.</param>
    /// <param name="options">Seed and worker limit for the whole evaluation.</param>
    /// <param name="cancellationToken">Stops the run without returning a partial result.</param>
    /// <exception cref="ArgumentException">The list, data, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit, prediction or metric failed. A failed
    /// candidate fit names the outer fold, plan and inner fold.</exception>
    public static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<ISparseRegressor<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, features, targets, new Scoring(metric, best, compared), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests the choice of binary classifiers on rows excluded from each search.</summary>
    /// <remarks>
    /// <para>Each outer fold compares all plans on the same inner split and refits the winner on the outer training rows.
    /// The first plan wins a tie. Run <c>SelectBest</c> separately for a final model on all development rows.</para>
    /// <para>The inner split builder receives the original indices of the outer training rows in source order.
    /// It returns a split numbered from zero within those rows. The plans, builder and metric must support concurrent calls
    /// when several workers run outer folds.</para>
    /// <para>The plans must agree on both labels. The metric receives 1 for the positive label, 0 for the other, and
    /// predictions of the probability of the positive label.</para>
    /// </remarks>
    /// <param name="plans">The plans to compare, in order of preference for ties. The list is copied.</param>
    /// <param name="features">One row per observation. The call borrows the features and targets.</param>
    /// <param name="targets">One outcome per row.</param>
    /// <param name="outerSplit">Which rows to set aside to test each choice.</param>
    /// <param name="innerSplit">Builds one split per search from the source indices of its training rows.</param>
    /// <param name="metric">Scores both levels. A NaN stops an inner search but can appear in the outer report.</param>
    /// <param name="best">Whether to choose the smallest or largest score.</param>
    /// <param name="compared">Whether to compare pooled scores or means of the inner fold scores.</param>
    /// <param name="options">Seed and worker limit for the whole evaluation.</param>
    /// <param name="cancellationToken">Stops the run without returning a partial result.</param>
    /// <exception cref="ArgumentException">The list, data, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit, prediction or metric failed. A failed
    /// candidate fit names the outer fold, plan and inner fold.</exception>
    public static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<IBinaryClassifier<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => Candidates(plans, features, targets, new Scoring(metric, best, compared), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests the choice of sparse binary classifiers on rows excluded from each search.</summary>
    /// <remarks>
    /// <para>Each outer fold compares all plans on the same inner split and refits the winner on the outer training rows.
    /// The first plan wins a tie. Run <c>SelectBest</c> separately for a final model on all development rows.</para>
    /// <para>The inner split builder receives the original indices of the outer training rows in source order.
    /// It returns a split numbered from zero within those rows. The plans, builder and metric must support concurrent calls
    /// when several workers run outer folds.</para>
    /// <para>The plans must agree on both labels. The metric receives 1 for the positive label, 0 for the other, and
    /// predictions of the probability of the positive label.</para>
    /// </remarks>
    /// <param name="plans">The plans to compare, in order of preference for ties. The list is copied.</param>
    /// <param name="features">One row per observation. The call borrows the features and targets.</param>
    /// <param name="targets">One outcome per row.</param>
    /// <param name="outerSplit">Which rows to set aside to test each choice.</param>
    /// <param name="innerSplit">Builds one split per search from the source indices of its training rows.</param>
    /// <param name="metric">Scores both levels. A NaN stops an inner search but can appear in the outer report.</param>
    /// <param name="best">Whether to choose the smallest or largest score.</param>
    /// <param name="compared">Whether to compare pooled scores or means of the inner fold scores.</param>
    /// <param name="options">Seed and worker limit for the whole evaluation.</param>
    /// <param name="cancellationToken">Stops the run without returning a partial result.</param>
    /// <exception cref="ArgumentException">The list, data, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit, prediction or metric failed. A failed
    /// candidate fit names the outer fold, plan and inner fold.</exception>
    public static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<ISparseBinaryClassifier<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => Candidates(plans, features, targets, new Scoring(metric, best, compared), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options);

#pragma warning restore RS0026

    // Run zero draws the outer split. Separate jobs make inner seeds independent of worker scheduling.
    private static ulong InnerSeed(ulong seed, int fold) =>
        PhiloxStreams.Create(seed, RandomStreamOperation.LearningSplit, run: 1, job: fold).NextUInt64();

    // Inner targets are local. Select features, original labels and early stopping groups by source index.
    private static FoldFit<TModel> ForTrainingRows<TModel>(FoldFit<TModel> fit, int[] training)
    {
        return (fold, trainRows, targets, testRows, settings, measurements) =>
            fit(fold, SourceRows(trainRows), targets, SourceRows(testRows), settings, measurements);

        int[] SourceRows(int[] rows) => Array.ConvertAll(rows, row => training[row]);
    }
}
