// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The quantity a study aims to estimate, defined by two profiles of predictor values.</summary>
/// <remarks>
/// <para>
/// For a success probability p, the odds are p / (1 − p). If one profile has probability
/// 0.75 and the other 0.5, their odds are 3 and 1. The log odds ratio in that order is
/// ln(3 / 1), about 1.10. Reversing the profiles changes the sign. A value of zero means
/// equal odds.
/// </para>
/// Each study resolves the same estimand through its own design, with <see cref="BoundAnalysis.Resolve"/>. The result is
/// therefore the same quantity even if the studies code their columns differently. An estimand never changes.
/// </remarks>
public sealed class Estimand
{
    private Estimand(string id, Profile first, Profile second, bool allowsExtrapolation) =>
        (Id, First, Second, AllowsExtrapolation) = (id, first, second, allowsExtrapolation);

    /// <summary>Gets the name of the estimand in its plan.</summary>
    public string Id { get; }

    /// <summary>Gets the profile whose log odds come first.</summary>
    public Profile First { get; }

    /// <summary>Gets the profile whose log odds are subtracted.</summary>
    public Profile Second { get; }

    /// <summary>Gets whether a profile can lie outside the values that a study observed. The default is false.</summary>
    public bool AllowsExtrapolation { get; }

    /// <summary>Defines the log odds ratio for the first profile relative to the second.</summary>
    /// <param name="id">The name of the estimand, which must be the only one with that name in its plan.</param>
    /// <param name="first">A value for each input of the formula.</param>
    /// <param name="second">A value for each input of the formula. At least one differs from <paramref name="first"/>.</param>
    /// <exception cref="ArgumentException">The name is blank or is not valid text.</exception>
    public static Estimand LogOddsRatio(string id, Profile first, Profile second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return new Estimand(PlanText.Require(id, nameof(id)), first, second, allowsExtrapolation: false);
    }

    /// <summary>Copies the estimand and lets its profiles lie outside the values that a study observed.</summary>
    /// <remarks>
    /// Each required category level must still occur in a row with trials, and the design must
    /// still determine the contrast. An out-of-range profile then produces a note during binding.
    /// </remarks>
    public Estimand AllowExtrapolation() => new(Id, First, Second, allowsExtrapolation: true);

    /// <summary>Lists each level that either profile needs and no row with trials supplies.</summary>
    internal IEnumerable<int> MissingLevels(PlanCategory category, HashSet<int> observed)
    {
        var first = category.LevelOf(First.Find(category.Name)!);
        var second = category.LevelOf(Second.Find(category.Name)!);
        if (!observed.Contains(first))
        {
            yield return first;
        }

        if (second != first && !observed.Contains(second))
        {
            yield return second;
        }
    }
}
