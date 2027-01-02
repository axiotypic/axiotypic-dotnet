// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Where the ticks of one axis are on the page. No two of them are in the same place.</summary>
/// <param name="Major">The positions of the labeled ticks.</param>
/// <param name="Minor">The positions of the minor ticks that no major tick covers.</param>
internal readonly record struct AxisMarks(ImmutableArray<double> Major, ImmutableArray<double> Minor)
{
    // A value such as 3 * 0.1 or 0.3f misses a major tick at 0.3 by a rounding error. An SVG file has three decimals, so positions
    // less than 0.001 apart can be equal there. Ten times that is still only a hundredth of the width of a line.
    private const double SamePlace = 0.01;

    /// <summary>Places the ticks after layout has settled the axis.</summary>
    /// <param name="prepared">The scale with its minor ticks.</param>
    /// <param name="scale">The same scale on the page, or null when it has no limits and so no ticks.</param>
    /// <param name="ticks">The major ticks that layout chose or kept, in increasing order.</param>
    public static AxisMarks Create(PreparedScale prepared, PlotScale? scale, ImmutableArray<Tick> ticks)
    {
        if (scale is null)
        {
            return new([], []);
        }

        var major = ImmutableArray.CreateRange(ticks, tick => scale.PositionAt(tick.Fraction));
        var minor = ImmutableArray.CreateBuilder<double>();
        var next = 0;
        foreach (var tick in prepared.MinorTicks)
        {
            while (next < ticks.Length && ticks[next].Fraction < tick.Fraction)
            {
                next++;
            }

            // Both lists increase, so only the major tick on each side and the last minor tick can be in the same place.
            var position = scale.PositionAt(tick.Fraction);
            var covered = (next > 0 && IsSame(major[next - 1]))
                || (next < major.Length && IsSame(major[next]))
                || (minor.Count > 0 && IsSame(minor[^1]));
            if (!covered)
            {
                minor.Add(position);
            }

            bool IsSame(double other) => Math.Abs(position - other) < SamePlace;
        }

        return new(major, minor.DrainToImmutable());
    }

    /// <summary>Lists the positions at which a panel draws a line across the plot area.</summary>
    public ImmutableArray<double> GridLines(PreparedScale prepared) =>
        [.. prepared.GridLines ? Major : [], .. prepared.MinorGridLines ? Minor : []];
}
