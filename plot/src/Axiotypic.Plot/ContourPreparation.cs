// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

internal sealed partial class PanelPreparation
{
    public PreparedLayer Contours(Layer layer, ContourData data)
    {
        // The whole grid fixes the limits, so they do not change with the levels or with a missing value.
        var grid = data.Grid;
        var x = _x.BindContinuous(layer.Key!, grid.X, [new(0, grid.X.Values.Length)], static _ => null);
        var y = _y.BindContinuous(layer.Key!, grid.Y, [new(0, grid.Y.Values.Length)], static _ => null);
        var levels = data.Levels?.Values ?? ContourLevels.Choose(grid);
        var lines = ContourLines.Trace(grid, levels, cancellation);
        return new(
            layer.Key!,
            MarkKind.Line,
            layer.Title,
            [Place("x", lines.X, lines.ExactX), Place("y", lines.Y, lines.ExactY)],
            [.. lines.Lines.Select(line => line.Points)],
            new ContourSource(grid, levels, lines.Lines, [x, y]),
            lines.CreateTable(grid, cancellation));

        static PreparedColumn Place(string name, ImmutableArray<double> rounded, ImmutableArray<ExactNumber>? exact) =>
            exact is { } values ? new FractionColumn(name, values) : new PreparedColumn<double>(name, Column.Share(rounded));
    }
}

/// <summary>The rows are points on lines of equal value, which are calculated. There are no input rows.</summary>
/// <param name="Grid">The values that the lines come from.</param>
/// <param name="Levels">Every level, including those without a line.</param>
/// <param name="Lines">The level and the rows of each line.</param>
/// <param name="Positions">The x and y positions of the grid, which set the limits of the axes.</param>
internal sealed record ContourSource(
    ContourGrid Grid, ImmutableArray<double> Levels, ImmutableArray<ContourLine> Lines, ImmutableArray<PreparedColumn> Positions) : SourceMap;
