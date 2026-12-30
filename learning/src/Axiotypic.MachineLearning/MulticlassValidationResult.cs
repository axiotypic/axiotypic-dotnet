// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning;

/// <summary>The probabilities, predicted classes and scores from a complete validation run of a classifier with several
/// declared classes.</summary>
/// <remarks>The score properties refer to the primary measure. Use <see cref="Metrics"/> for the full list. Every table
/// uses the order of <see cref="Classes"/>, including for a class that no test row has.</remarks>
/// <typeparam name="TModel">The type of model fitted by the plan.</typeparam>
public sealed class MulticlassValidationResult<TModel> : IContentSource
{
    private readonly CrossValidationResult<TModel> _run;
    private readonly double[] _probabilities;
    private readonly int[] _observed;
    private readonly double[]? _weights;

    internal MulticlassValidationResult(ClassLabels classes, int[] observed, double[]? scoreWeights,
        CrossValidationResult<TModel> run)
    {
        Classes = classes;
        _run = run;
        _observed = observed;
        _weights = scoreWeights;
        _probabilities = [.. run.Predictions];
        var labels = new string?[observed.Length];
        for (var row = 0; row < labels.Length; row++)
        {
            labels[row] = run.FoldAssignments[row] == FoldAssignment.NotHeldOut ? null : classes.Labels[Decide(row)];
        }

        PredictedLabels = ImmutableCollectionsMarshal.AsImmutableArray(labels);
    }

    /// <summary>Gets the declared classes, which are the columns of the probabilities.</summary>
    public ClassLabels Classes { get; }

    /// <summary>Gets a matrix with one row per observation, in source order, and one column per declared
    /// class.</summary>
    /// <remarks>The model that predicts a row was not fitted on it. A row that was only trained on has NaN in every
    /// column.</remarks>
    public ReadOnlyTensorSpan<double> Probabilities =>
        _probabilities.AsReadOnlyTensorSpan([_observed.Length, Classes.Count]);

    /// <summary>Gets the most probable class of each observation, in source order, or null for a row that was only
    /// trained on.</summary>
    /// <remarks>If several classes share the largest probability exactly, the one declared first is the
    /// prediction.</remarks>
    public IReadOnlyList<string?> PredictedLabels { get; }

    /// <summary>Gets the run seed, including when generated automatically.</summary>
    public ulong Seed => _run.Seed;

    /// <summary>Gets the zero-based index of the fold that held out each source row, or -1 for a row that was only
    /// trained on.</summary>
    /// <remarks>To use the same folds again, pass them to <see cref="Splits.FromAssignments"/>.</remarks>
    public IReadOnlyList<int> FoldAssignments => _run.FoldAssignments;

    /// <summary>Gets the named measures, primary first.</summary>
    public IReadOnlyList<MetricScores> Metrics => _run.Metrics;

    /// <summary>Gets the primary score of each test fold, in fold order.</summary>
    public IReadOnlyList<double> FoldScores => _run.FoldScores;

    /// <summary>Gets the unweighted mean of the fold scores, or NaN if a fold has no score.</summary>
    public double MeanFoldScore => _run.MeanFoldScore;

    /// <summary>Gets the primary score of all held-out rows together.</summary>
    public double PooledScore => _run.PooledScore;

    /// <summary>Gets timings in fold order, or an empty list if not requested.</summary>
    public IReadOnlyList<FoldTiming> Timings => _run.Timings;

    /// <summary>Gets the models used for prediction in fold order, or an empty list if not requested.</summary>
    /// <remarks>The list is read-only. It holds the fitted models themselves, without copying them.</remarks>
    public IReadOnlyList<TModel> FoldModels => _run.FoldModels;

    /// <summary>Counts each combination of an actual and a predicted class over all held-out rows.</summary>
    /// <remarks>The weights in the table are those used for the scores, or one per row without scoring
    /// weights.</remarks>
    public MulticlassConfusionMatrix CountDecisions() =>
        Count(fold => fold != FoldAssignment.NotHeldOut);

    /// <summary>Counts each combination of an actual and a predicted class over the test rows of one fold.</summary>
    /// <remarks>The table has every declared class, even those that no test row of the fold has. Its weights are those
    /// used for the scores, or one per row without scoring weights.</remarks>
    /// <param name="fold">The zero-based index of the fold.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such fold.</exception>
    public MulticlassConfusionMatrix CountDecisions(int fold)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fold);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(fold, FoldScores.Count);
        return Count(assigned => assigned == fold);
    }

    /// <summary>Shows held-out scores by fold, followed by the mean of the folds and the pooled score.</summary>
    /// <remarks><see cref="ContentOptions.MaxRows"/> limits the number of folds shown. Both summaries still cover every
    /// fold.</remarks>
    public RichContent ToContent(ContentOptions options) => _run.ToContent(options);

    /// <summary>Writes the scores as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => _run.ToString();

    private MulticlassConfusionMatrix Count(Func<int, bool> includes)
    {
        int[] rows = [.. Enumerable.Range(0, _observed.Length).Where(row => includes(FoldAssignments[row]))];
        return new(Classes, MulticlassTargets.Select<int>(_observed, rows), Array.ConvertAll(rows, Decide),
            _weights is null ? [] : RowWeights.Select(_weights, rows));
    }

    private int Decide(int row) => ClassLabels.Decide(_probabilities.AsSpan(row * Classes.Count, Classes.Count));
}
