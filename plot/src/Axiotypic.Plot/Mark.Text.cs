// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Copies the arrays and writes a label at each position.</summary>
    /// <inheritdoc cref="Text{TX, TY}(Column{TX}, Column{TY}, Column{string})" path="/remarks"/>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <param name="x">The horizontal positions.</param>
    /// <param name="y">The vertical positions.</param>
    /// <param name="labels">The labels. A null or blank one leaves its row out.</param>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer Text<TX, TY>(TX[] x, TY[] y, string?[] labels)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        ArgumentNullException.ThrowIfNull(labels);

        return Text(Column.Copy(x), Column.Copy(y), Column.FromNullable(labels));
    }

    /// <summary>Writes a label at each position.</summary>
    /// <remarks>
    /// <para>
    /// Only the positions count for automatic limits, not the size of the text. A row with a missing position or label, or with a
    /// blank label, is left out. A position outside fixed limits has no label on the page, but its row stays in the table.
    /// </para>
    /// <para>
    /// A label can go past the plot area. If it would leave the page, or its cell in a grid, layout reports
    /// <see cref="PlotDiagnosticCode.NotEnoughSpace"/> with its row. Labels have the color of the axes by default. The layer is no
    /// series, so it takes no series color and has no legend entry, even with a title.
    /// </para>
    /// <para>
    /// Labels that overlap one another or the label of a tick stay where they are. The layout then has an
    /// <see cref="PlotDiagnosticCode.OverlappingLabels"/> warning for each pair, up to a limit for each panel.
    /// </para>
    /// </remarks>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <param name="x">The horizontal positions.</param>
    /// <param name="y">The vertical positions.</param>
    /// <param name="labels">The labels, each on one line.</param>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Text<TX, TY>(Column<TX> x, Column<TY> y, Column<string> labels)
        where TX : notnull
        where TY : notnull
    {
        CheckPair(x, y);
        ArgumentNullException.ThrowIfNull(labels);
        CheckLength(x.Values.Length, labels.Values.Length, nameof(labels));
        return new(new TextData<TX, TY>(x, y, labels));
    }
}

/// <summary>Two columns of positions with the label of each row.</summary>
internal sealed record TextData<TX, TY>(Column<TX> X, Column<TY> Y, Column<string> Labels) : MarkData
    where TX : notnull
    where TY : notnull
{
    public override LayerKind LayerKind => LayerKind.Text;

    public override bool IsText => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Text(layer, this);
}
