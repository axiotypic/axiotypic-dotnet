// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning;

/// <summary>One primary measure for choosing a plan and optional measures for reporting.</summary>
/// <remarks>Use the same set for every candidate. Only the primary measure affects the choice.</remarks>
public sealed class ValidationScores
{
    /// <summary>Copies the measures in report order, with the primary measure first.</summary>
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

        All = Array.AsReadOnly(scores);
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
}
