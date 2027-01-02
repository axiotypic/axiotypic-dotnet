// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
#pragma warning disable RS0026 // The plan and target types distinguish these overloads.
    /// <summary>Compares classifiers for the same declared classes by the primary score and fits the winner to all
    /// rows.</summary>
    /// <remarks>
    /// <para>Every plan must have the same classes in the same order, because one matrix holds the probabilities. The
    /// first plan wins a tie, so put the simplest one first.</para>
    /// <para>The scores of each plan are those that <c>CrossValidate</c> gives it with the same split and seed. The rules
    /// for classes that a fold lacks are the same too. A failed fit or an undefined primary score stops the search. See
    /// <see cref="ValidationScores"/> for optional weights, training scores, timings and fold models.</para>
    /// <para>A pipeline learns its means and scales again from the training rows of each fold.</para>
    /// </remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Classifiers or pipelines with the same classes, in order of preference for ties.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One declared label per row, in source order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows, its held-out probabilities and the scores used to choose it.</returns>
    /// <exception cref="ArgumentException">There are no plans, two plans have other classes or another order, the data
    /// have the wrong shape, a feature, label or weight is not valid, the split does not suit the rows, a training set
    /// lacks a class, the rows times the classes exceed the maximum array length, or a score does not support several
    /// classes.</exception>
    /// <exception cref="NotSupportedException">The fits need weights and a plan cannot use them.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed.</exception>
    /// <example>
    /// Compare two penalties for children's reading levels. The pipeline standardizes the hours before each fit.
    /// <code>
    /// using Axiotypic.MachineLearning;
    /// using System.Linq;
    /// using System.Numerics.Tensors;
    ///
    /// var levels = new ClassLabels("below", "expected", "above");
    /// var hours = Tensor.Create(new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, [9, 1]);
    /// string[] y = ["below", "below", "expected", "below", "expected", "expected", "above", "expected", "above"];
    /// double[] penalties = [10, 1];
    /// var plans = penalties.Select(penalty =>
    ///     Pipeline.Start(Transforms.Standardize()).Then(Classifiers.MultinomialLogistic(levels, penalty))).ToArray();
    /// var selection = Validation.SelectBest(new ValidationScores(ValidationScore.LogLoss), plans, hours, y,
    ///     Splits.KFold(9));
    /// double penalty = penalties[selection.BestIndex];
    /// string[] later = selection.Model.PredictLabels(Tensor.Create(new double[] { 2, 8 }, [2, 1]));
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open System.Numerics.Tensors
    /// open Axiotypic.MachineLearning
    ///
    /// let column (values: float[]) =
    ///     Tensor.Create(values, ReadOnlySpan&lt;nativeint&gt;([| nativeint values.Length; 1n |]))
    ///
    /// let levels = ClassLabels("below", "expected", "above")
    /// let hours = column [| 1.; 2.; 3.; 4.; 5.; 6.; 7.; 8.; 9. |]
    /// let y = [| "below"; "below"; "expected"; "below"; "expected"; "expected"; "above"; "expected"; "above" |]
    /// let penalties = [ 10.; 1. ]
    ///
    /// let plans: IMulticlassClassifier&lt;_&gt; list =
    ///     [ for penalty in penalties ->
    ///         Pipeline.Start(Transforms.Standardize()).Then(Classifiers.MultinomialLogistic(levels, penalty)) ]
    ///
    /// let selection =
    ///     Validation.SelectBest(ValidationScores ValidationScore.LogLoss, plans, hours, y, Splits.KFold 9)
    /// let penalty = penalties[selection.BestIndex]
    /// let later = selection.Model.PredictLabels(column [| 2.; 8. |])
    /// </code>
    /// </example>
    public static MulticlassPlanSelection<TModel> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<IMulticlassClassifier<TModel>> plans, Tensor<double> features, string[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IMulticlassClassificationModel
        => Candidates(plans, features, targets, new Scoring(scores, classifier: true, severalClasses: true),
            cancellationToken).SelectClasses(split, options);

    // F# 11 prefers an overload without optional parameters. Without this one and the one for typed settings, a function that
    // passes on features without a type would not compile, because documents fit too.

    /// <summary>Compares classifiers for the same declared classes by the primary score and fits the winner to all rows,
    /// with the default options.</summary>
    /// <remarks>This gives the same result as the overload with options. An F# function that passes on its features can leave
    /// out their type, and F# then infers a tensor.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Plans in order of preference for ties. All have the same classes in the same order.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One declared label per row, in source order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Fitting or scoring a plan failed.</exception>
    public static MulticlassPlanSelection<TModel> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<IMulticlassClassifier<TModel>> plans, Tensor<double> features, string[] targets,
        ValidationSplit split)
        where TModel : IMulticlassClassificationModel
        => SelectBest(scores, plans, features, targets, split, options: null, CancellationToken.None);

    /// <summary>Compares classifiers for several declared classes from typed settings and refits the winner on all
    /// rows.</summary>
    /// <remarks>Every plan must have the same classes in the same order. The first candidate wins a tie. Keep some rows out
    /// of the search for a separate estimate of test performance.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One declared label per row, in source order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the selection, including the winner refitted on all rows.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring
    /// failed.</exception>
    public static SearchResult<TSettings, MulticlassPlanSelection<TModel>> SelectBest<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, IMulticlassClassifier<TModel>> plan,
        Tensor<double> features, string[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : IMulticlassClassificationModel
        => Search(new Scoring(scores, classifier: true, severalClasses: true), space, plan, options,
            (plans, scoring, run) => Candidates(plans, features, targets, scoring, cancellationToken)
                .SelectClasses(split, run), cancellationToken);

    /// <summary>Compares classifiers for several declared classes from typed settings and refits the winner on all rows,
    /// with the default options.</summary>
    /// <remarks>This gives the same result as the overload with options. An F# function that passes on its features can leave
    /// out their type, and F# then infers a tensor.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One declared label per row, in source order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <returns>The drawn settings and the selection, including the winner refitted on all rows.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">A plan cannot fit with the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring
    /// failed.</exception>
    public static SearchResult<TSettings, MulticlassPlanSelection<TModel>> SelectBest<TSettings, TModel>(
        ValidationScores scores, SearchSpace<TSettings> space, Func<TSettings, IMulticlassClassifier<TModel>> plan,
        Tensor<double> features, string[] targets, ValidationSplit split)
        where TSettings : notnull
        where TModel : IMulticlassClassificationModel
        => SelectBest(scores, space, plan, features, targets, split, options: null, CancellationToken.None);
#pragma warning restore RS0026

    private static PlanSearch<TModel> Candidates<TModel>(
        IReadOnlyList<IMulticlassClassifier<TModel>> plans, Tensor<double> features, string[] targets,
        Scoring scoring, CancellationToken cancellationToken)
        where TModel : IMulticlassClassificationModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        var classes = SharedClasses(candidates, plan => plan.Classes, scoring);
        var observed = CheckClassRows(classes, features, targets, scoring,
            Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        return new(scoring with { Classes = classes }, Array.ConvertAll(observed, position => (double)position), null,
            Array.ConvertAll(candidates, plan => FoldFitOf(plan, features, targets, scoring.FitWeights, cancellationToken)),
            (i, run) => FitClasses(candidates[i], features, targets, scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    // One matrix holds the probabilities of a plan, so scores and decisions compare only if every plan has the same columns.
    private static ClassLabels SharedClasses<TPlan>(TPlan[] plans, Func<TPlan, ClassLabels> classesOf, Scoring scoring)
    {
        var first = classesOf(plans[0]);
        var other = Array.FindIndex(plans, plan => !first.Equals(classesOf(plan)));
        return other < 0 ? first
            : throw new ArgumentException($"The plan at index {scoring.DescribePlan(other)} has other classes than the "
                + "first plan, or has them in another order.",
                scoring.DescribeSettings is null ? nameof(plans) : "plan");
    }
}
