// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

public static partial class FrameValidation
{
#pragma warning disable RS0026 // The plan and target types distinguish this overload.
    /// <summary>Scores the probabilities of several classes on rows left out of each fit.</summary>
    /// <remarks>
    /// <para>
    /// Each fold learns its fill values, scales, inferred levels and coefficients from its own training rows. Every
    /// training set must contain every declared class. A test set can lack a class. It still gets one probability for
    /// that class in each row.
    /// </para>
    /// <para>
    /// The first measure in <paramref name="scores"/> gives the pooled score. Use one that supports several classes, such
    /// as <see cref="ValidationScore.LogLoss"/>. With <see cref="ValidationScores.KeepModels"/>,
    /// <c>FoldModels[FoldAssignments[i]]</c> made the prediction for tested row <c>i</c>. Skip rows with assignment −1.
    /// </para>
    /// </remarks>
    /// <param name="scores">Measures and reporting options. Use <see cref="WeightUse.ScoreOnly"/> to weight scores without
    /// changing any fit.</param>
    /// <param name="classifier">The feature rules and classifier to fit separately on each training set.</param>
    /// <param name="data">The frame in the row order used by the split.</param>
    /// <param name="target">A text column with a declared class in every row, including any omitted rows.</param>
    /// <param name="split">A rule that holds each row out at most once. Use <see cref="Splits.GroupKFold{T}"/> to
    /// keep related rows together.</param>
    /// <param name="options">Optional seed and positive worker limit.</param>
    /// <param name="splitKey">A column to exclude from predictors and outcome. The split determines the groups.</param>
    /// <param name="cancellationToken">A token for canceling validation.</param>
    /// <returns>One probability per class for each row in source order, the decisions, fold assignments, scores and any
    /// requested models and timings. Training-only rows have probabilities NaN and assignment −1.</returns>
    /// <example>
    /// Predict the outcome of visits by people who took no part in the fit.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    ///
    /// int[] people = [1, 1, 1, 2, 2, 2];
    /// ReadOnlyDataFrame visits =
    /// [
    ///     ReadOnlySeries.Create([1d, 1, 1, 3, 3, 3], "hours"),
    ///     ReadOnlySeries.Create(["late", "missed", "on time", "on time", "late", "missed"], "outcome"),
    ///     ReadOnlySeries.Create(people, "person")
    /// ];
    /// var plan = Features.Combine(Col.Named&lt;double&gt;("hours").ImputeMean())
    ///     .Then(Classifiers.MultinomialLogistic(new ClassLabels("late", "missed", "on time"), penalty: 1));
    /// var report = FrameValidation.CrossValidate(new ValidationScores(ValidationScore.LogLoss), plan, visits,
    ///     Col.Named&lt;string&gt;("outcome"), Splits.GroupKFold(2, people), splitKey: Col.Named&lt;int&gt;("person"));
    ///
    /// double missed = report.Probabilities[0, 1]; // 1/3
    /// double loss = report.PooledScore; // ln(3), about 1.099
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.MachineLearning
    /// open Axiotypic.MachineLearning.Modeling
    /// open Axiotypic.Statistics
    ///
    /// let people = [| 1; 1; 1; 2; 2; 2 |]
    ///
    /// let visits =
    ///     ReadOnlyDataFrame.Create(
    ///         ReadOnlySeries.Create([| 1.; 1.; 1.; 3.; 3.; 3. |], "hours"),
    ///         ReadOnlySeries.Create([| "late"; "missed"; "on time"; "on time"; "late"; "missed" |], "outcome"),
    ///         ReadOnlySeries.Create(people, "person")
    ///     )
    ///
    /// let plan =
    ///     Features.Combine(Col.Named&lt;float&gt;("hours").ImputeMean())
    ///         .Then(Classifiers.MultinomialLogistic(ClassLabels("late", "missed", "on time"), penalty = 1.))
    ///
    /// let report =
    ///     FrameValidation.CrossValidate(
    ///         ValidationScores ValidationScore.LogLoss, plan, visits, Col.Named&lt;string&gt;("outcome"),
    ///         Splits.GroupKFold(2, people), splitKey = Col.Named&lt;int&gt;("person"))
    ///
    /// let loss = report.PooledScore // ln(3), about 1.099
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The columns, labels, split, scores, weights or options are invalid, a
    /// training set lacks a class, or the rows times the classes exceed the maximum array length.</exception>
    /// <exception cref="InvalidOperationException">A fold failed to fit or predict, or the progress monitor was reused.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled validation.</exception>
    [OverloadResolutionPriority(-1)]
    public static MulticlassValidationResult<FittedFrameMultinomialLogistic> CrossValidate(ValidationScores scores,
        FrameMultinomialLogisticPlan classifier, IReadOnlyDataFrame data, ColumnRef<string> target,
        ValidationSplit split, FitOptions? options = null, ColumnRef? splitKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(classifier);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(split);
        var (observed, fits) = BindPlans([classifier], data, target, splitKey, cancellationToken);
        return Validation.RunFrameClasses(scores, classifier.Classes, observed, split, options, fits[0].Fold,
            cancellationToken);
    }
#pragma warning restore RS0026

