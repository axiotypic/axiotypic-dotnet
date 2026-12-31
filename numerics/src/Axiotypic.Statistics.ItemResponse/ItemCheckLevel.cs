// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The people in one range of ability who answered an item, with how many of them said yes.</summary>
/// <remarks>
/// Nobody's ability is known exactly. Each person therefore counts in part in each range, with the chance that their
/// ability lies there, given all their answers. For the item that is checked, this uses the curve that describes the answers
/// best. The curve of the model would make the two shares look more alike than they are.
/// </remarks>
public sealed class ItemCheckLevel
{
    internal ItemCheckLevel(double lower, double upper, double personCount, double yesShare, double modelShare)
    {
        Lower = lower;
        Upper = upper;
        PersonCount = personCount;
        YesShare = yesShare;
        ModelShare = modelShare;
    }

    /// <summary>Gets the lower end of the range, which is negative infinity for the first one.</summary>
    public double Lower { get; }

    /// <summary>Gets the upper end of the range, which is positive infinity for the last one.</summary>
    public double Upper { get; }

    /// <summary>
    /// Gets the expected number of people in the range, which is rarely a whole number. It is NaN, like the two shares, if
    /// <see cref="ItemCheck.Gap"/> is NaN.
    /// </summary>
    public double PersonCount { get; }

    /// <summary>
    /// Gets the share of them who said yes, from 0 to 1. It is NaN if <see cref="PersonCount"/> is 0.
    /// </summary>
    public double YesShare { get; }

    /// <summary>Gets the share that the model expects. It is NaN if <see cref="PersonCount"/> is 0.</summary>
    public double ModelShare { get; }

    /// <summary>Writes the range, the people and the two shares in the invariant culture.</summary>
    public override string ToString()
    {
        var culture = CultureInfo.InvariantCulture;
        var range = double.IsInfinity(Lower) ? string.Create(culture, $"below {Upper:0.#}")
            : double.IsInfinity(Upper) ? string.Create(culture, $"above {Lower:0.#}")
            : string.Create(culture, $"{Lower:0.#} to {Upper:0.#}");
        return double.IsNaN(PersonCount) ? $"{range}: the answers cannot tell" : string.Create(culture,
            $"{range}: {PersonCount:F0} people, {YesShare:F2} said yes, and the model expects {ModelShare:F2}");
    }
}
