// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
#pragma warning disable RS0026 // The plan and target types distinguish this overload.
    /// <summary>Fits a classifier for several declared classes once per fold and scores its probabilities with all
    /// requested measures.</summary>
    /// <remarks>
    /// <para>Every training set needs a row of every declared class. With fitting weights, each class needs a row with
    /// a weight above 0. The call checks all folds before the first fit. If one fails, the message names the first such
    /// fold and its missing classes. If every fitting weight is above 0, <see cref="Splits.StratifiedKFold"/> avoids
    /// this. It balances the numbers of rows and does not see the weights. It needs at least as many rows of each class
    /// as there are folds.</para>
    /// <para>A test set can lack a class. The class still has its column in the probabilities, and its row and column
    /// in each confusion matrix.</para>
    /// <para>Use <see cref="ValidationScore.LogLoss"/> and <see cref="ValidationScore.MulticlassAccuracy"/> for the
    /// scores. See <see cref="ValidationScores"/> for optional weights, training scores, timings and fold models. A
    /// failed fit stops the run.</para>
    /// </remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="scores">Measures and optional outputs such as training scores and fitted models.</param>
    /// <param name="plan">Classifier to fit on each training set. Its classes are the columns of the
    /// probabilities.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One declared label per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out probabilities in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, a feature, label or weight is not valid, the
    /// split does not suit the rows, a training set lacks a class, or a score does not support several
    /// classes.</exception>
    /// <exception cref="NotSupportedException">The fits need weights and the plan cannot use them.</exception>
    /// <exception cref="InvalidOperationException">A fitted model changed the classes or their order, or returned
    /// probabilities that are not valid.</exception>
    /// <example>
    /// Each training set has one row of each class, so the baseline gives every held-out row three equal probabilities.
    /// The tie goes to the class declared first, and one row in three has that class.
    /// <code>
    /// using Axiotypic.MachineLearning;
    /// using System.Numerics.Tensors;
    ///
    /// var plan = Classifiers.ClassShares(new ClassLabels("A", "B", "C"));
    /// var x = Tensor.Create(new double[] { 1, 2, 3, 4, 5, 6 }, [6, 1]);
    /// string[] y = ["A", "B", "C", "A", "B", "C"];
    /// var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy);
    /// var report = Validation.CrossValidate(scores, plan, x, y, Splits.StratifiedKFold(2, y));
    /// double loss = report.PooledScore;                        // ln(3), about 1.10
    /// double accuracy = report.Metrics[1].PooledScore.Value;   // 1/3
    /// int wrong = report.CountDecisions().GetCount("C", "A");  // 2
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open System.Numerics.Tensors
    /// open Axiotypic.MachineLearning
    ///
    /// let plan = Classifiers.ClassShares(ClassLabels("A", "B", "C"))
    /// let x = Tensor.Create([| 1.; 2.; 3.; 4.; 5.; 6. |], ReadOnlySpan&lt;nativeint&gt;([| 6n; 1n |]))
    /// let y = [| "A"; "B"; "C"; "A"; "B"; "C" |]
    /// let scores = ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy)
    /// let report = Validation.CrossValidate(scores, plan, x, y, Splits.StratifiedKFold(2, y))
    /// let loss = report.PooledScore                        // ln(3), about 1.10
    /// let accuracy = report.Metrics[1].PooledScore.Value   // 1/3
    /// let wrong = report.CountDecisions().GetCount("C", "A") // 2
    /// </code>
    /// </example>
    public static MulticlassValidationResult<TModel> CrossValidate<TModel>(ValidationScores scores,
        IMulticlassClassifier<TModel> plan, Tensor<double> features, string[] targets, ValidationSplit split,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IMulticlassClassificationModel
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        cancellationToken.ThrowIfCancellationRequested();
        var classes = plan.Classes;
        var scoring = new Scoring(scores, classifier: true, severalClasses: true) { Classes = classes };
        scoring.CheckRows(targets.Length);
        if (scoring.FitWeights is not null)
        {
            RequireWeightedFit(plan);
        }

        var observed = CheckClassRows(classes, features, targets, scoring, plan.AcceptsMissingFeatures);

        var run = FitOptions.Resolve(options);
        var assignments = AssignFolds(split, targets.Length, run.Seed!.Value);
        CheckFoldClasses(classes, observed, assignments, split, scoring.FitWeights);
        scores.Progress?.Begin(split.Folds);
        var result = (CrossValidationResult<TModel>)RunFolds(assignments, split.Folds,
            Array.ConvertAll(observed, position => (double)position), scoring, run,
            FoldFitOf(plan, features, targets, scoring.FitWeights, cancellationToken), scoring.KeepModels,
            planIndex: null, cancellationToken);
        return new MulticlassValidationResult<TModel>(classes, observed, scoring.ScoreWeights, result);
    }
