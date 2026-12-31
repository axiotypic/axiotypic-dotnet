// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>A group of people in a fit, and the normal curve of their ability.</summary>
public sealed class AbilityGroup
{
    internal AbilityGroup(string name, int personCount, double mean, double standardDeviation)
    {
        Name = name;
        PersonCount = personCount;
        Mean = mean;
        StandardDeviation = standardDeviation;
    }

    /// <summary>Gets the name of the group.</summary>
    public string Name { get; }

    /// <summary>Gets the number of people in the group who answered at least one item that has values.</summary>
    public int PersonCount { get; }

    /// <summary>Gets the mean ability, on a scale where the mean over everyone in the fit is 0.</summary>
    public double Mean { get; }

    /// <summary>Gets the standard deviation of ability, on a scale where it is 1 over everyone in the fit.</summary>
    public double StandardDeviation { get; }

    /// <summary>Writes the name, the number of people and the curve to two decimals in the invariant culture.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Name}: {PersonCount} people, with a mean of {Mean:F2} and a standard deviation of {StandardDeviation:F2}");
}
