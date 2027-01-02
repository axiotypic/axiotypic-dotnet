// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Plot;

public static partial class Mark
{
#pragma warning disable RS0026 // The types of the arguments separate these overloads, as in Mark.Violin.
    /// <summary>Draws lines along which a value over two inputs equals a level, from a grid of values.</summary>
    /// <remarks>
    /// <para>
    /// The layer copies its inputs. A value that is not finite is missing, and no line goes through a cell beside it. Between grid
    /// positions a line is approximate, because it follows straight lines between neighboring values. A finer grid brings it closer.
    /// </para>
    /// <para>
    /// A value equal to a level counts as above it. All levels share one style and one legend entry. The grid sets the automatic
    /// limits of both axes.
    /// </para>
    /// <para>
    /// A gap in each line has its level as a label. A label covers no other contour and no other label. If there is no room for one,
    /// the line has no gap, and the layout reports its level as <see cref="PlotDiagnosticCode.NotEnoughSpace"/>. A level of more than
    /// ten characters is rounded in the label. The table of the layer has the level itself.
    /// </para>
    /// </remarks>
    /// <param name="x">At least two finite positions in increasing order, one for each column of <paramref name="values"/>.</param>
    /// <param name="y">At least two finite positions in increasing order, one for each row of <paramref name="values"/>.</param>
    /// <param name="values">The values. Row i and column j belong to the i-th y and the j-th x.</param>
    /// <param name="levels">
    /// Finite levels in increasing order. Null chooses round levels between the lowest and the highest value.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="x"/> or <paramref name="y"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The positions or the levels break these rules, or the tensor has another shape or too many values.
    /// </exception>
    public static Layer Contours(double[] x, double[] y, in ReadOnlyTensorSpan<double> values, double[]? levels = null)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        var chosen = CopyLevels(levels);
        return new(new ContourData(ContourGrid.Copy(x, y, values), chosen));
    }

    /// <summary>Samples a function of two inputs on a grid, and draws lines along which its value equals a level.</summary>
    /// <remarks>
    /// <para>
    /// The positions are equally spaced and include both ends of each range. The layer calls the function once per position before
    /// returning, for each x at the first y, then at the second y and so on. Exceptions propagate. It keeps only the samples.
    /// </para>
    /// <para>
    /// A result that is not finite is missing, and no line goes through a cell beside it. Between grid positions a line is
    /// approximate. More samples bring it closer.
    /// </para>
    /// <para>
    /// A value equal to a level counts as above it. All levels share one style and one legend entry. The grid sets the automatic
    /// limits of both axes.
    /// </para>
    /// <para>
    /// A gap in each line has its level as a label. A label covers no other contour and no other label. If there is no room for one,
    /// the line has no gap, and the layout reports its level as <see cref="PlotDiagnosticCode.NotEnoughSpace"/>. A level of more than
    /// ten characters is rounded in the label. The table of the layer has the level itself.
    /// </para>
    /// </remarks>
    /// <param name="function">Takes x and y.</param>
    /// <param name="x">The first and the last x position.</param>
    /// <param name="y">The first and the last y position.</param>
    /// <param name="xCount">The number of x positions, at least two.</param>
    /// <param name="yCount">The number of y positions, at least two.</param>
    /// <param name="levels">
    /// Finite levels in increasing order. Null chooses round levels between the lowest and the highest value.
    /// </param>
    /// <exception cref="ArgumentNullException">The function is null.</exception>
    /// <exception cref="ArgumentException">
    /// A range does not have two different finite ends, or the levels are not finite or do not increase.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A count is below two or makes two positions round to the same double, or the grid has too many positions.
    /// </exception>
    public static Layer Contours(
        Func<double, double, double> function, Range<double> x, Range<double> y, int xCount, int yCount, double[]? levels = null)
    {
        // Check the levels first, so that a fault in them is found before the function runs.
        var chosen = CopyLevels(levels);
        return new(new ContourData(ContourGrid.Sample(function, x, y, xCount, yCount), chosen));
    }
#pragma warning restore RS0026

    private static Column<double>? CopyLevels(double[]? levels) => levels is null ? null : Column.Share(ContourLevels.Copy(levels));
}

/// <summary>A grid of values and the levels to draw.</summary>
/// <param name="Grid">The values.</param>
/// <param name="Levels">The caller's levels, or null for automatic ones. A column compares them by value.</param>
internal sealed record ContourData(ContourGrid Grid, Column<double>? Levels) : MarkData
{
    public override LayerKind LayerKind => LayerKind.Contours;

    public override bool SupportsStroke => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Contours(layer, this);
}