#pragma warning restore RS0026

    private static FoldFit<TModel> FoldFitOf<TModel>(IMulticlassClassifier<TModel> plan, Tensor<double> features,
        string[] targets, double[]? fitWeights, CancellationToken cancellationToken)
        where TModel : IMulticlassClassificationModel
        => FoldFitOf(rows => SelectRows(features, rows, cancellationToken),
            (rows, training, _, weights, options) =>
            {
                var labels = MulticlassTargets.Select<string>(targets, rows);
                return FitClasses(plan, training, labels, weights, options, cancellationToken);
            },
            (model, rows, probabilities) =>
            {
                model.PredictProbabilitiesInto(rows.AsReadOnlyTensorSpan(), probabilities);
                if (Metrics.FindInvalidRow(probabilities, plan.Classes.Count) is { } problem)
                {
                    throw new InvalidOperationException("A fitted model gave the rows of a fold probabilities that are "
                        + "not valid. " + problem);
                }
            },
            cancellationToken, fitWeights, outputs: plan.Classes.Count);

    private static TModel FitClasses<TModel>(IMulticlassClassifier<TModel> plan, Tensor<double> features,
        string[] targets, double[]? weights, FitOptions options, CancellationToken cancellationToken)
        where TModel : IMulticlassClassificationModel
    {
        var model = weights is null ? plan.Fit(features, targets, options, cancellationToken)
            : ((IWeightedMulticlassClassifier<TModel>)plan).FitWeighted(features, targets, weights, options,
                cancellationToken);

        // Another order would move every probability to the wrong class without any other sign.
        return plan.Classes.Equals(model.Classes) ? model : throw new InvalidOperationException(
            "The fitted model must have the classes of its plan, in the same order.");
    }

    private static void RequireWeightedFit<TModel>(IMulticlassClassifier<TModel> plan)
        where TModel : IMulticlassClassificationModel
    {
        if (plan is not IWeightedMulticlassClassifier<TModel> { AcceptsWeights: true })
        {
            throw RowWeights.ClassifierNotSupported(plan);
        }
    }

    // Checks all rows before a split divides them, and returns the position of each row's class.
    private static int[] CheckClassRows(ClassLabels classes, Tensor<double> features, string[] targets, Scoring scoring,
        bool acceptsMissingFeatures)
    {
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(), acceptsMissingFeatures: acceptsMissingFeatures);
        var observed = classes.EncodeTargets(targets);
        MulticlassTargets.CheckEveryClass(classes, observed, scoring.FitWeights,
            scoring.FitWeights is null ? nameof(targets) : "scores", hasWeights: scoring.FitWeights is not null);
        return observed;
    }

    // Finds the first fold whose training rows lack a class, before any fold is fitted. A fold does so if it holds out
    // every row of the class that counts, so the time does not grow with the number of folds times classes.
    private static void CheckFoldClasses(ClassLabels classes, int[] observed, int[] assignments, ValidationSplit split,
        double[]? weights)
    {
        const int Unknown = -2;
        var onlyFold = new int[classes.Count];
        Array.Fill(onlyFold, Unknown);
        for (var row = 0; row < observed.Length; row++)
        {
            if (weights?[row] == 0)
            {
                continue;
            }

            ref var only = ref onlyFold[observed[row]];
            only = only == Unknown || only == assignments[row] ? assignments[row] : FoldAssignment.NotHeldOut;
        }

        int[] missing = [.. Enumerable.Range(0, onlyFold.Length).Where(position => onlyFold[position] >= 0)];
        if (missing.Length == 0)
        {
            return;
        }

        var fold = missing.Min(position => onlyFold[position]);
        var names = classes.Describe([.. missing.Where(position => onlyFold[position] == fold)]);
        var advice = split is StratifiedGroupSplit
            ? "Keeping groups together can leave a class entirely in the test fold."
            : weights is null
            ? "Splits.StratifiedKFold avoids this. It needs at least as many rows of each class as there are folds."
            : "Rows with weight 0 do not count.";
        var counted = weights is null ? "" : " with a weight above 0";
        throw new ArgumentException($"The training rows of fold {fold}{counted} have no example of {names}. A classifier "
            + $"needs one of every declared class. {advice}", weights is null ? nameof(split) : "scores");
    }
}
