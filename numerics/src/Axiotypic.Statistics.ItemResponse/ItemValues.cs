// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The values of the items during a fit. The log odds of a yes are <c>slope * ability + intercept</c>.</summary>
/// <remarks>In a Rasch fit every slope is the same.</remarks>
internal sealed record ItemValues(double[] Slopes, double[] Intercepts)
{
    internal int Count => Slopes.Length;

    internal double LargestSlope
    {
        get
        {
            var largest = 0.0;
            foreach (var slope in Slopes)
            {
                largest = Math.Max(largest, Math.Abs(slope));
            }

            return largest;
        }
    }

    /// <summary>Copies the values, and gives one item the values of another.</summary>
    internal ItemValues Copy(int from, int to)
    {
        var (slopes, intercepts) = ((double[])Slopes.Clone(), (double[])Intercepts.Clone());
        (slopes[to], intercepts[to]) = (slopes[from], intercepts[from]);
        return new(slopes, intercepts);
    }

    /// <summary>Copies the values without those of one item.</summary>
    internal ItemValues Without(int item) => new(
        [.. Slopes[..item], .. Slopes[(item + 1)..]], [.. Intercepts[..item], .. Intercepts[(item + 1)..]]);
}
