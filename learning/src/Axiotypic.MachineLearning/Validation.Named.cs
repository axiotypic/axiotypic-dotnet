// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    // Put the score set first so calls with a null metric or default fit options keep their meaning in C# and F#.
#pragma warning disable RS0026 // Plan and feature types distinguish these overloads.
    /// <summary>Fits a dense regressor once per fold and scores its predictions with all requested measures.</summary>
    /// <remarks>Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures and optional outputs such as training scores and fitted models.</param>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">The plan, data, weights, options or split are invalid.</exception>
    public static CrossValidationResult<TModel> CrossValidate<TModel>(ValidationScores scores,
        IRegressor<TModel> plan, Tensor<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
    {
        var scoring = CheckPlan(scores, plan, features, targets, split, RequireWeightedFit,
            classifier: false, cancellationToken);
        DenseData.ValidateTraining(features.AsReadOnlyTensorSpan(), targets, plan.AcceptsMissingFeatures);
        return RunNamed(scoring, targets, split, options,
            FoldFitOf(plan, features, cancellationToken, fitWeights: scoring.FitWeights), cancellationToken);
    }

    /// <summary>Fits a sparse regressor once per fold and scores its predictions with all requested measures.</summary>
    /// <remarks>Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures and optional outputs such as training scores and fitted models.</param>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">The plan, data, weights, options or split are invalid.</exception>
    public static CrossValidationResult<TModel> CrossValidate<TModel>(ValidationScores scores,
        ISparseRegressor<TModel> plan, SparseMatrix<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
    {
        var scoring = CheckPlan(scores, plan, features, targets, split, RequireWeightedFit,
            classifier: false, cancellationToken);
        SparseData.ValidateTraining(features, targets, plan.AcceptsMissingFeatures);
        return RunNamed(scoring, targets, split, options,
            FoldFitOf(plan, features, cancellationToken, fitWeights: scoring.FitWeights), cancellationToken);
    }

    /// <summary>Fits a dense classifier once per fold and scores its predictions with all requested measures.</summary>
    /// <remarks>The plan's rule defines the positive label for all measures. Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures and optional outputs such as training scores and fitted models.</param>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out positive-label probabilities in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">The plan, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fitted classifier changed the label rule or returned
    /// an invalid probability.</exception>
    public static CrossValidationResult<TModel> CrossValidate<TModel>(ValidationScores scores,
        IBinaryClassifier<TModel> plan, Tensor<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
    {
        var scoring = CheckPlan(scores, plan, features, targets, split, RequireWeightedFit,
            classifier: true, cancellationToken);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(), acceptsMissingFeatures: plan.AcceptsMissingFeatures);
        var rule = plan.LabelRule;
        return RunNamed(scoring, targets, split, options,
            FoldFitOf(plan, rule, features, targets, cancellationToken, scoring.FitWeights), cancellationToken, rule);
    }

    /// <summary>Fits a sparse classifier once per fold and scores its predictions with all requested measures.</summary>
    /// <remarks>The plan's rule defines the positive label for all measures. Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures and optional outputs such as training scores and fitted models.</param>
    /// <param name="plan">Classifier to fit on each training set. Its rule defines the positive label.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out positive-label probabilities in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">The plan, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fitted classifier changed the label rule or returned
    /// an invalid probability.</exception>
    public static CrossValidationResult<TModel> CrossValidate<TModel>(ValidationScores scores,
        ISparseBinaryClassifier<TModel> plan, SparseMatrix<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
    {
        var scoring = CheckPlan(scores, plan, features, targets, split, RequireWeightedFit,
            classifier: true, cancellationToken);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features, plan.AcceptsMissingFeatures);
        var rule = plan.LabelRule;
        return RunNamed(scoring, targets, split, options,
            FoldFitOf(plan, rule, features, targets, cancellationToken, scoring.FitWeights), cancellationToken, rule);
    }

    /// <summary>Compares dense regressors by the primary score and fits the winner to all rows.</summary>
    /// <remarks>The first plan wins a tie.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Candidate plans in order of preference for ties.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static PlanSelection<TModel> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<IRegressor<TModel>> plans, Tensor<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => Candidates(plans, features, targets, new Scoring(scores, classifier: false), cancellationToken)
            .Select(split, options);

    /// <summary>Compares sparse regressors by the primary score and fits the winner to all rows.</summary>
    /// <remarks>The first plan wins a tie.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Candidate plans in order of preference for ties.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static PlanSelection<TModel> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<ISparseRegressor<TModel>> plans, SparseMatrix<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, features, targets, new Scoring(scores, classifier: false), cancellationToken)
            .Select(split, options);

    /// <summary>Compares dense classifiers by the primary score and fits the winner to all rows.</summary>
    /// <remarks>The plan's rule defines the positive label for all measures. The first plan wins a tie.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static PlanSelection<TModel> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<IBinaryClassifier<TModel>> plans, Tensor<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => Candidates(plans, features, targets, new Scoring(scores, classifier: true), cancellationToken)
            .Select(split, options);

    /// <summary>Compares sparse classifiers by the primary score and fits the winner to all rows.</summary>
    /// <remarks>The plan's rule defines the positive label for all measures. The first plan wins a tie.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    public static PlanSelection<TModel> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<ISparseBinaryClassifier<TModel>> plans, SparseMatrix<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => Candidates(plans, features, targets, new Scoring(scores, classifier: true), cancellationToken)
            .Select(split, options);

    /// <summary>Tests the choice of dense regressors and reports every measure at both levels.</summary>
    /// <remarks>The search uses only outer training rows.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Candidate plans in order of preference for ties.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static NestedValidationResult<TModel> EvaluateSelection<TModel>(ValidationScores scores,
        IReadOnlyList<IRegressor<TModel>> plans, Tensor<double> features, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => new(Candidates(plans, features, targets, new Scoring(scores, classifier: false), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options));

    /// <summary>Tests the choice of sparse regressors and reports every measure at both levels.</summary>
    /// <remarks>The search uses only outer training rows.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Candidate plans in order of preference for ties.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static NestedValidationResult<TModel> EvaluateSelection<TModel>(ValidationScores scores,
        IReadOnlyList<ISparseRegressor<TModel>> plans, SparseMatrix<double> features, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => new(Candidates(plans, features, targets, new Scoring(scores, classifier: false), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options));

    /// <summary>Tests the choice of dense classifiers and reports every measure at both levels.</summary>
    /// <remarks>The plan's rule defines the positive label for all measures. The search uses only outer training rows.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static NestedValidationResult<TModel> EvaluateSelection<TModel>(ValidationScores scores,
        IReadOnlyList<IBinaryClassifier<TModel>> plans, Tensor<double> features, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => new(Candidates(plans, features, targets, new Scoring(scores, classifier: true), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options));

    /// <summary>Tests the choice of sparse classifiers and reports every measure at both levels.</summary>
    /// <remarks>The plan's rule defines the positive label for all measures. The search uses only outer training rows.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for
    /// ties.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">Original labels. Each training set needs both labels with positive fitting weight.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    /// <exception cref="ArgumentException">The plans, data, weights, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit or score failed, or a primary score is NaN. A
    /// failed search names the outer fold.</exception>
    public static NestedValidationResult<TModel> EvaluateSelection<TModel>(ValidationScores scores,
        IReadOnlyList<ISparseBinaryClassifier<TModel>> plans, SparseMatrix<double> features, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => new(Candidates(plans, features, targets, new Scoring(scores, classifier: true), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options));
#pragma warning restore RS0026

    private static Scoring CheckPlan<TPlan>(ValidationScores scores, TPlan plan, object features, double[] targets,
        object split, Action<TPlan> requireWeightedFit, bool classifier, CancellationToken cancellationToken)
        where TPlan : class
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        cancellationToken.ThrowIfCancellationRequested();
        var scoring = new Scoring(scores, classifier);
        scoring.CheckRows(targets.Length);
        if (scoring.FitWeights is not null)
        {
            requireWeightedFit(plan);
        }

        return scoring;
    }

    // Another package supplies the fit for a set of source rows. Its targets are checked, unless a rule gives two labels.
    internal static CrossValidationResult<TModel> RunRows<TModel>(ValidationScores scores, LabelRule? rule, double[] targets,
        ValidationSplit split, FitOptions? options, FoldFit<TModel> fit, CancellationToken cancellationToken)
    {
        var scoring = new Scoring(scores, classifier: rule is not null);
        scoring.CheckRows(targets.Length);
        return RunNamed(scoring, targets, split, options, fit, cancellationToken, rule);
    }

    private static CrossValidationResult<TModel> RunNamed<TModel>(Scoring scoring, double[] targets, ValidationSplit split,
        FitOptions? options, FoldFit<TModel> fit, CancellationToken cancellationToken, LabelRule? rule = null)
    {
        var run = FitOptions.Resolve(options);
        var actual = rule is null ? targets : scoring.EncodeTraining(rule, targets);
        var assignments = AssignFolds(split, targets.Length, run.Seed!.Value);
        CheckFolds(rule, actual, assignments, split, scoring.FitWeights);
        scoring.Scores?.Progress?.Begin(split.Folds);
        return (CrossValidationResult<TModel>)RunFolds(assignments, split.Folds, actual, scoring, run, fit,
            rule, scoring.KeepModels, planIndex: null, cancellationToken);
    }
}
