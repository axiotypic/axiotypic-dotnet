// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>The numbers that give the points or cells of a layer their colors, at the rows of its positions.</summary>
/// <param name="Values">The numbers. A row in a run can have none.</param>
internal sealed record PointColors(PreparedColumn Values)
{
    /// <summary>Gets the scale, or null when no number gives it limits. All the numbers are then missing.</summary>
    public PreparedColorScale? Scale { get; private init; }

    /// <summary>Gets how many points or cells have no number.</summary>
    public int Missing { get; private init; }

    /// <summary>Gets how many numbers are below the limits.</summary>
    public int Below { get; private init; }

    /// <summary>Gets how many numbers are above the limits.</summary>
    public int Above { get; private init; }

    /// <summary>Applies the final scale, which the panels of a grid can share, and counts the numbers that it cannot place.</summary>
    /// <param name="scale">The scale.</param>
    /// <param name="runs">The rows with a position. They count even if the limits of an axis hide them.</param>
    /// <param name="cancellation">Stops the count.</param>
    public PointColors Apply(PreparedColorScale? scale, ImmutableArray<RowRun> runs, PreparationCancellation cancellation)
    {
        var (missing, below, above) = (0, 0, 0);
        foreach (var run in runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                cancellation.Check();
                var side = 0;
                if (scale?.LevelOf(Values, row, out side) is null)
                {
                    missing++;
                }

                below += side < 0 ? 1 : 0;
                above += side > 0 ? 1 : 0;
            }
        }

        return this with { Scale = scale, Missing = missing, Below = below, Above = above };
    }

    /// <summary>Gets the level of a row, or null when its number is missing.</summary>
    public int? LevelOf(int row) => Scale?.LevelOf(Values, row, out _);
}

/// <summary>What a color bar shows. A panel has one if a layer takes colors from numbers, and the panels of a grid can share it.</summary>
/// <param name="Ticks">The limits and the title, as for an axis. Without limits there is no bar, only a key for missing values.</param>
/// <param name="Scale">The colors, or null without limits.</param>
/// <param name="Middle">The middle value, or null for a scale from low to high.</param>
/// <param name="MissingLabel">The text for the key of missing values.</param>
internal sealed record PreparedColorBar(PreparedScale Ticks, PreparedColorScale? Scale, ColorMiddle? Middle, string MissingLabel)
{
    /// <summary>Gets the middle value for a reader, or null for a scale from low to high.</summary>
    public string? MiddleText => Scale is { } scale ? Middle?.Describe(scale.Limits).Middle : Middle?.Describe();

    /// <summary>Gets the limits for a reader, such as "1.2 to 3", or null if there are none.</summary>
    public string? LimitsText => Scale is { } scale ? Middle?.Describe(scale.Limits).Limits ?? scale.Limits.Describe() : null;

    /// <summary>Gets whether there is nothing to draw, because no point with color values has a position and there are no cells.</summary>
    public bool IsEmpty => Scale is null && !HasMissing;

    /// <summary>Gets the first layer with a point that has no number, whose marker is the sample in the key. It is null if there is none.</summary>
    public PreparedLayer? Missing { get; private init; }

    /// <summary>Gets whether a cell of a heat map has no number. The key then has the pattern of such a cell.</summary>
    public bool HasMissingCells { get; private init; }

    /// <summary>Gets whether there is a key for missing values.</summary>
    public bool HasMissing => Missing is not null || HasMissingCells;

    /// <summary>Gets whether a number is below the limits. The bar then ends in a point.</summary>
    public bool HasBelow { get; private init; }

    /// <summary>Gets whether a number is above the limits.</summary>
    public bool HasAbove { get; private init; }

    /// <summary>Returns the bar for these layers as well.</summary>
    public PreparedColorBar Add(IEnumerable<PreparedLayer> layers)
    {
        var bar = this;
        foreach (var layer in layers)
        {
            if (layer.Colors is { } colors)
            {
                bar = bar with
                {
                    Missing = bar.Missing ?? (colors.Missing > 0 && layer.Kind != MarkKind.HeatMap ? layer : null),
                    HasMissingCells = bar.HasMissingCells || (colors.Missing > 0 && layer.Kind == MarkKind.HeatMap),
                    HasBelow = bar.HasBelow || colors.Below > 0,
                    HasAbove = bar.HasAbove || colors.Above > 0,
                };
            }
        }

        return bar;
    }
}
