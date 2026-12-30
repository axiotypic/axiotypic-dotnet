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

    private ExactNumber? MiddleValue => middle;

    /// <summary>Uses the range of all the panels together for each of them, and reports settings that one color bar cannot show.</summary>
    public static void Share(ImmutableArray<ColorPreparation> group)
    {
        // Two middles would give one number two colors, and so would a scale from low to high beside one with a middle.
        var first = group[0];
        foreach (var other in group.Where(color => color.MiddleValue != first.MiddleValue))
        {
            other._scale.Conflict(first._scale, PlotDiagnosticCode.InvalidData, "the same middle value");
        }

        // A panel with limits of its own has checked them already.
        ImmutableArray<ColorPreparation> inheriting = [.. group.Where(color => color._scale.FixedLimits is null)];
        ScalePreparation.Share([.. group.Select(color => color._scale)]);
        foreach (var color in inheriting)
        {
            color.CheckMiddle();
        }
    }

    public void CheckLimits()
    {
        _scale.CheckLimits();
        CheckMiddle();
    }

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

    // With the middle outside the limits, the numbers inside can all get one color. A middle on a limit leaves out only one side.
    private void CheckMiddle()
    {
        if (middle is { } value && _scale.FixedLimits is { } limits
            && (value.CompareTo(limits.Start) < 0 || value.CompareTo(limits.End) > 0))
        {
            faults.Add(new(
                PlotDiagnosticCode.InvalidData,
                $"The limits {limits.Describe()} of the color scale of panel '{panel}' leave out its middle value {value}.",
                panel,
                channel: Channel));
        }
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

    // The side above the middle. A number below it has a negative share.
    private readonly PlotScale _side;
    private readonly ExactNumber _center;
    private readonly ExactNumber _reach;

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
        _center = middle ?? ((limits.Start + limits.End) / ExactNumber.FromInteger(2));
        var (below, above) = (_center - limits.Start, limits.End - _center);
        _reach = below.CompareTo(above) > 0 ? below : above;
        _side = new(new(_center, _center + _reach), 0, 1);
        LowestLevel = LevelAt(limits.Start.ToShare(_center, _reach));
        HighestLevel = LevelAt(limits.End.ToShare(_center, _reach));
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

        return LevelAt(_side.TryToShare(column.ReadShort(row), out var share, out _)
            ? share
            : column.ReadExact(row).ToShare(_center, _reach));
    }

    // The share is the distance from the middle, rounded once and then given its sign. Two numbers equally far from the middle
    // therefore always get levels equally far from the middle level. A share measured from the lower limit would not do that.
    private static int LevelAt(double share) =>
        ColorLevels.Middle + (int)Math.Round(share * ColorLevels.Middle, MidpointRounding.AwayFromZero);
}
