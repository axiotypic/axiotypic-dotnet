// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>A profile and its share of the trials in a reference population.</summary>
public sealed class PopulationCell
{
    /// <summary>Describes one cell, in the units of the plan.</summary>
    /// <remarks>For an intercept-only model, pass <see cref="Modeling.Profile.Empty"/> as <paramref name="profile"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The trial count is negative or the group choice is unknown.</exception>
    public PopulationCell(Profile profile, int trials, PopulationGroup group = PopulationGroup.Fitted)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentOutOfRangeException.ThrowIfNegative(trials);
        if (!Enum.IsDefined(group))
        {
            throw new ArgumentOutOfRangeException(nameof(group));
        }

        Profile = profile;
        Trials = trials;
        Group = group;
    }

    /// <summary>Gets the predictor values.</summary>
    public Profile Profile { get; }

    /// <summary>Gets the number of trials in this cell of the population.</summary>
    public int Trials { get; }

    /// <summary>Gets how the prediction treats the group intercept.</summary>
    public PopulationGroup Group { get; }
}
