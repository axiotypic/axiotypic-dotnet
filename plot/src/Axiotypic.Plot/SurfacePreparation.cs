// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Axiotypic.Plot;

/// <summary>Checks a surface and works out the limits of its axes.</summary>
internal static class SurfacePreparation
{
    /// <summary>Returns the prepared surface, or null after reporting the problems of all three axes.</summary>
    public static PreparedSurface? Prepare(SurfacePanel panel, ImmutableArray<PlotDiagnostic>.Builder faults, PreparationCancellation cancellation)
    {
        var count = faults.Count;
        var grid = panel.Grid;
        var none = ExactNumber.FromInteger(0);
        var x = Read("x", panel.X, grid.X, none, areRows: false);
        var y = Read("y", panel.Y, grid.Y, none, areRows: false);
        var z = Read("z", panel.Z, grid.Values, ScalePreparation.UsualMargin, areRows: true);

        // A margin needs a limit that the axis can place.
        return faults.Count > count
            ? null
            : new(
                grid, x.Finish(), y.Finish(), z.Finish(), panel.Turn, panel.Elevation,
                panel.Color is { } color ? (color.R, color.G, color.B) : null,
                !HasCell(grid, cancellation));

        ScalePreparation Read(string name, Axis? axis, Column<double> values, ExactNumber margin, bool areRows)
        {
            var scale = new ScalePreparation(name, axis, null, faults, cancellation) { DefaultMargin = margin };
            if (scale.RequireSurfaceAxis())
            {
                scale.CheckLimits();
                scale.AddPositions(values, areRows);
            }

            return scale;
        }
    }

    private static bool HasCell(ContourGrid grid, PreparationCancellation cancellation)
    {
        var columns = grid.X.Values.Length;
        for (var i = columns; i < grid.Values.Values.Length; i++)
        {
            cancellation.Check();
            if (i % columns > 0 && grid.Values.IsValid(i) && grid.Values.IsValid(i - 1)
                && grid.Values.IsValid(i - columns) && grid.Values.IsValid(i - columns - 1))
            {
                return true;
            }
        }

        return false;
    }
}

internal sealed partial class ScalePreparation
{
    /// <summary>Reports an axis that a surface cannot use, and says whether preparation can go on.</summary>
    /// <remarks>The axis must be linear, logarithmic or square-root. It must have no minor ticks, because a surface does not draw them.</remarks>
    public bool RequireSurfaceAxis()
    {
        if (IsCategorical || _kind == ScaleKind.Utc)
        {
            Report(
                PlotDiagnosticCode.AxisTypeMismatch,
                $"{Subject} is a {AxisKind} axis. Use a linear, logarithmic or square-root axis, because the inputs and the values are numbers.");
            return false;
        }

        if (MinorTicks is not null)
        {
            Report(PlotDiagnosticCode.AxisTypeMismatch, $"{Subject} cannot use minor ticks. Remove them.");
            return false;
        }

        return true;
    }

    /// <summary>Takes the positions or the values of a grid into the limits, and reports each one that the axis cannot place.</summary>
    /// <param name="values">The numbers. A missing one does not count.</param>
    /// <param name="areRows">Whether each number has a row of its own in the table.</param>
    public void AddPositions(Column<double> values, bool areRows)
    {
        double? smallest = null, largest = null;
        for (var i = 0; i < values.Values.Length; i++)
        {
            cancellation.Check();
            if (!values.IsValid(i))
            {
                continue;
            }

            var value = values.Values[i];
            if (_kind is ScaleKind.Log10 or ScaleKind.SquareRoot && value <= 0)
            {
                CheckValue(ExactNumber.FromDouble(value), row: areRows ? i : null);
            }

            smallest = value < smallest ? value : smallest ?? value;
            largest = value > largest ? value : largest ?? value;
        }

        if (smallest is { } first && largest is { } last)
        {
            Include(ExactNumber.FromDouble(first), fromDouble: true);
            Include(ExactNumber.FromDouble(last), fromDouble: true);
            _hasOnlyIntegers = false;
        }
    }
}

/// <summary>A checked surface, with everything that a reader needs to draw it.</summary>
/// <param name="Grid">The values.</param>
/// <param name="X">The scale of the first input.</param>
/// <param name="Y">The scale of the second input.</param>
/// <param name="Z">The scale of the values. It has no limits if every value is missing and the caller set none.</param>
/// <param name="Turn">How far the box turns, in degrees.</param>
/// <param name="Elevation">The height of the eye, in degrees.</param>
/// <param name="Color">The caller's color, or null for the default.</param>
/// <param name="IsEmpty">Whether no cell has a value at each of its corners.</param>
internal sealed record PreparedSurface(
    ContourGrid Grid, PreparedScale X, PreparedScale Y, PreparedScale Z, double Turn, double Elevation,
    (byte R, byte G, byte B)? Color, bool IsEmpty)
{
    private readonly Lazy<PreparedTable> _table = new(() => CreateTable(Grid));

    /// <summary>Gets the table, which has a row for each position. It can be far larger than the grid, so only a reader of it needs it.</summary>
    public PreparedTable Table => _table.Value;

    /// <summary>Names a grid position for a reader, with the titles of the axes, such as "Slope 0.5 and Intercept 0".</summary>
    public string Describe(int index)
    {
        var (row, column) = Math.DivRem(index, Grid.X.Values.Length);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Label(X, "x")} {Grid.X.Values[column]:R} and {Label(Y, "y")} {Grid.Y.Values[row]:R}");

        static string Label(PreparedScale scale, string channel) => string.IsNullOrWhiteSpace(scale.Title) ? channel : scale.Title;
    }

    private static PreparedTable CreateTable(ContourGrid grid)
    {
        var (across, up) = (grid.X.Values, grid.Y.Values);
        var (x, y) = (new double[grid.Values.Values.Length], new double[grid.Values.Values.Length]);
        for (var row = 0; row < up.Length; row++)
        {
            across.CopyTo(x, row * across.Length);
            y.AsSpan(row * across.Length, across.Length).Fill(up[row]);
        }

        return new([Column("x", x), Column("y", y), new PreparedColumn<double>("z", grid.Values)]) { OmittedRows = grid.FindMissing() };

        static PreparedColumn Column(string name, double[] values) =>
            new PreparedColumn<double>(name, Plot.Column.Share(ImmutableCollectionsMarshal.AsImmutableArray(values)));
    }
}

/// <summary>The rows are the positions of a grid.</summary>
internal sealed record SurfaceSource : SourceMap;
