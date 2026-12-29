// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>A quantity to estimate, stated in terms of the inputs and not of the coefficients.</summary>
/// <remarks>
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

    /// <summary>
    /// Declares a log odds ratio: the log odds of success for <paramref name="first"/> minus those for
    /// <paramref name="second"/>.
    /// </summary>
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
    /// A study must still have rows for each category in the profiles, and its rows must still determine the estimand. The
    /// check reports each profile outside the range either way.
    /// </remarks>
    public Estimand AllowExtrapolation() => new(Id, First, Second, allowsExtrapolation: true);
}
