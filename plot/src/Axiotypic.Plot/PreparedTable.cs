// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>The exact values behind a statistic that a layer draws. Get one from <see cref="PreparedFigure.Table"/>.</summary>
/// <remarks>
/// <list type="table">
/// <listheader><term>Layer</term><description>Rows and columns</description></listheader>
/// <item><term>Fitted line</term><description>One row, with <c>intercept</c> and <c>slope</c> as <c>double</c>.</description></item>
/// <item><term>Counts</term><description>
/// A row for each category in order. <c>key</c> has the type of the categories, <c>position</c> and <c>count</c> are <c>int</c>, and
/// <c>text</c> is a <c>string</c>.
/// </description></item>
/// <item><term>Histogram</term><description>
/// A row for each bin. <c>lower</c> and <c>upper</c> have the type of the edges, <c>count</c> is <c>int</c> and <c>density</c> is
/// <c>double</c>. The table has both on either scale. If no value is in any bin, each density is NaN. A density that is too large
/// for a <c>double</c> is infinite.
/// </description></item>
/// </list>
/// </remarks>
public sealed class PreparedTable
{
    internal PreparedTable(ImmutableArray<PreparedColumn> columns, int? countBelow = null, int? countAbove = null)
    {
        Columns = columns;
        CountBelow = countBelow;
        CountAbove = countAbove;
    }

    /// <summary>Gets the names of the columns, in order.</summary>
    public ImmutableArray<string> ColumnNames => ImmutableArray.CreateRange(Columns, column => column.Name);

    /// <summary>Gets the number of rows.</summary>
    public int RowCount => Columns[0].Length;

    /// <summary>Gets how many values are below the first edge of a histogram, or null for any other table.</summary>
    public int? CountBelow { get; }

    /// <summary>Gets how many values are above the last edge of a histogram, or null for any other table.</summary>
    public int? CountAbove { get; }

    /// <summary>Gets the columns. They have equal lengths.</summary>
    internal ImmutableArray<PreparedColumn> Columns { get; }

    /// <summary>Returns the values of a column, in row order.</summary>
    /// <typeparam name="T">The type of the column. No other type is converted to it.</typeparam>
    /// <param name="column">The name of the column.</param>
    /// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
    /// <exception cref="ArgumentException">The table has no such column, or the column has another type.</exception>
    public ImmutableArray<T> Values<T>(string column)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(column);
        return Columns.FirstOrDefault(item => item.Name == column) switch
        {
            PreparedColumn<T> found => found.Values.Values,
            null => throw new ArgumentException(
                $"The table has no column '{column}'. Its columns are {string.Join(", ", ColumnNames)}.", nameof(column)),
            var other => throw new ArgumentException(
                $"The column '{column}' has the type {other.GetType().GenericTypeArguments[0].Name}, not {typeof(T).Name}.", nameof(column)),
        };
    }
}
