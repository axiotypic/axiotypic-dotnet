// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Plot;

public static partial class Plots
{
    /// <summary>Draws a value over two inputs as a surface in a box, from a grid of values.</summary>
    /// <remarks>
    /// The surface copies its inputs. A value that is not finite is missing, and leaves a hole in each cell beside it. Between grid
    /// positions the surface is approximate. Each cell is four flat triangles that meet at the mean of its corners.
    /// </remarks>
    /// <param name="x">At least two finite positions in increasing order, one for each column of <paramref name="values"/>.</param>
    /// <param name="y">At least two finite positions in increasing order, one for each row of <paramref name="values"/>.</param>
    /// <param name="values">The values. Row i and column j belong to the i-th y and the j-th x.</param>
    /// <exception cref="ArgumentNullException"><paramref name="x"/> or <paramref name="y"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The positions break these rules, or the tensor has another shape or too many values.
    /// </exception>
    public static SurfacePanel Surface(double[] x, double[] y, in ReadOnlyTensorSpan<double> values)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return SurfacePanel.Create(ContourGrid.Copy(x, y, values));
    }

    /// <summary>Samples a function of two inputs on a grid, and draws its values as a surface in a box.</summary>
    /// <remarks>
    /// <para>
    /// The positions are equally spaced and include both ends of each range. This calls the function once per position before
    /// returning, for each x at the first y, then at the second y and so on. Exceptions propagate. It keeps only the samples.
    /// </para>
    /// <para>
    /// A result that is not finite is missing, and leaves a hole in each cell beside it. Between grid positions the surface is
    /// approximate. More samples bring it closer.
    /// </para>
    /// </remarks>
    /// <param name="function">Takes x and y.</param>
    /// <param name="x">The first and the last x position.</param>
    /// <param name="y">The first and the last y position.</param>
    /// <param name="xCount">The number of x positions, at least two.</param>
    /// <param name="yCount">The number of y positions, at least two.</param>
    /// <exception cref="ArgumentNullException">The function is null.</exception>
    /// <exception cref="ArgumentException">A range does not have two different finite ends.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A count is below two or makes two positions round to the same double, or the grid has too many positions.
    /// </exception>
    public static SurfacePanel Surface(
        Func<double, double, double> function, Range<double> x, Range<double> y, int xCount, int yCount) =>
        SurfacePanel.Create(ContourGrid.Sample(function, x, y, xCount, yCount));
}
