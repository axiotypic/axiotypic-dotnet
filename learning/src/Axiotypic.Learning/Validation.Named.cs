// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Learning;

public static partial class Validation
{
    // Put the score set first so calls with a null metric or default fit options keep their meaning in C# and F#.
#pragma warning disable RS0026 // Plan and feature types distinguish these overloads.
    /// <summary>Fits a dense regressor once per fold and scores its predictions with all requested measures.</summary>
    /// <remarks>Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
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
    /// <remarks>Each metric uses 1 for the positive label and its predicted probability. Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static CrossValidationResult<TModel> CrossValidate<TModel>(ValidationScores scores,
        IBinaryClassifier<TModel> plan, Tensor<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
    {
        var scoring = CheckPlan(scores, plan, features, targets, split, RequireWeightedFit,
            classifier: true, cancellationToken);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(), acceptsMissingFeatures: plan.AcceptsMissingFeatures);
        return RunNamed(scoring, targets, split, options,
            FoldFitOf(plan, features, targets, cancellationToken, fitWeights: scoring.FitWeights), cancellationToken, plan.LabelRule);
    }

    /// <summary>Fits a sparse classifier once per fold and scores its predictions with all requested measures.</summary>
    /// <remarks>Each metric uses 1 for the positive label and its predicted probability. Undefined values appear in the report.
    /// A failed fit or metric stops the run.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static CrossValidationResult<TModel> CrossValidate<TModel>(ValidationScores scores,
        ISparseBinaryClassifier<TModel> plan, SparseMatrix<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
    {
        var scoring = CheckPlan(scores, plan, features, targets, split, RequireWeightedFit,
            classifier: true, cancellationToken);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features, plan.AcceptsMissingFeatures);
        return RunNamed(scoring, targets, split, options,
            FoldFitOf(plan, features, targets, cancellationToken, fitWeights: scoring.FitWeights), cancellationToken, plan.LabelRule);
    }

    /// <summary>Compares dense regressors by the primary score and fits the winner to all rows.</summary>
    /// <remarks>The first plan wins a tie.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static PlanSelection<TModel> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<IRegressor<TModel>> plans, Tensor<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => SelectBest(plans, features, targets, split, new Scoring(scores, classifier: false), options,
            cancellationToken);

    /// <summary>Compares sparse regressors by the primary score and fits the winner to all rows.</summary>
    /// <remarks>The first plan wins a tie.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static PlanSelection<TModel> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<ISparseRegressor<TModel>> plans, SparseMatrix<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => SelectBest(plans, features, targets, split, new Scoring(scores, classifier: false), options,
            cancellationToken);

    /// <summary>Compares dense classifiers by the primary score and fits the winner to all rows.</summary>
    /// <remarks>Each metric uses 1 for the positive label and its predicted probability. The first plan wins a tie.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static PlanSelection<TModel> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<IBinaryClassifier<TModel>> plans, Tensor<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => SelectBest(plans, features, targets, split, new Scoring(scores, classifier: true), options,
            cancellationToken);

    /// <summary>Compares sparse classifiers by the primary score and fits the winner to all rows.</summary>
    /// <remarks>Each metric uses 1 for the positive label and its predicted probability. The first plan wins a tie.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static PlanSelection<TModel> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<ISparseBinaryClassifier<TModel>> plans, SparseMatrix<double> features, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => SelectBest(plans, features, targets, split, new Scoring(scores, classifier: true), options,
            cancellationToken);

    /// <summary>Tests the choice of dense regressors and reports every measure at both levels.</summary>
    /// <remarks>The inner split uses the outer training row indices.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static NestedValidationResult<TModel> EvaluateSelection<TModel>(ValidationScores scores,
        IReadOnlyList<IRegressor<TModel>> plans, Tensor<double> features, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => new(EvaluateSelection(plans, features, targets, outerSplit, innerSplit,
            new Scoring(scores, classifier: false), options, cancellationToken));

    /// <summary>Tests the choice of sparse regressors and reports every measure at both levels.</summary>
    /// <remarks>The inner split uses the outer training row indices.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static NestedValidationResult<TModel> EvaluateSelection<TModel>(ValidationScores scores,
        IReadOnlyList<ISparseRegressor<TModel>> plans, SparseMatrix<double> features, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => new(EvaluateSelection(plans, features, targets, outerSplit, innerSplit,
            new Scoring(scores, classifier: false), options, cancellationToken));

    /// <summary>Tests the choice of dense classifiers and reports every measure at both levels.</summary>
    /// <remarks>Each metric uses 1 for the positive label and its predicted probability. The inner split uses the outer training row indices.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static NestedValidationResult<TModel> EvaluateSelection<TModel>(ValidationScores scores,
        IReadOnlyList<IBinaryClassifier<TModel>> plans, Tensor<double> features, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => new(EvaluateSelection(plans, features, targets, outerSplit, innerSplit,
            new Scoring(scores, classifier: true), options, cancellationToken));

    /// <summary>Tests the choice of sparse classifiers and reports every measure at both levels.</summary>
    /// <remarks>Each metric uses 1 for the positive label and its predicted probability. The inner split uses the outer training row indices.
    /// A failed fit or undefined primary score stops the search. An undefined secondary score stays in the report.
    /// See <see cref="ValidationScores"/> for optional training scores, timings and fold models.</remarks>
    public static NestedValidationResult<TModel> EvaluateSelection<TModel>(ValidationScores scores,
        IReadOnlyList<ISparseBinaryClassifier<TModel>> plans, SparseMatrix<double> features, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => new(EvaluateSelection(plans, features, targets, outerSplit, innerSplit,
            new Scoring(scores, classifier: true), options, cancellationToken));
#pragma warning restore RS0026

    private static Scoring CheckPlan<TPlan>(ValidationScores scores, TPlan plan, object features, double[] targets,
        ValidationSplit split, Action<TPlan> requireWeightedFit, bool classifier, CancellationToken cancellationToken)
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

    private static CrossValidationResult<TModel> RunNamed<TModel>(Scoring scoring, double[] targets, ValidationSplit split,
        FitOptions? options, FoldFit<TModel> fit, CancellationToken cancellationToken, LabelRule? rule = null)
    {
        var run = FitOptions.Resolve(options);
        var actual = rule is null ? targets : scoring.EncodeTraining(rule, targets);
        var assignments = AssignFolds(split, targets.Length, run.Seed!.Value);
        if (rule is not null)
        {
            CheckFoldLabels(rule, actual, assignments, split, scoring.FitWeights);
        }
        else
        {
            CheckFoldWeights(scoring.FitWeights, assignments, split.Folds);
        }

        scoring.Scores?.Progress?.Begin(split.Folds);
        return (CrossValidationResult<TModel>)RunFolds(assignments, split.Folds, actual, scoring, run, fit,
            scoring.KeepModels, planIndex: null, cancellationToken);
    }
}
