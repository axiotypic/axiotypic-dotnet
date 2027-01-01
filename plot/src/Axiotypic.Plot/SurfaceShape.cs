// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The values of a grid, placed in the box. It does not depend on the view.</summary>
internal sealed class SurfaceShape
{
    private readonly ContourGrid _grid;
    private readonly SurfaceBox _box;
    private readonly Placed[] _x;
    private readonly Placed[] _y;
    private readonly Placed[] _z;

    /// <summary>Places every position of a grid.</summary>
    /// <param name="grid">The values.</param>
    /// <param name="box">The axes. Each must be able to place its values, but its limits can leave some out.</param>
    public SurfaceShape(ContourGrid grid, SurfaceBox box)
    {
        _grid = grid;
        _box = box;
        _x = Place(grid.X, box.X);
        _y = Place(grid.Y, box.Y);
        _z = Place(grid.Values, box.Z);
    }

    /// <summary>Gets the number of cells along x.</summary>
    public int Columns => _x.Length - 1;

    /// <summary>Gets the number of cells along y.</summary>
    public int Rows => _y.Length - 1;

    /// <summary>Gets whether x runs toward ½. It runs the other way on a reversed axis.</summary>
    public bool ColumnsIncrease => Increases(_box.X);

    /// <summary>Gets whether y runs toward ½.</summary>
    public bool RowsIncrease => Increases(_box.Y);

    /// <summary>Says whether the grid has a cell here with a value at each corner.</summary>
    public bool HasCell(int column, int row)
    {
        return column >= 0 && column < Columns && row >= 0 && row < Rows
            && Corners(column, row).All(corner => _grid.Values.IsValid(ValueIndex(corner)));
    }

    /// <summary>Returns a cell as it looks from one direction, or null when it is beyond one of the limits.</summary>
    public SurfaceCell? GetCell(int column, int row, SurfaceView view)
    {
        var corners = Corners(column, row);
        int[] sides = [.. corners.Select(corner => _x[corner.Column].Side), .. corners.Select(corner => _y[corner.Row].Side),
            .. corners.Select(corner => _z[ValueIndex(corner)].Side)];
        if (sides.All(side => side == 0))
        {
            return new(Array.ConvertAll(corners, corner => new BoxPoint(
                _x[corner.Column].Position, _y[corner.Row].Position, _z[ValueIndex(corner)].Position)), view);
        }

        return sides.Chunk(SurfaceCell.Edges).Any(axis => axis[0] != 0 && axis.All(side => side == axis[0]))
            ? null
            : new(Array.ConvertAll(corners, corner => new ExactPoint(
                _box.X.ToCut(ExactNumber.FromDouble(_grid.X.Values[corner.Column])),
                _box.Y.ToCut(ExactNumber.FromDouble(_grid.Y.Values[corner.Row])),
                _box.Z.ToCut(ExactNumber.FromDouble(_grid.Values.Values[ValueIndex(corner)])))), _box, view);
    }

    private static (int Column, int Row)[] Corners(int column, int row) =>
        [(column, row), (column + 1, row), (column + 1, row + 1), (column, row + 1)];

    // The positions of a grid always increase, so only the axis can reverse them.
    private static bool Increases(PlotScale scale) => scale.PositionAt(1) > scale.PositionAt(0);

    private static Placed[] Place(Column<double> values, PlotScale scale)
    {
        var placed = new Placed[values.Values.Length];
        for (var i = 0; i < placed.Length; i++)
        {
            if (values.IsValid(i))
            {
                var side = scale.PlaceNumber(values.Values[i], out var position);
                placed[i] = new(position, side);
            }
        }

        return placed;
    }

    private int ValueIndex((int Column, int Row) corner) => (corner.Row * _x.Length) + corner.Column;

    /// <summary>A value on one axis.</summary>
    /// <param name="Position">Its position in the box. Only a value inside the limits has one.</param>
    /// <param name="Side">Zero inside the limits, -1 before the start and 1 after the end.</param>
    private readonly record struct Placed(double Position, int Side);
}
