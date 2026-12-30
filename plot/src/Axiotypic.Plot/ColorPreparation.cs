// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Finds the range of the numbers that give the points of a panel their colors.</summary>
/// <param name="panel">The key of the panel.</param>
/// <param name="axis">The title, and the limits if the caller fixed them. Colors never add a margin.</param>
/// <param name="middle">The value with the neutral color, or null for a scale from low to high.</param>
/// <param name="faults">Receives each problem with the values or the limits.</param>
internal sealed class ColorPreparation(
    string panel, Axis axis, ExactNumber? middle, ImmutableArray<PlotDiagnostic>.Builder faults)
{
    /// <summary>The name of the channel in a diagnostic and of the column in a table.</summary>
    public const string Channel = "color";

    // The limits, their type checks and their ticks follow a linear axis.
    private readonly ScalePreparation _scale = new(Channel, axis.WithMargin(0), panel, faults);

    /// <summary>Uses the range of all the panels together for each of them. They must have the same middle.</summary>
    public static void Share(ImmutableArray<ColorPreparation> group) => ScalePreparation.Share([.. group.Select(color => color._scale)]);

    public void CheckLimits() => _scale.CheckLimits();

    /// <summary>Takes the numbers of one layer into the range.</summary>
    /// <param name="layer">The key of the layer.</param>
    /// <param name="values">The numbers, one for each row of the layer.</param>
    /// <param name="runs">The rows with a position. The others are not drawn, so they do not count for the range.</param>
    public PreparedColumn Bind(string layer, RowValues values, ImmutableArray<RowRun> runs)
    {
        var column = values.Bind(layer, runs, _scale, out var any);
        if (any && middle is { } value)
        {
            // A range that leaves out the middle would not show which side the values are on.
            _scale.Include(value);
        }

        return column;
    }

    /// <summary>Returns the scale, or null when there are neither numbers nor fixed limits. It never makes up a range.</summary>
    public PreparedColorScale? Finish()
    {
        var scale = _scale.Finish();
        return scale.Domain is { } limits ? new(limits, middle, scale.Title) : null;
    }
}

/// <summary>Gives each number the level of its color. The points and the color bar both use this.</summary>
internal sealed class PreparedColorScale
{
    private readonly PlotScale _limits;
    private readonly PlotScale _levels;

    /// <param name="limits">The smallest and the largest number that the color bar shows.</param>
    /// <param name="middle">The value with the neutral color, or null for a scale from low to high.</param>
    /// <param name="title">The title of the color bar, or null.</param>
    public PreparedColorScale(PreparedDomain limits, ExactNumber? middle, string? title)
    {
        Limits = limits;
        Middle = middle;
        Title = title;
        _limits = new(limits, 0, 1);

        // Both sides of the middle change color at the rate of the longer side, so equal distances from it look equally strong.
        var span = limits;
        if (middle is { } value)
        {
            var (below, above) = (value - limits.Start, limits.End - value);
            var reach = below.CompareTo(above) > 0 ? below : above;
            span = new(value - reach, value + reach);
        }

        // Counting from the middle level rounds the two sides alike.
        _levels = new(span, -ColorLevels.Middle, ColorLevels.Middle);
        LowestLevel = LevelAt(_levels.ToPosition(limits.Start));
        HighestLevel = LevelAt(_levels.ToPosition(limits.End));
    }

    public PreparedDomain Limits { get; }

    public ExactNumber? Middle { get; }

    public string? Title { get; }

    /// <summary>Gets the level of the lower limit. It is above zero when the other side of the middle is longer.</summary>
    public int LowestLevel { get; }

    /// <summary>Gets the level of the upper limit.</summary>
    public int HighestLevel { get; }

    /// <summary>Finds the level of a row, or null when its number is missing.</summary>
    /// <param name="column">The numbers.</param>
    /// <param name="row">The row.</param>
    /// <param name="side">
    /// Zero for a number within the limits, -1 for one below and 1 for one above. A number outside takes the level of the nearer
    /// limit.
    /// </param>
    public int? LevelOf(PreparedColumn column, int row, out int side)
    {
        side = 0;
        if (!column.IsPresent(row))
        {
            return null;
        }

        side = _limits.Place(column, row, out _);
        if (side != 0)
        {
            return side < 0 ? LowestLevel : HighestLevel;
        }

        _ = _levels.Place(column, row, out var position);
        return LevelAt(position);
    }

    private static int LevelAt(double position) => ColorLevels.Middle + (int)Math.Round(position, MidpointRounding.AwayFromZero);
}
