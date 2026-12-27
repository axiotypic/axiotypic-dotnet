// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Modeling;

/// <summary>A quantity to estimate, defined by raw values and not by coefficients. It does not change after creation.</summary>
public sealed class Estimand
{
    private Estimand(string id, Profile first, Profile second, bool allowsExtrapolation)
        => (Id, First, Second, AllowsExtrapolation) = (id, first, second, allowsExtrapolation);

    /// <summary>Gets the name of the quantity. Names are compared by their exact characters.</summary>
    public string Id { get; }
    /// <summary>Gets the profile whose log odds count as positive.</summary>
    public Profile First { get; }
    /// <summary>Gets the profile whose log odds are subtracted.</summary>
    public Profile Second { get; }
    /// <summary>Gets whether a profile can have a number outside the range that its group has in a study.</summary>
    public bool AllowsExtrapolation { get; }

    /// <summary>Defines the log odds of the first profile minus the log odds of the second.</summary>
    /// <exception cref="ArgumentException">The name is blank, or the two profiles are the same.</exception>
    public static Estimand LogOddsRatio(string id, Profile first, Profile second)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return first.HasSameValues(second)
            ? throw new ArgumentException("The two profiles must differ.", nameof(second))
            : new Estimand(id, first, second, false);
    }

    /// <summary>Returns a copy that can use a number outside the range that its group has in a study.</summary>
    /// <remarks>
    /// The study must still contain the groups of both profiles, and its rows must be able to estimate the quantity. Decide
    /// this in the plan, before you see any results.
    /// </remarks>
    public Estimand AllowExtrapolation() => new(Id, First, Second, true);

    /// <summary>Describes the quantity, such as "B-A: (age = 12, group = B) minus (age = 12, group = A)".</summary>
    public override string ToString() => $"{Id}: ({First}) minus ({Second})";
}

/// <summary>A quantity written as weights on the coefficients of one study.</summary>
public sealed class BoundEstimand
{
    internal BoundEstimand(Estimand definition, Contrast contrast, ImmutableArray<ProfileSupport> support)
    {
        Definition = definition;
        Contrast = contrast;
        Support = support;
        foreach (var weight in contrast.RowSpan(0))
        {
            UnitPriorVariance += weight * weight;
        }
    }

    /// <summary>Gets the quantity as the plan defines it.</summary>
    public Estimand Definition { get; }
    /// <summary>Gets the one row of weights, which belongs to the schema of the study.</summary>
    public Contrast Contrast { get; }
    /// <summary>Gets the variance that the quantity has before any data, if each coefficient has an independent prior with
    /// variance one.</summary>
    /// <remarks>
    /// This is the sum of the squared weights. A center or a divisor that a formula learns from each study changes the
    /// weights. The same prior on the coefficients is then a different prior on the quantity, and this value shows by how
    /// much. It does not affect an estimate that uses no prior.
    /// </remarks>
    public double UnitPriorVariance { get; }
    /// <summary>Gets each number in the two profiles with the range that its group has in the study.</summary>
    public IReadOnlyList<ProfileSupport> Support { get; }
}

/// <summary>A number in a profile, and the range of the same column in the rows of its group.</summary>
public sealed class ProfileSupport
{
    internal ProfileSupport(Profile profile, string column, double value, double minimum, double maximum)
        => (Profile, Column, Value, Minimum, Maximum) = (profile, column, value, minimum, maximum);

    /// <summary>Gets the profile.</summary>
    public Profile Profile { get; }
    /// <summary>Gets the name of the numeric predictor.</summary>
    public string Column { get; }
    /// <summary>Gets the number in the profile.</summary>
    public double Value { get; }
    /// <summary>Gets the smallest number in the rows that have the categories of the profile.</summary>
    public double Minimum { get; }
    /// <summary>Gets the largest number in those rows.</summary>
    public double Maximum { get; }
    /// <summary>Gets whether the number is outside the range. A number equal to an end of the range is inside.</summary>
    public bool IsExtrapolated => Value < Minimum || Value > Maximum;
}
