// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    // The frame package supplies the fit for a set of source rows. Only scoring uses the encoded targets.
    internal static CrossValidationResult<TModel> RunFrameClassifier<TModel>(ValidationScores scores, LabelRule rule,
        double[] targets, ValidationSplit split, FitOptions? options, FoldFit<TModel> fit,
        CancellationToken cancellationToken)
    {
        var scoring = new Scoring(scores, classifier: true);
        scoring.CheckRows(targets.Length);
        var run = FitOptions.Resolve(options);
        var encoded = EncodeFrameLabels(scores, rule, targets, nameof(scores));
        var assignments = AssignFolds(split, targets.Length, run.Seed!.Value);
        CheckFrameFolds(rule, encoded, assignments, split, scoring.FitWeights);
        RejectFrameFitWeights(scoring);
        scores.Progress?.Begin(split.Folds);
        return (CrossValidationResult<TModel>)RunFolds(assignments, split.Folds, encoded, scoring, run, fit,
            rule, scoring.KeepModels, planIndex: null, cancellationToken);
    }

    internal static RepeatedValidationResult<TModel> RunRepeatedFrameClassifier<TModel>(ValidationScores scores,
        LabelRule rule, double[] targets, SplitSequence split, FitOptions? options,
        Func<int?, FoldFit<TModel>> fitForRepetition, CancellationToken cancellationToken)
    {
        var scoring = new Scoring(scores, classifier: true);
        scoring.CheckRows(targets.Length);
        var encoded = EncodeFrameLabels(scores, rule, targets, nameof(scores));
        var run = FitOptions.Resolve(options);
        var validation = new RepeatedRun(scoring, encoded, split, run, rule, nameof(split), cancellationToken);

        // A later draw can lose a class even when the first draw is valid. Draw caches the checked splits
        // so the workers fit exactly those rows and the progress monitor starts only after all checks pass.
        for (var repetition = 0; repetition < split.Repetitions; repetition++)
        {
            try
            {
                validation.Draw(repetition);
            }
            catch (ArgumentException error) when (split.Rule is not null)
            {
                // Reconstruct only a failed draw. Explicit and forward splits already name the missing class.
                var seed = split.SeedFor(run.Seed!.Value, repetition);
                var assignments = AssignFolds(split.Rule, targets.Length, seed, nameof(split));
                throw FrameFoldError(error, rule, encoded, assignments, scoring.FitWeights, repetition);
            }
        }

        RejectFrameFitWeights(scoring);
        validation.Begin();
        var history = new PredictionHistory(targets.Length);
        var repetitions = new ValidationRepetition<TModel>[split.Repetitions];
        for (var repetition = 0; repetition < repetitions.Length; repetition++)
        {
            var (seed, rows) = validation.Draw(repetition);
            repetitions[repetition] = RunRepetition(repetition, rows, encoded, scoring, run with { Seed = seed },
                fitForRepetition(repetition), history, plan: null, search: null, selections: null, cancellationToken);
        }

        return new RepeatedValidationResult<TModel>(run.Seed!.Value, repetitions, history.Predictions, history.Counts,
            rule);
    }

    // The frame package checks the outcomes, and gives the position of each row's class. Every class occurs.
    internal static MulticlassValidationResult<TModel> RunFrameClasses<TModel>(ValidationScores scores,
        ClassLabels classes, int[] observed, ValidationSplit split, FitOptions? options, FoldFit<TModel> fit,
        CancellationToken cancellationToken)
    {
        var scoring = new Scoring(scores, classifier: true, severalClasses: true) { Classes = classes };
        scoring.CheckRows(observed.Length);
        RejectFrameFitWeights(scoring);
        return RunClasses(classes, observed, scores, scoring, split, options, fit, cancellationToken);
    }

    // Check the plans before binding their columns. The search copies the list, so both use the same plans.
    internal static MulticlassPlanSelection<TModel> SelectFrameClasses<TPlan, TModel>(ValidationScores scores,
        IReadOnlyList<TPlan> plans, Func<TPlan, ClassLabels> classesOf, int rows, ValidationSplit split,
        FitOptions? options, Func<TPlan[], (int[] Observed, FramePlanFit<TModel>[] Fits)> bind,
        CancellationToken cancellationToken)
        where TPlan : class
    {
        var scoring = new Scoring(scores, classifier: true, severalClasses: true);
        var candidates = CheckSelection(plans, scoring, rows, _ => RejectFrameFitWeights(scoring), cancellationToken);
        var classes = SharedClasses(candidates, classesOf, scoring);
        var (observed, fits) = bind(candidates);
        return new PlanSearch<TModel>(scoring with { Classes = classes },
            Array.ConvertAll(observed, position => (double)position), null, Array.ConvertAll(fits, fit => fit.Fold),
            (i, run) => fits[i].AllRows(run), cancellationToken).SelectClasses(split, options);
    }

    // The fits of one plan in a search: on the rows of a fold, then on every row if the plan wins.
    internal readonly record struct FramePlanFit<TModel>(FoldFit<TModel> Fold, Func<FitOptions, TModel> AllRows);

    internal static ThresholdSelection<TModel> SelectFrameThreshold<TPlan, TModel>(IReadOnlyList<TPlan> plans,
        Func<TPlan, LabelRule> ruleOf, int rows, ValidationSplit split, ThresholdSearch search, FitOptions? options,
        Func<TPlan[], (double[] Labels, FramePlanFit<TModel>[] Fits)> bind, CancellationToken cancellationToken)
        where TPlan : class
        => new(FrameCandidates(plans, ruleOf, rows, new Scoring(search), bind, cancellationToken).Select(split, options));

    // Keep the outer refits. A frame classifier holds only its feature rules and coefficients.
    internal static NestedValidationResult EvaluateFrameThreshold<TPlan, TModel>(IReadOnlyList<TPlan> plans,
        Func<TPlan, LabelRule> ruleOf, int rows, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, ThresholdSearch search, FitOptions? options,
        Func<TPlan[], (double[] Labels, FramePlanFit<TModel>[] Fits)> bind, CancellationToken cancellationToken)
        where TPlan : class
        => FrameCandidates(plans, ruleOf, rows, new Scoring(search) { KeepModels = true }, bind, cancellationToken)
            .Evaluate(outerSplit, innerSplit, options);

    // Check the plans before binding their columns. The search copies the list, so both use the same plans.
    private static PlanSearch<TModel> FrameCandidates<TPlan, TModel>(IReadOnlyList<TPlan> plans,
        Func<TPlan, LabelRule> ruleOf, int rows, Scoring scoring,
        Func<TPlan[], (double[] Labels, FramePlanFit<TModel>[] Fits)> bind, CancellationToken cancellationToken)
        where TPlan : class
    {
        var candidates = CheckSelection(plans, scoring, rows, _ => RejectFrameFitWeights(scoring), cancellationToken);
        var rule = SharedLabels(candidates, ruleOf, scoring);
        var (labels, fits) = bind(candidates);
        return new(scoring, EncodeFrameLabels(scoring.Scores!, rule, labels, "search"), rule,
            Array.ConvertAll(fits, fit => fit.Fold), (i, run) => fits[i].AllRows(run), cancellationToken);
    }

    // Reject an unknown label at its source row. Only the split checks know where a class is missing.
    private static double[] EncodeFrameLabels(ValidationScores scores, LabelRule rule, double[] data,
        string scoresParameter)
    {
        foreach (var score in scores.All)
        {
            if (score.DecisionRule is { } decision &&
                (rule.PositiveLabel != decision.PositiveLabel || rule.NegativeLabel != decision.NegativeLabel))
            {
                throw new ArgumentException($"The labels for '{score.Name}' must match the classifier's labels.",
                    scoresParameter);
            }
        }

        return rule.EncodeTargets<double>(data, nameof(data));
    }

    private static void CheckFrameFolds(LabelRule rule, double[] encoded, int[] assignments, ValidationSplit split,
        double[]? weights)
    {
        try
        {
            CheckFoldLabels(rule, encoded, assignments, split, weights);
        }
        catch (ArgumentException error)
        {
            throw FrameFoldError(error, rule, encoded, assignments, weights, null);
        }
    }

    // The shared check can report the label that remains. On failure identify the missing label too.
    // A fold loses a class only if it holds out every effective example of that class.
    private static ArgumentException FrameFoldError(ArgumentException error, LabelRule rule, double[] encoded,
        int[] assignments, double[]? weights, int? repetition)
    {
        var positive = MissingFrom(1);
        var negative = MissingFrom(0);
        var fold = Math.Min(positive, negative);
        if (fold == int.MaxValue)
        {
            return error;
        }

        var where = repetition is null ? $"fold {fold}" : $"repetition {repetition}, fold {fold}";
        var missing = positive == negative ? "either class"
            : FormattableString.Invariant($"class {(positive < negative ? rule.PositiveLabel : rule.NegativeLabel)}");
        var qualification = weights is null ? "" : " with positive weight";
        return new ArgumentException($"The training rows of {where} have no examples of {missing}{qualification}.",
            error.ParamName, error);

        int MissingFrom(double label)
        {
            int? heldOut = null;
            for (var row = 0; row < encoded.Length; row++)
            {
                if (encoded[row] != label || weights?[row] == 0)
                {
                    continue;
                }

                heldOut ??= assignments[row];
                if (heldOut == FoldAssignment.NotHeldOut || heldOut != assignments[row])
                {
                    return int.MaxValue;
                }
            }

            return heldOut ?? 0;
        }
    }

    // Check class coverage first so an invalid training fold identifies the problem even with fitting weights.
    private static void RejectFrameFitWeights(Scoring scoring)
    {
        if (scoring.FitWeights is not null)
        {
            throw new NotSupportedException("Frame feature preparation does not support fitting weights. "
                + "Use WeightUse.ScoreOnly to weight just the scores.");
        }
    }
}
