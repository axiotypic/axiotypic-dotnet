// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One effect for each cell of a table, such as each age group in each year.</summary>
public sealed class ZeroSumEffectTable
{
    internal ZeroSumEffectTable(Expr values, Dimension rows, Dimension columns) => (Values, Rows, Columns) = (values, rows, columns);

    /// <summary>Gets all the effects, with the cells of each row of the table together.</summary>
    /// <remarks>Cell (i, j) is at the position i × C + j, where C is the number of columns.</remarks>
    public Expr Values { get; }

    /// <summary>Gets the rows of the table, in order.</summary>
    public Dimension Rows { get; }

    /// <summary>Gets the columns of the table, in order.</summary>
    public Dimension Columns { get; }

    /// <summary>Gets the effect for the cell of each row of the data. The result has one element per row of the data.</summary>
    /// <param name="rows">The group of each row of the data that selects a row of the table.</param>
    /// <param name="columns">The group of each row of the data that selects a column of the table.</param>
    /// <remarks>
    /// Each grouping must be the one that declared its side of the table, or a <c>Map</c> of it to other rows. If no row of
    /// the data has a combination of the two groups, its cell has an effect but does not appear here.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A grouping is null.</exception>
    /// <exception cref="ArgumentException">
    /// A side of the table was declared without a grouping or with another one, or the groupings have different numbers of
    /// rows. A grouping that was created separately is another one, even if its groups have the same names.
    /// </exception>
    /// <exception cref="InvalidOperationException">A grouping comes from a file, which keeps no rows.</exception>
    [SuppressMessage("Design", "CA1043:Use integral or string argument for indexers",
        Justification = "The groupings carry the identity of their groups. Integer codes cannot show which grouping they belong to.")]
    public Expr this[GroupIndex rows, GroupIndex columns]
    {
        get
        {
            Check(rows, Rows, "rows", nameof(rows));
            Check(columns, Columns, "columns", nameof(columns));
            Functions.CheckRows(rows);
            Functions.CheckRows(columns);
            if (rows.RowCount != columns.RowCount)
            {
                throw new ArgumentException("The two groupings have different numbers of rows.", nameof(columns));
            }

            var indices = new int[rows.RowCount];
            for (var i = 0; i < indices.Length; i++)
            {
                indices[i] = (rows.Codes[i] * Columns.Length) + columns.Codes[i];
            }

            return Functions.Gather(Values, indices);
        }
    }

    /// <summary>Gets the effect of one cell. The first row and the first column are at index 0.</summary>
    /// <param name="row">The position of the row in the table.</param>
    /// <param name="column">The position of the column in the table.</param>
    /// <exception cref="ArgumentOutOfRangeException">The table has no such row or column.</exception>
    public Expr this[int row, int column]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(row);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Rows.Length);
            ArgumentOutOfRangeException.ThrowIfNegative(column);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Columns.Length);
            return Values[(row * Columns.Length) + column];
        }
    }

    private static void Check(GroupIndex groups, Dimension side, string name, string parameter)
    {
        ArgumentNullException.ThrowIfNull(groups, parameter);
        if (side.Groups is not { } declared || !declared.SharesLevels(groups))
        {
            throw new ArgumentException($"The {name} of the table belong to another grouping or to none. Declare them with " +
                "Dimension.ForGroups, and look them up with the same grouping.", parameter);
        }
    }
}
