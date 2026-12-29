// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
#pragma warning disable RS0026 // The plan and feature types distinguish the overloads, as for SelectBest.
    /// <summary>Chooses a cutoff from held-out probabilities, then refits on all rows.</summary>
    /// <remarks>The search supplies the tie rule.
    /// Use <c>EvaluateThreshold</c> to test the choice on separate rows.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static ThresholdSelection<TModel> SelectThreshold<TModel>(IBinaryClassifier<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => SelectThreshold([plan ?? throw new ArgumentNullException(nameof(plan))], features, targets,
            split, search, options, cancellationToken);

    /// <summary>Chooses a classifier and a cutoff from held-out probabilities, then refits on all rows.</summary>
    /// <remarks>The first plan with the best pooled score wins. The search supplies the tie rule.
    /// Use <c>EvaluateThreshold</c> to test the choice on separate rows.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static ThresholdSelection<TModel> SelectThreshold<TModel>(IReadOnlyList<IBinaryClassifier<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit split, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => new(Candidates(plans, features, targets, new Scoring(search), cancellationToken)
            .Select(split, options));

    /// <summary>Tests the choice of cutoff on rows excluded from each search and refit.</summary>
    /// <remarks>The inner split builder receives the outer training indices in source order. Return a split local to
    /// those rows. Each outer score uses the decisions made by that fold's rule. The pooled score uses all such
    /// decisions together. Run <c>SelectThreshold</c> separately for a final model.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static NestedValidationResult EvaluateThreshold<TModel>(IBinaryClassifier<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => EvaluateThreshold([plan ?? throw new ArgumentNullException(nameof(plan))], features, targets,
            outerSplit, innerSplit, search, options, cancellationToken);

    /// <summary>Tests the choice of classifier and cutoff on rows excluded from each search and refit.</summary>
    /// <remarks>The inner split builder receives the outer training indices in source order. Return a split local to
    /// those rows. Each outer score uses the decisions made by that fold's rule. The pooled score uses all such
    /// decisions together. Run <c>SelectThreshold</c> separately for a final model.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static NestedValidationResult EvaluateThreshold<TModel>(IReadOnlyList<IBinaryClassifier<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => Candidates(plans, features, targets, new Scoring(search), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options);

    /// <summary>Chooses a cutoff from held-out probabilities, then refits on all rows.</summary>
    /// <remarks>The search supplies the tie rule.
    /// Use <c>EvaluateThreshold</c> to test the choice on separate rows.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static ThresholdSelection<TModel> SelectThreshold<TModel>(ISparseBinaryClassifier<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => SelectThreshold([plan ?? throw new ArgumentNullException(nameof(plan))], features, targets,
            split, search, options, cancellationToken);

    /// <summary>Chooses a classifier and a cutoff from held-out probabilities, then refits on all rows.</summary>
    /// <remarks>The first plan with the best pooled score wins. The search supplies the tie rule.
    /// Use <c>EvaluateThreshold</c> to test the choice on separate rows.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static ThresholdSelection<TModel> SelectThreshold<TModel>(IReadOnlyList<ISparseBinaryClassifier<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => new(Candidates(plans, features, targets, new Scoring(search), cancellationToken)
            .Select(split, options));

    /// <summary>Tests the choice of cutoff on rows excluded from each search and refit.</summary>
    /// <remarks>The inner split builder receives the outer training indices in source order. Return a split local to
    /// those rows. Each outer score uses the decisions made by that fold's rule. The pooled score uses all such
    /// decisions together. Run <c>SelectThreshold</c> separately for a final model.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static NestedValidationResult EvaluateThreshold<TModel>(ISparseBinaryClassifier<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => EvaluateThreshold([plan ?? throw new ArgumentNullException(nameof(plan))], features, targets,
            outerSplit, innerSplit, search, options, cancellationToken);

    /// <summary>Tests the choice of classifier and cutoff on rows excluded from each search and refit.</summary>
    /// <remarks>The inner split builder receives the outer training indices in source order. Return a split local to
    /// those rows. Each outer score uses the decisions made by that fold's rule. The pooled score uses all such
    /// decisions together. Run <c>SelectThreshold</c> separately for a final model.</remarks>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static NestedValidationResult EvaluateThreshold<TModel>(IReadOnlyList<ISparseBinaryClassifier<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => Candidates(plans, features, targets, new Scoring(search), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options);
#pragma warning restore RS0026

    private static CrossValidationResult ScoreThresholds(ThresholdSearch search, double[] encoded,
        double[] probabilities, double[]? weights, int[] assignments, int[] heldOut, int[][] testRows,
        ulong seed, CancellationToken cancellationToken)
    {
        var curve = search.Sweep(HeldOut(encoded), HeldOut(probabilities), weights is null ? null : HeldOut(weights),
            cancellationToken);
        var scores = new double[testRows.Length];
        var labels = new LabelRule();
        for (var fold = 0; fold < scores.Length; fold++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rows = testRows[fold];
            var local = weights is null ? null : RowWeights.Select(weights, rows);
            scores[fold] = RowWeights.AllZero(local) ? double.NaN
                : search.Objective.ScoreDecisions(Metrics.CountDecisions(RowWeights.Select(encoded, rows),
                    RowWeights.Select(probabilities, rows), local, labels, curve.LabelRule));
        }

        return new CrossValidationResult(seed, assignments, probabilities, scores, curve.BestScore) { Thresholds = curve };

        double[] HeldOut(double[] values) => values.Length == heldOut.Length ? values : RowWeights.Select(values, heldOut);
    }

    private static double ScoreDecisions(ThresholdSearch search, double[] encoded, double[] decisions,
        LabelRule rule, double[]? weights, int[] rows)
    {
        var local = weights is null ? null : RowWeights.Select(weights, rows);
        return RowWeights.AllZero(local) ? double.NaN
            : search.Objective.ScoreDecisions(Metrics.CountDecisions(RowWeights.Select(encoded, rows),
                Array.ConvertAll(rows, row => decisions[row] == rule.PositiveLabel ? 1.0 : 0.0), local, new LabelRule(), null));
    }
}
