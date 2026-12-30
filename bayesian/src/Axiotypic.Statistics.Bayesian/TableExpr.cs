// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One value for each pair of groups, such as each year and age, in a table with rows and columns.</summary>
/// <remarks>
/// <see cref="Model.ZeroSumTable(string, DistributionInput, Dimension, Dimension)"/> declares one. The type keeps the two
/// dimensions, so that a lookup cannot swap rows and columns that belong to different groupings.
/// </remarks>
public sealed class TableExpr
{
    internal TableExpr(Expr values, Dimension rows, Dimension columns) => (Values, Rows, Columns) = (values, rows, columns);

    /// <summary>Gets every value, row by row.</summary>
    /// <remarks>With C columns, the value of row r and column c is at position r × C + c. The first of each is 0.</remarks>
    public Expr Values { get; }

    /// <summary>Gets the dimension of the rows.</summary>
    public Dimension Rows { get; }

    /// <summary>Gets the dimension of the columns.</summary>
    public Dimension Columns { get; }

    /// <summary>Gets the value for the pair of groups that each observation belongs to.</summary>
    /// <param name="rows">
    /// The grouping of the table's rows, or a <c>Map</c> of it to other observations. For a table of years by ages it gives
    /// the year of each observation.
    /// </param>
    /// <param name="columns">The grouping of the table's columns, or a <c>Map</c> of it, for the same observations.</param>
    /// <returns>One value per observation.</returns>
    /// <exception cref="ArgumentNullException">A grouping is null.</exception>
    /// <exception cref="ArgumentException">
    /// The rows or the columns of the table belong to another grouping or to none, or the two groupings have different
    /// numbers of observations. A grouping that was created separately is another one, even if its groups have the same
    /// names.
    /// </exception>
    /// <exception cref="InvalidOperationException">A grouping comes from a file, which keeps no observations.</exception>
    public Expr this[GroupIndex rows, GroupIndex columns]
    {
        get
        {
            Check(Rows, rows, "rows", nameof(rows));
            Check(Columns, columns, "columns", nameof(columns));
            return Gather(rows.Codes, columns.Codes);
        }
    }

    /// <summary>Gets one value. The first row and the first column are at 0.</summary>
    /// <param name="row">The position of the row.</param>
    /// <param name="column">The position of the column.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no row or no column at this position.</exception>
    public Expr this[int row, int column] => Gather([row], [column], nameof(row), nameof(column));

    /// <summary>Gets the values at pairs of positions, in the order supplied. The first row and column are at 0.</summary>
    /// <remarks>
    /// Positions can repeat. They cannot show which grouping they belong to, so prefer a <see cref="GroupIndex"/> for each
    /// axis if both have one.
    /// </remarks>
    /// <param name="rows">The row of each value. The expression copies the positions.</param>
    /// <param name="columns">The column of each value, with as many positions as there are for the rows.</param>
    /// <exception cref="ArgumentException">The two lists have different lengths.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The lists are empty, or a position lies outside the table.</exception>
    public Expr this[ReadOnlySpan<int> rows, ReadOnlySpan<int> columns] => Gather(rows, columns);

    private static void Check(Dimension dimension, GroupIndex groups, string axis, string parameter)
    {
        ArgumentNullException.ThrowIfNull(groups, parameter);
        if (dimension.Groups?.SharesLevels(groups) != true)
        {
            throw new ArgumentException($"The {axis} of the table belong to another grouping or to none. " +
                "Look them up with the grouping that declared them.", parameter);
        }

        Functions.CheckRows(groups);
    }

    private Expr Gather(ReadOnlySpan<int> rows, ReadOnlySpan<int> columns, string rowParameter = "rows",
        string columnParameter = "columns")
    {
        if (rows.Length != columns.Length)
        {
            throw new ArgumentException("Supply one column for each row.", columnParameter);
        }

        if (rows.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(rowParameter, "Supply one or more positions.");
        }

        var cells = new int[rows.Length];
        for (var i = 0; i < cells.Length; i++)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(rows[i], rowParameter);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rows[i], Rows.Length, rowParameter);
            ArgumentOutOfRangeException.ThrowIfNegative(columns[i], columnParameter);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(columns[i], Columns.Length, columnParameter);
            cells[i] = (rows[i] * Columns.Length) + columns[i];
        }

        return Functions.Gather(Values, cells);
    }
}
