// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    // The type of the plan and of the targets tell these from the overloads for a regressor and for two labels. The
    // priorities keep the preview version of F# from choosing them for a plan without a type.
#pragma warning disable RS0026 // Overloads with optional parameters
    /// <summary>Fits and tests a classifier for several classes on each fold of a split.</summary>
    /// <remarks>
    /// <para>The result holds one probability per declared class for each held-out row, with the log loss and a confusion
    /// matrix for each fold and for all held-out rows together.</para>
    /// <para>A classifier needs training rows of every declared class. If a fold would train without one, the call fails
    /// before it fits any fold, and the message names the first such fold and class.
    /// <see cref="Splits.StratifiedKFold"/> spreads the rows of each class over the folds. A test fold can lack a class. It
    /// then keeps its column, and a row of zeros in the confusion matrix of that fold.</para>
    /// <para>The rules for rows that no fold holds out, several workers, failed folds and cancellation are the same as for
    /// a regressor.</para>
    /// </remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. It declares the classes and their order.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One declared label per row. Every class must occur in each training set.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out class probabilities in source order, with the scores of each fold and of all folds
    /// together.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a target is not
    /// a declared class, a fold trains without one of the classes, a feature is infinite, or a feature is missing and the
    /// plan does not accept it.</exception>
    /// <exception cref="InvalidOperationException">A fitted model has other classes than the plan, or another
    /// order.</exception>
    [OverloadResolutionPriority(-14)]
    public static MulticlassValidationResult CrossValidate<TModel>(IMulticlassClassifier<TModel> plan,
        Tensor<double> features, string[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IMulticlassClassificationModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        cancellationToken.ThrowIfCancellationRequested();
        return RunClasses(plan, features, targets, null, null, split, options, cancellationToken);
    }

    /// <summary>Fits and tests a classifier for several classes on each fold, with row weights.</summary>
    /// <remarks>
    /// The same weights apply to fitting and scoring unless <paramref name="weightUse"/> limits them to one. They do not
    /// change the split. If the fits use the weights, every training fold needs a row with a positive weight in each
    /// declared class. All folds are checked before the first fit, and the message names the first fold and class that
    /// fail. The log loss and accuracy of a held-out set with no weight are NaN. The other rules are those of
    /// <c>CrossValidate</c>.
    /// </remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="plan">Classifier to fit on each training set. It declares the classes and their order.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One declared label per row.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="weightUse">Whether to weight fitting, scoring or both.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out class probabilities in source order, with the scores of each fold and of all folds
    /// together.</returns>
    /// <exception cref="NotSupportedException">The fits need weights and the plan cannot use them.</exception>
    /// <exception cref="ArgumentException">The shape, a feature, a label, a weight or the split is invalid, or a training
    /// fold lacks one of the classes.</exception>
    /// <exception cref="InvalidOperationException">A fitted model has other classes than the plan, or another
    /// order.</exception>
    [OverloadResolutionPriority(-2)]
    public static MulticlassValidationResult CrossValidateWeighted<TModel>(IMulticlassClassifier<TModel> plan,
        Tensor<double> features, string[] targets, double[] weights, ValidationSplit split,
        WeightUse weightUse = WeightUse.FitAndScore, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IMulticlassClassificationModel
    {
        CheckWeightedInputs(plan, features, targets, weights, split, weightUse, cancellationToken);
        var fitWeights = weightUse == WeightUse.ScoreOnly ? null : weights;
        if (fitWeights is not null && plan is not IWeightedMulticlassClassifier<TModel> { AcceptsWeights: true })
        {
            throw RowWeights.ClassifierNotSupported(plan);
        }

        // Compare the length with the targets first, so that a wrong number of targets is not reported as one of weights.
        DenseData.TrainingShape(features.Lengths, targets.Length);
        RowWeights.Check(weights, targets.Length);
        return RunClasses(plan, features, targets, fitWeights, weightUse == WeightUse.FitOnly ? null : weights, split,
            options, cancellationToken);
    }
#pragma warning restore RS0026

    private static MulticlassValidationResult RunClasses<TModel>(IMulticlassClassifier<TModel> plan,
        Tensor<double> features, string[] targets, double[]? fitWeights, double[]? scoreWeights, ValidationSplit split,
        FitOptions? options, CancellationToken cancellationToken)
        where TModel : IMulticlassClassificationModel
    {
        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(), acceptsMissingFeatures: plan.AcceptsMissingFeatures);
        var classes = plan.Classes;
        var actual = classes.EncodeTargets(targets);
        var seed = run.Seed!.Value;
        var assignments = AssignFolds(split, targets.Length, seed);
        CheckFoldClasses(classes, actual, assignments, fitWeights);

        var probabilities = new double[checked(targets.Length * classes.Count)];
        Array.Fill(probabilities, double.NaN);
        var given = new double[targets.Length];
        var predicted = new int[targets.Length];
        var losses = new double[split.Folds];
        var decisions = new MulticlassConfusionMatrix[split.Folds];
        var fitOptions = run with { MaxDegreeOfParallelism = 1 };
        RunFoldJobs(split.Folds, run.MaxDegreeOfParallelism, EvaluateFold, cancellationToken);

        // Reduce in source order after all disjoint writes have completed.
        var (pooledLoss, pooledDecisions) = Score(RowsWhere(fold => fold != FoldAssignment.NotHeldOut));
        cancellationToken.ThrowIfCancellationRequested();
        return new(seed, classes, assignments, probabilities, losses, decisions, pooledLoss, pooledDecisions);

        int[] RowsWhere(Func<int, bool> isSelected) =>
            [.. Enumerable.Range(0, assignments.Length).Where(row => isSelected(assignments[row]))];

        void EvaluateFold(int fold)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var trainRows = RowsWhere(place => place != fold);
            var testRows = RowsWhere(place => place == fold);
            var training = SelectRows(features, trainRows, cancellationToken);
            var labels = Array.ConvertAll(trainRows, row => targets[row]);
            TModel model;
            try
            {
                model = fitWeights is null
                    ? plan.Fit(training, labels, fitOptions, cancellationToken)
                    : ((IWeightedMulticlassClassifier<TModel>)plan).FitWeighted(training, labels,
                        RowWeights.Select(fitWeights, trainRows), fitOptions, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                // A plan that does not derive from MulticlassClassifier may not have checked this.
                ModelClassesException.ThrowIfDifferent(model.Classes, classes);
            }
            catch (ModelClassesException error)
            {
                throw new InvalidOperationException($"The model of fold {fold} does not have the classes of its plan in the "
                    + "same order.", error);
            }

            var estimates = new double[checked(testRows.Length * classes.Count)];
            model.PredictProbabilitiesInto(SelectRows(features, testRows, cancellationToken).AsReadOnlyTensorSpan(), estimates);
            cancellationToken.ThrowIfCancellationRequested();
            var (foldGiven, foldPredicted) = MulticlassMetrics.Read(Array.ConvertAll(testRows, row => actual[row]),
                new ReadOnlyTensorSpan<double>(estimates, [testRows.Length, classes.Count]), classes);
            for (var i = 0; i < testRows.Length; i++)
            {
                var row = testRows[i];
                estimates.AsSpan(i * classes.Count, classes.Count).CopyTo(probabilities.AsSpan(row * classes.Count));
                given[row] = foldGiven[i];
                predicted[row] = foldPredicted[i];
            }

            (losses[fold], decisions[fold]) = Score(testRows);
        }

        // Every value that this reads belongs to one of the rows, so folds can call it at the same time.
        (double, MulticlassConfusionMatrix) Score(int[] rows)
        {
            var weights = scoreWeights is null ? [] : RowWeights.Select(scoreWeights, rows);
            return (MulticlassMetrics.MeanLoss(RowWeights.Select(given, rows), weights),
                new(classes, Array.ConvertAll(rows, row => actual[row]), Array.ConvertAll(rows, row => predicted[row]),
                    weights));
        }
    }

    // Finds the first fold that would train without a declared class, before any fold is fitted.
    private static void CheckFoldClasses(ClassLabels classes, int[] actual, int[] assignments, double[]? weights)
    {
        // A fold lacks a class only if it holds out every row of the class. So follow one fold per class. That needs no
        // table of folds by classes, which could be far larger than the data.
        const int NoRows = -2;

        // Every fold trains on a row that no fold holds out.
        const int InEveryFold = FoldAssignment.NotHeldOut;
        var holders = new int[classes.Count];
        Array.Fill(holders, NoRows);
        for (var row = 0; row < actual.Length; row++)
        {
            if (weights?[row] == 0)
            {
                continue;
            }

            ref var holder = ref holders[actual[row]];
            var fold = assignments[row];
            holder = holder == NoRows || holder == fold ? fold : InEveryFold;
        }

        var (firstFold, missing) = (int.MaxValue, -1);
        for (var column = 0; column < holders.Length; column++)
        {
            // Without any rows, a class is missing from fold 0 and from every other one.
            var fold = holders[column] == NoRows ? 0 : holders[column];
            if (fold != InEveryFold && fold < firstFold)
            {
                (firstFold, missing) = (fold, column);
            }
        }

        if (missing < 0)
        {
            return;
        }

        var weight = weights is null ? "" : " with positive weight";
        int[] rows = [.. Enumerable.Range(0, actual.Length).Where(row => actual[row] == missing && weights?[row] != 0)];
        var advice = rows switch
        {
            [] => $"No other row{weight} has it either.",
            [var only] => $"Only row {only} has it{weight}, so no fold can hold out that row.",
            _ => "Splits.StratifiedKFold spreads the rows of each class over the folds.",
        };
        throw new ArgumentException($"The training rows of fold {firstFold} have no examples of class "
            + $"'{MessageText.Describe(classes[missing])}'{weight}. A classifier needs rows of every declared class. {advice}",
            weights is not null ? nameof(weights) : rows.Length == 0 ? "targets" : "split");
    }
}
