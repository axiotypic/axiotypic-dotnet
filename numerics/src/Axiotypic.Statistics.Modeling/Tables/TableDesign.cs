// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>Every candidate column and the mapping between full cells and active design rows.</summary>
/// <remarks>
/// <para>
/// A row represents one active cell, even when its count is zero. To find the row for an
/// observation in the original frame, look up its cell in <see cref="CountTable.SourceRowMap"/>
/// and then its row in <see cref="CellToRow"/>. A value of −1 means the cell has no design row.
/// <para>
/// Multiplying the coded values of a term's factors gives the column value at a cell. A column
/// can be zero everywhere or a combination of other columns on the active rows. In either case
/// the data alone cannot identify all the coefficients separately.
/// </para>
/// </para>
/// Stores recipes and row data without allocating a dense row-by-column matrix.
/// </remarks>
public sealed class TableDesign
{
    private readonly int[] _cellToRow;
    private readonly long[] _counts;
    private readonly double[] _offsets;

    internal TableDesign(LogLinearSpec spec, CodingOptions coding)
    {
        Spec = spec;
        Coding = coding.Bind(spec.Table.Axes, nameof(coding));
        var columns = ImmutableArray.CreateBuilder<ColumnRecipe>(spec.CandidateColumnCount);
        foreach (var term in spec.Terms)
        {
            for (var i = 0; i < term.ColumnCount; i++)
                columns.Add(new ColumnRecipe(term, i, Coding));
        }

        Columns = columns.MoveToImmutable();
        _cellToRow = new int[spec.Table.Counts.Length];
        Array.Fill(_cellToRow, -1);
        _counts = new long[RowToCell.Length];
        _offsets = spec.Offset is null ? [] : new double[RowToCell.Length];
        for (var row = 0; row < RowToCell.Length; row++)
        {
            var cell = RowToCell[row];
            _cellToRow[cell] = row;
            _counts[row] = spec.Table.Counts[cell];
            if (spec.Offset is { } offset)
                _offsets[row] = offset.Values[cell];
        }
    }

    /// <summary>Gets the source specification, including the table and its original row and cell maps.</summary>
    public LogLinearSpec Spec { get; }

    /// <summary>Gets the resolved coding of every axis in the table's order.</summary>
    public IReadOnlyList<TableCoding> Coding { get; }

    /// <summary>Gets all columns in term order. Within a term the last factor varies fastest.</summary>
    public IReadOnlyList<ColumnRecipe> Columns { get; }

    /// <summary>Gets the full cell position of each active row.</summary>
    public ReadOnlySpan<int> RowToCell => Spec.Sample.ActiveCells;

    /// <summary>Gets the row of each cell, or −1 for a structural cell or an empty fixed profile.</summary>
    public ReadOnlySpan<int> CellToRow => _cellToRow;

    /// <summary>Gets the counts in active row order, without narrowing them.</summary>
    public ReadOnlySpan<long> Counts => _counts;

    /// <summary>Gets offsets in active row order, or an empty span when there is no offset.</summary>
    public ReadOnlySpan<double> Offsets => _offsets;

    /// <summary>Evaluates a recipe at a full table position, including positions outside the active design.</summary>
    public double EvaluateCell(int cell, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cell);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(cell, _cellToRow.Length);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Columns.Count);
        return Evaluate(cell, Columns[column]);
    }

    /// <summary>Returns a new vector for one candidate column in active row order.</summary>
    public double[] GetColumn(int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Columns.Count);
        var recipe = Columns[column];
        var values = new double[RowToCell.Length];
        for (var row = 0; row < values.Length; row++)
            values[row] = Evaluate(RowToCell[row], recipe);

        return values;
    }

    private int Evaluate(int cell, ColumnRecipe column)
    {
        var product = 1;
        for (var i = 0; i < column.LevelIndices.Count; i++)
        {
            var axis = column.Term.AxisIndices[i];
            var level = Spec.Table.Layout.Level(cell, axis);
            product *= Coding[axis].Value(level, column.LevelIndices[i]);
            if (product == 0)
                break;
        }

        return product;
    }
}
