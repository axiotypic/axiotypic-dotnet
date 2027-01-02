// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Copies the arrays and draws a colored cell for each pair of a column and a row.</summary>
    /// <inheritdoc cref="HeatMap{TX, TY, T}(Column{TX}, Column{TY}, Column{T})" path="/remarks"/>
    /// <typeparam name="TX">The type of the column labels.</typeparam>
    /// <typeparam name="TY">The type of the row labels.</typeparam>
    /// <typeparam name="T">The type of the numbers.</typeparam>
    /// <param name="x">The label of the column of each cell.</param>
    /// <param name="y">The label of the row of each cell.</param>
    /// <param name="values">The number of each cell.</param>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer HeatMap<TX, TY, T>(TX[] x, TY[] y, T[] values)
        where TX : notnull
        where TY : notnull
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        ArgumentNullException.ThrowIfNull(values);
        return HeatMap(Column.Copy(x), Column.Copy(y), Column.Copy(values));
    }

    /// <summary>Draws a colored cell for each pair of a column and a row.</summary>
    /// <remarks>
    /// <para>
    /// Both axes show categories, in declared order or in the order of their first appearance, even if the labels are numbers. The
    /// first row is at the top, as in a printed table. <see cref="Axis.Reverse"/> puts it at the bottom.
    /// </para>
    /// <para>
    /// The <see cref="ColorScale"/> of the panel turns the numbers into colors, and a color bar shows what they mean. The layer is no
    /// series, so it takes no series color and has no legend entry, even with a title. <see cref="Layer.WithCellLabels"/> writes the
    /// number in each cell.
    /// </para>
    /// <para>
    /// A cell without a number has diagonal lines on the color of the page, and the color bar has a key for it. This is so for a pair
    /// that the data leaves out, and for each pair with a declared category that no row uses. A row without a label for its column
    /// or its row belongs to no cell, so it is left out. Preparation reports <see cref="PlotDiagnosticCode.InvalidData"/> for two
    /// rows with the same cell, for an infinite number and for more than 1,048,576 cells.
    /// </para>
    /// <para>
    /// The table of the layer has a row for each cell, with the columns <c>x</c>, <c>y</c> and <c>value</c>.
    /// </para>
    /// </remarks>
    /// <typeparam name="TX">The type of the column labels.</typeparam>
    /// <typeparam name="TY">The type of the row labels.</typeparam>
    /// <typeparam name="T">The type of the numbers.</typeparam>
    /// <param name="x">The label of the column of each cell.</param>
    /// <param name="y">The label of the row of each cell.</param>
    /// <param name="values">The number of each cell. The name of this column is the default title of the color bar.</param>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer HeatMap<TX, TY, T>(Column<TX> x, Column<TY> y, Column<T> values)
        where TX : notnull
        where TY : notnull
        where T : notnull
    {
        CheckPair(x, y);
        ArgumentNullException.ThrowIfNull(values);
        CheckLength(x.Values.Length, values.Values.Length, nameof(values));
        return new(new HeatMapData<TX, TY, T>(x, y, values, IsMatrix: false));
    }

    /// <summary>Copies a matrix and draws a colored cell for each of its numbers.</summary>
    /// <inheritdoc cref="HeatMap{TX, TY, T}(Column{TX}, Column{TY}, Column{T})" path="/remarks"/>
    /// <typeparam name="TX">The type of the column labels.</typeparam>
    /// <typeparam name="TY">The type of the row labels.</typeparam>
    /// <typeparam name="T">The type of the numbers.</typeparam>
    /// <param name="x">A different label for each column of <paramref name="values"/>.</param>
    /// <param name="y">A different label for each row of <paramref name="values"/>.</param>
    /// <param name="values">
    /// The numbers. Row i and column j belong to the i-th y and the j-th x. The matrix can skip storage, as a slice does.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="x"/> or <paramref name="y"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// A label is missing, or the tensor has another shape or more than 1,048,576 numbers.
    /// </exception>
    public static Layer HeatMap<TX, TY, T>(TX[] x, TY[] y, in ReadOnlyTensorSpan<T> values)
        where TX : notnull
        where TY : notnull
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        if (values.Rank != 2)
        {
            throw new ArgumentException(
                $"The tensor has {values.Rank} dimensions. Give it a row for each y and a column for each x.", nameof(values));
        }

        var (rows, columns) = (values.Lengths[0], values.Lengths[1]);
        if (rows != y.Length || columns != x.Length)
        {
            throw new ArgumentException(
                $"The tensor has {rows} rows and {columns} columns. It needs a row for each of the {y.Length} y labels and a column "
                + $"for each of the {x.Length} x labels.",
                nameof(values));
        }

        // A tensor that repeats its storage can be larger than any array.
        if (values.FlattenedLength > HeatMapSource.MostCells)
        {
            throw new ArgumentException(
                $"The tensor has {values.FlattenedLength} values. A heat map can have {HeatMapSource.MostCells} cells.", nameof(values));
        }

        var (across, down) = (CopyLabels(x, nameof(x)), CopyLabels(y, nameof(y)));
        var copy = new T[values.FlattenedLength];
        values.FlattenTo(copy);
        return new(new HeatMapData<TX, TY, T>(
            across, down, Column.Share(ImmutableCollectionsMarshal.AsImmutableArray(copy)), IsMatrix: true));
    }

    // A whole row or column of a matrix would have no name.
    private static Column<T> CopyLabels<T>(T[] labels, string parameter)
        where T : notnull
    {
        var column = Column.Copy(labels);
        for (var i = 0; i < labels.Length; i++)
        {
            if (!column.IsValid(i))
            {
                throw new ArgumentException($"The label at index {i} is missing.", parameter);
            }
        }

        return column;
    }
}

/// <summary>The labels and the numbers of the cells.</summary>
/// <param name="X">The column of each cell or, for a matrix, the label of each of its columns.</param>
/// <param name="Y">The row of each cell or, for a matrix, the label of each of its rows.</param>
/// <param name="Values">The number of each cell. Those of a matrix follow each other along its first row, then the second and so on.</param>
/// <param name="IsMatrix">Whether the numbers are a matrix.</param>
internal sealed record HeatMapData<TX, TY, T>(Column<TX> X, Column<TY> Y, Column<T> Values, bool IsMatrix) : MarkData
    where TX : notnull
    where TY : notnull
    where T : notnull
{
    public override LayerKind LayerKind => LayerKind.HeatMap;

    public override bool IsHeatMap => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.HeatMap(layer, this);
}
