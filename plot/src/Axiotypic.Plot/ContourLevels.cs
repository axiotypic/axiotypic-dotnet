// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Checks the levels of the caller, or chooses some.</summary>
internal static class ContourLevels
{
    // This gives from four to eight levels, unless the values are so close together that doubles cannot separate the levels.
    private const int MaxIntervals = 8;

    /// <summary>Copies levels. There can be none.</summary>
    /// <exception cref="ArgumentException">A level is not finite, or the levels do not increase.</exception>
    public static ImmutableArray<double> Copy(ReadOnlySpan<double> levels)
    {
        for (var i = 0; i < levels.Length; i++)
        {
            if (!double.IsFinite(levels[i]) || (i > 0 && levels[i] <= levels[i - 1]))
            {
                throw new ArgumentException($"Give finite levels in strictly increasing order. Check level {i}.", nameof(levels));
            }
        }

        return [.. levels];
    }

    /// <summary>Chooses round levels between the lowest and the highest value, as for the ticks of a linear axis.</summary>
    /// <remarks>
    /// It leaves out the lowest and the highest value themselves, where there is no line to draw or only part of one. Equal values
    /// and missing ones give no levels.
    /// </remarks>
    public static ImmutableArray<double> Choose(ContourGrid grid)
    {
        if (grid.Lowest is not { } lowest || grid.Highest is not { } highest)
        {
            return [];
        }

        var (low, high) = (grid.Values.Values[lowest], grid.Values.Values[highest]);
        if (low == high)
        {
            return [];
        }

        // Rounding can move a level onto its neighbor or onto one of the two values.
        var ticks = Ticks.Choose(new(ExactNumber.FromDouble(low), ExactNumber.FromDouble(high)), MaxIntervals);
        return [.. ticks.Select(tick => tick.Value.ToDouble()).Where(level => level > low && level < high).Distinct()];
    }
}
