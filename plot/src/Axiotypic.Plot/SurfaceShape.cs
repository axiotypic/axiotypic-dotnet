// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The values of a grid, placed in the box. It does not depend on the view.</summary>
internal sealed class SurfaceShape
{
    // A value can be so far outside the limits that no double holds its position. With this bound, the difference between two
    // positions and the mean of four are still finite.
    private const double Farthest = double.MaxValue / 16;

    private readonly double[] _u;
    private readonly double[] _v;
    private readonly double[] _w;

    private SurfaceShape(double[] u, double[] v, double[] w)
    {
        _u = u;
        _v = v;
        _w = w;
    }

    /// <summary>Gets the number of cells along x.</summary>
    public int Columns => _u.Length - 1;

    /// <summary>Gets the number of cells along y.</summary>
    public int Rows => _v.Length - 1;

    /// <summary>Gets whether x runs toward ½. It runs the other way on a reversed axis.</summary>
    public bool ColumnsIncrease => _u[^1] > _u[0];

    /// <summary>Gets whether y runs toward ½.</summary>
    public bool RowsIncrease => _v[^1] > _v[0];

    /// <summary>Makes the scale that places the values of an axis in the box.</summary>
    public static PlotScale Scale(PreparedDomain domain, ScaleKind kind, bool reversed) => reversed
        ? new(domain, BoxPoint.Limit, -BoxPoint.Limit, kind)
        : new(domain, -BoxPoint.Limit, BoxPoint.Limit, kind);

    /// <summary>Places every position of a grid. Each axis must be able to place its values, but its limits can leave some out.</summary>
    /// <param name="grid">The values.</param>
    /// <param name="x">The scale of x, from <see cref="Scale"/>.</param>
    /// <param name="y">The scale of y.</param>
    /// <param name="z">The scale of the values.</param>
    public static SurfaceShape Create(ContourGrid grid, PlotScale x, PlotScale y, PlotScale z)
    {
        return new(Place(grid.X, x), Place(grid.Y, y), Place(grid.Values, z));

        static double[] Place(Column<double> values, PlotScale scale)
        {
            var reader = NumberReader.Find<double>()!;
            var positions = new double[values.Values.Length];
            for (var i = 0; i < positions.Length; i++)
            {
                if (!values.IsValid(i))
                {
                    positions[i] = double.NaN;
                    continue;
                }

                var value = values.Values[i];
                var position = scale.TryToShare(reader.ToShort(value), out var share, out _)
                    ? scale.PositionAt(share)
                    : scale.ToPosition(reader.ToExact(value));
                positions[i] = Math.Clamp(position, -Farthest, Farthest);
            }

            return positions;
        }
    }

    /// <summary>Says whether the grid has a cell here with a value at each corner.</summary>
    public bool HasCell(int column, int row)
    {
        if (column < 0 || column >= Columns || row < 0 || row >= Rows)
        {
            return false;
        }

        var first = (row * _u.Length) + column;
        var second = first + _u.Length;
        return !double.IsNaN(_w[first]) && !double.IsNaN(_w[first + 1]) && !double.IsNaN(_w[second]) && !double.IsNaN(_w[second + 1]);
    }

    /// <summary>Returns a cell as it looks from one direction.</summary>
    public SurfaceCell GetCell(int column, int row, SurfaceView view)
    {
        return new([Corner(column, row), Corner(column + 1, row), Corner(column + 1, row + 1), Corner(column, row + 1)], view);

        BoxPoint Corner(int i, int j) => new(_u[i], _v[j], _w[(j * _u.Length) + i]);
    }
}