    /// <summary>Compares classifiers for the same declared classes by the primary score and fits the winner to all
    /// rows.</summary>
    /// <remarks>
    /// <para>
    /// Every plan gets the same test rows. The scores of each plan are those that
    /// <see cref="CrossValidate(ValidationScores, FrameMultinomialLogisticPlan, IReadOnlyDataFrame, ColumnRef{string}, ValidationSplit, FitOptions?, ColumnRef?, CancellationToken)"/>
    /// gives it with the same split and seed. The first plan wins a tie, so put the simplest one first. A failed fit or an
    /// undefined primary score stops the search.
    /// </para>
    /// <para>
    /// The winning score is a little too good, because the same rows chose the plan. Keep some rows out of the search for a
    /// separate estimate.
    /// </para>
    /// </remarks>
    /// <param name="scores">Measures to report. Only the primary one selects the plan. Use
    /// <see cref="WeightUse.ScoreOnly"/> to weight scores without changing any fit.</param>
    /// <param name="plans">Classifiers with the same classes in the same order, in order of preference for ties.
    /// They can differ in penalty and in feature rules. The list is copied.</param>
    /// <param name="data">The frame in the row order used by the split.</param>
    /// <param name="target">A text column with a declared class in every row. Each training set must contain every
    /// class.</param>
    /// <param name="split">A rule that holds each row out at most once. Use <see cref="Splits.GroupKFold{T}"/> to
    /// keep related rows together.</param>
    /// <param name="options">Optional seed and positive worker limit.</param>
    /// <param name="splitKey">A column to exclude from predictors and outcome. The split determines the groups.</param>
    /// <param name="cancellationToken">A token for canceling the search.</param>
    /// <returns>The winning plan fitted to all rows, its held-out probabilities and the scores of every plan.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">There are no plans, two plans have other classes or another order, the
    /// columns, labels, split, scores, weights or options are invalid, a training set lacks a class, or the rows times
    /// the classes exceed the maximum array length.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the search.</exception>
    public static MulticlassPlanSelection<FittedFrameMultinomialLogistic> SelectBest(ValidationScores scores,
        IReadOnlyList<FrameMultinomialLogisticPlan> plans, IReadOnlyDataFrame data, ColumnRef<string> target,
        ValidationSplit split, FitOptions? options = null, ColumnRef? splitKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(plans);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(split);
        var rows = new FrameColumnIndex(data, nameof(data)).RowCount;
        return Validation.SelectFrameClasses(scores, plans, plan => plan.Classes, rows, split, options,
            candidates => BindPlans(candidates, data, target, splitKey, cancellationToken), cancellationToken);
    }

    // Plans can use different columns, so bind each one. They share the outcome and the classes.
    private static (int[] Observed, Validation.FramePlanFit<FittedFrameMultinomialLogistic>[] Fits) BindPlans(
        FrameMultinomialLogisticPlan[] plans, IReadOnlyDataFrame data, ColumnRef<string> target, ColumnRef? splitKey,
        CancellationToken cancellationToken)
    {
        string[] labels = [];
        int[] observed = [];
        var fits = new Validation.FramePlanFit<FittedFrameMultinomialLogistic>[plans.Length];
        for (var i = 0; i < plans.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var plan = plans[i];
            var columns = new ReadOnlySeries[plan.Features.Inputs.Fields.Count];
            plan.Features.Bind(data, target, plan.Classes, splitKey, nameof(data), out var cells, out observed, columns);
            if (i == 0)
            {
                // One copy serves every fit.
                labels = cells.ToArray();
            }

            var predictors = ReadOnlyDataFrame.Create(columns);
            var fold = FoldFitOf<string, FittedFrameMultinomialLogistic>(predictors,
                (_, rows) => MulticlassTargets.Select<string>(labels, rows),
                (training, outcomes, run, rows, out matrix) =>
                    plan.Fit(training, outcomes, run, rows, cancellationToken, out matrix),
                (fitted, rows, sourceRows) => fitted.PredictProbabilities(rows, sourceRows),
                (fitted, matrix, _) => fitted.PredictProbabilities(matrix), repetition: null, cancellationToken);
            fits[i] = new(fold,
                run => plan.Fit(new FrameColumnIndex(predictors), labels, run, null, cancellationToken, out _));
        }

        return (observed, fits);
    }
}
