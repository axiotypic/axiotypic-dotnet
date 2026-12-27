// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning;

/// <summary>Which score is the best one.</summary>
/// <remarks>A metric does not say this itself.</remarks>
public enum BestScore
{
    /// <summary>The smallest, as for an error such as <c>Metrics.RootMeanSquaredError</c>.</summary>
    Smallest,

    /// <summary>The largest, as for <c>Metrics.RSquared</c>.</summary>
    Largest,
}

/// <summary>Which score of each plan is compared with those of the others.</summary>
public enum ComparedScore
{
    /// <summary>The score computed once across all held-out predictions.</summary>
    Pooled,

    /// <summary>The unweighted mean of the fold scores.</summary>
    MeanOfFolds,
}

/// <summary>The best of several plans, fitted to all rows, and the scores of every plan.</summary>
/// <remarks>The scores of the best plan are a little too good, because the plan was chosen for having them. For a fair
/// estimate, score <see cref="Model"/> on rows that were not part of the comparison.</remarks>
/// <typeparam name="TModel">The type of model fitted by the plans, including any fitted transforms.</typeparam>
public sealed class PlanSelection<TModel>
{
    internal PlanSelection(TModel model, int bestIndex, CrossValidationResult best, PlanScores[] scores)
    {
        Model = model;
        BestIndex = bestIndex;
        Seed = best.Seed;
        FoldAssignments = best.FoldAssignments;
        Predictions = best.Predictions;
        Scores = Array.AsReadOnly(scores);
    }

    /// <summary>Gets the best plan's model, fitted to all rows.</summary>
    public TModel Model { get; }

    /// <summary>Gets the zero-based position of the best plan in the list.</summary>
    public int BestIndex { get; }

    /// <summary>Gets the run seed, including when generated automatically.</summary>
    /// <remarks><c>CrossValidate</c> gives any of the plans the same folds and scores with this seed.</remarks>
    public ulong Seed { get; }

    /// <summary>
    /// Gets the zero-based index of the fold that held out each source row, or -1 for a row that was only trained on.
    /// Every plan had the same folds.
    /// </summary>
    public IReadOnlyList<int> FoldAssignments { get; }

    /// <summary>
    /// Gets the best plan's held-out prediction for each observation, in source order, or NaN for a row that was only
    /// trained on.
    /// </summary>
    /// <remarks>They come from the models fitted on each fold and not from <see cref="Model"/>. For a classifier, each
    /// one is the probability of the positive label. The predictions of the other plans are not kept.</remarks>
    public IReadOnlyList<double> Predictions { get; }

    /// <summary>Gets the scores of every plan, in the order of the list.</summary>
    public IReadOnlyList<PlanScores> Scores { get; }
}

/// <summary>The scores of one of the plans that were compared.</summary>
public sealed class PlanScores
{
    internal PlanScores(CrossValidationResult report)
    {
        FoldScores = report.FoldScores;
        MeanFoldScore = report.MeanFoldScore;
        PooledScore = report.PooledScore;
    }

    /// <summary>Gets the score on each held-out partition in fold order.</summary>
    public IReadOnlyList<double> FoldScores { get; }

    /// <summary>Gets the unweighted mean of all fold scores.</summary>
    public double MeanFoldScore { get; }

    /// <summary>Gets the score computed once across all held-out predictions in source order.</summary>
    public double PooledScore { get; }
}
