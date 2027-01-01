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
    /// An individual fold can have an undefined score if the pooled score is defined.
    /// Use <c>EvaluateThreshold</c> to test the choice on separate rows.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="search">Decision score and optional weights. The score must use the classifier's labels.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The refitted classifier and selected rule. Call <c>PredictLabels</c> on the selection to apply that
    /// rule.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a plan has no cutoff with a defined
    /// pooled score.</exception>
    public static ThresholdSelection<TModel> SelectThreshold<TModel>(IBinaryClassifier<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => SelectThreshold([plan ?? throw new ArgumentNullException(nameof(plan))], features, targets,
            split, search, options, cancellationToken);

    /// <summary>Chooses a classifier and a cutoff from held-out probabilities, then refits on all rows.</summary>
    /// <remarks>The first plan with the best pooled score wins. The search supplies the tie rule.
    /// An individual fold can have an undefined score if the pooled score is defined.
    /// Use <c>EvaluateThreshold</c> to test the choice on separate rows.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="search">Decision score and optional weights. The score must use the classifier's labels.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The refitted classifier and selected rule. Call <c>PredictLabels</c> on the selection to apply that
    /// rule.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a plan has no cutoff with a defined
    /// pooled score.</exception>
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
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="search">Decision score and optional weights. The score must use the classifier's labels.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or an inner search found
    /// no defined pooled score for a plan. A failed search names the outer fold.</exception>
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
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="search">Decision score and optional weights. The score must use the classifier's labels.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or an inner search found
    /// no defined pooled score for a plan. A failed search names the outer fold.</exception>
    public static NestedValidationResult EvaluateThreshold<TModel>(IReadOnlyList<IBinaryClassifier<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => Candidates(plans, features, targets, new Scoring(search), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options);

    /// <summary>Chooses a cutoff from held-out probabilities, then refits on all rows.</summary>
    /// <remarks>The search supplies the tie rule.
    /// An individual fold can have an undefined score if the pooled score is defined.
    /// Use <c>EvaluateThreshold</c> to test the choice on separate rows.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="search">Decision score and optional weights. The score must use the classifier's labels.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The refitted classifier and selected rule. Call <c>PredictLabels</c> on the selection to apply that
    /// rule.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a plan has no cutoff with a defined
    /// pooled score.</exception>
    public static ThresholdSelection<TModel> SelectThreshold<TModel>(ISparseBinaryClassifier<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, ThresholdSearch search,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => SelectThreshold([plan ?? throw new ArgumentNullException(nameof(plan))], features, targets,
            split, search, options, cancellationToken);

    /// <summary>Chooses a classifier and a cutoff from held-out probabilities, then refits on all rows.</summary>
    /// <remarks>The first plan with the best pooled score wins. The search supplies the tie rule.
    /// An individual fold can have an undefined score if the pooled score is defined.
    /// Use <c>EvaluateThreshold</c> to test the choice on separate rows.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="search">Decision score and optional weights. The score must use the classifier's labels.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The refitted classifier and selected rule. Call <c>PredictLabels</c> on the selection to apply that
    /// rule.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a plan has no cutoff with a defined
    /// pooled score.</exception>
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
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="search">Decision score and optional weights. The score must use the classifier's labels.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or an inner search found
    /// no defined pooled score for a plan. A failed search names the outer fold.</exception>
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
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="search">Decision score and optional weights. The score must use the classifier's labels.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or an inner search found
    /// no defined pooled score for a plan. A failed search names the outer fold.</exception>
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
        ulong seed, LabelRule? rule, CancellationToken cancellationToken)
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

        return new CrossValidationResult(seed, assignments, probabilities, scores, curve.BestScore)
        {
            Thresholds = curve,
            Labels = rule,
        };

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
