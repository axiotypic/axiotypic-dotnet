// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>One primary measure for choosing a plan and optional measures for reporting.</summary>
/// <remarks>Use the same set for every candidate. Only the primary measure affects the choice.</remarks>
/// <example>
/// Give the list of candidates an interface type in F#. Here the primary score favors smaller absolute errors.
/// The root mean squared error also appears in each report, but it cannot change which penalty wins.
/// <code language="fsharp">
/// open System
/// open System.Numerics.Tensors
/// open Axiotypic.MachineLearning
///
/// let x = Tensor.Create([| 0.; 1.; 2.; 3. |], ReadOnlySpan&lt;nativeint&gt;([| 4n; 1n |]))
/// let y = [| 1.; 3.; 5.; 7. |]
/// let plans: IRegressor&lt;_&gt; list = [ Regressors.Ridge 1.; Regressors.Ridge 10. ]
/// let scores = ValidationScores(ValidationScore.MeanAbsoluteError, ValidationScore.RootMeanSquaredError)
/// let split = Splits.KFold(2, shuffle = false)
/// let choice = Validation.SelectBest(scores, plans, x, y, split)
/// let winner = choice.BestIndex // 0, the plan with penalty 1
/// </code>
/// </example>
public sealed class ValidationScores
{
    /// <summary>Copies the measures in report order, with the primary measure first.</summary>
    /// <param name="primary">The first measure in the report and the only one used to choose a plan.</param>
    /// <param name="additional">Other measures to report in order. They do not affect selection.</param>
    /// <exception cref="ArgumentException">A measure or the array is null, or two names are equal.</exception>
    public ValidationScores(ValidationScore primary, params ValidationScore[] additional)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(additional);
        ValidationScore[] scores = [primary, .. additional];
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var score in scores)
        {
            if (score is null || !names.Add(score.Name))
            {
                throw new ArgumentException("Supply a measure with a distinct name for each score.", nameof(additional));
            }
        }

        All = ImmutableCollectionsMarshal.AsImmutableArray(scores);
    }

    private ValidationScores(ValidationScores source, double[] weights, WeightUse weightUse)
    {
        All = source.All;
        IncludeTrainingScores = source.IncludeTrainingScores;
        IncludeTimings = source.IncludeTimings;
        KeepModels = source.KeepModels;
        Progress = source.Progress;
        FitWeights = weightUse == WeightUse.ScoreOnly ? null : weights;
        ScoreWeights = weightUse == WeightUse.FitOnly ? null : weights;
    }

    internal double[]? FitWeights { get; }

    internal double[]? ScoreWeights { get; }

    /// <summary>Returns a new request with a copy of the weights in source row order. It keeps the measures and options.</summary>
    /// <remarks>
    /// Use the request with CrossValidate, SelectBest or EvaluateSelection. The weights do not change the split.
    /// Fitting weights apply to transforms and refits too. Scoring weights apply to every measure, including optional
    /// training scores. A test fold with no positive weight has undefined scores. Selection requires a defined primary
    /// score on every test fold. Use <see cref="WeightUse.ScoreOnly"/> for plans that cannot fit with weights.
    /// </remarks>
    /// <param name="weights">One finite, nonnegative weight per source row, with at least one above zero.</param>
    /// <param name="weightUse">Whether the weights apply to fits, scores or both.</param>
    /// <exception cref="ArgumentException">The weights or their use are invalid.</exception>
    /// <exception cref="NotSupportedException">A requested score cannot use weights.</exception>
    public ValidationScores WithWeights(double[] weights, WeightUse weightUse = WeightUse.FitAndScore)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (!Enum.IsDefined(weightUse))
        {
            throw new ArgumentOutOfRangeException(nameof(weightUse), weightUse, "The use of the weights is unknown.");
        }

        if (weights.Length == 0)
        {
            throw new ArgumentException("Supply at least one weight.", nameof(weights));
        }

        RowWeights.CheckValues(weights);
        if (weightUse != WeightUse.FitOnly)
        {
            foreach (var score in All)
            {
                if (!score.AcceptsWeights)
                {
                    throw new NotSupportedException($"The score '{score.Name}' does not support row weights.");
                }
            }
        }

        return new ValidationScores(this, [.. weights], weightUse);
    }

    /// <summary>Gets the measure that chooses the plan, including its direction and comparison rule.</summary>
    public ValidationScore Primary => All[0];

    /// <summary>Gets the measures in report order.</summary>
    public IReadOnlyList<ValidationScore> All { get; }

    /// <summary>Whether to predict and score the training rows of each fold too. The default is false.</summary>
    public bool IncludeTrainingScores { get; init; }

    /// <summary>Whether to record elapsed time for each fit and held-out prediction. The default is false.</summary>
    public bool IncludeTimings { get; init; }

    /// <summary>Whether to keep the models that made the returned predictions. The default is false.</summary>
    /// <remarks>Selection keeps the winner's fold models. Nested validation keeps the outer models only.</remarks>
    public bool KeepModels { get; init; }

    /// <summary>Gets the optional monitor for one validation call. The default is null.</summary>
    /// <remarks>WithWeights keeps the same monitor. Give each run its own monitor.</remarks>
    public ValidationProgress? Progress { get; init; }
}
