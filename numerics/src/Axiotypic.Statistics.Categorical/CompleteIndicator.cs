// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Rows of categorical data as zeros and ones, with a column for every level of every factor.</summary>
/// <remarks>
/// <para>
/// Each row has exactly one 1 for each factor, in the column of its level. No level is left out as a reference, so the
/// columns of each factor add up to 1 in every row. A row can stand for several observations, and its frequency says how
/// many.
/// </para>
/// <para>
/// The columns of the first axis come first, in the order of its levels, then those of the second, and so on. If an axis has
/// a category for missing levels, it comes after the levels of that axis.
/// </para>
/// </remarks>
/// <example>
/// Three people, of whom two gave the same answers.
/// <code language="csharp">
/// using Axiotypic.Statistics.Categorical;
/// using Axiotypic.Statistics.Modeling.Tables;
///
/// var car = TableAxis.Create("car", new[] { "no", "yes" });
/// var home = TableAxis.Create("home", new[] { "city", "suburb", "country" });
/// var people = CompleteIndicator.FromRows([car, home], [0, 0, 1, 2, 0, 0]);
/// var matrix = people.ToMatrix();  // Rows 1 0 1 0 0, then 0 1 0 0 1, then 1 0 1 0 0
/// var merged = people.Merge();  // Two rows, with frequencies 2 and 1
/// </code>
/// <code language="fsharp">
/// open System
/// open Axiotypic.Statistics.Categorical
/// open Axiotypic.Statistics.Modeling.Tables
///
/// let car = TableAxis.Create("car", [| "no"; "yes" |])
/// let home = TableAxis.Create("home", [| "city"; "suburb"; "country" |])
/// let people = CompleteIndicator.FromRows([| car; home |], ReadOnlySpan [| 0; 0; 1; 2; 0; 0 |])
/// let matrix = people.ToMatrix()  // Rows 1 0 1 0 0, then 0 1 0 0 1, then 1 0 1 0 0
/// let merged = people.Merge()  // Two rows, with frequencies 2 and 1
/// </code>
/// </example>
public sealed class CompleteIndicator
{
    private readonly TableAxis[] _axes;
    // The first column of each axis, and then the number of columns.
    private readonly int[] _starts;
    // The columns with a 1, one row after another.
    private readonly int[] _columns;
    private readonly long[] _frequencies;
    private readonly long[] _columnTotals;
    private readonly int[] _axisByColumn;
    private readonly int[] _levelByColumn;
    private readonly int[] _rowByInput;

    private CompleteIndicator(TableAxis[] axes, int[] starts, int[] columns, long[] frequencies, int[] rowByInput)
    {
        _axes = axes;
        // The indicator owns the array. A read-only wrapper would expose it through ICollection.SyncRoot.
        Axes = ImmutableCollectionsMarshal.AsImmutableArray(axes);
        _starts = starts;
        _columns = columns;
        _frequencies = frequencies;
        _rowByInput = rowByInput;
        foreach (var frequency in frequencies)
            Total = checked(Total + frequency);
        _columnTotals = new long[starts[^1]];
        for (var i = 0; i < columns.Length; i++)
            _columnTotals[columns[i]] += frequencies[i / axes.Length];
        _axisByColumn = new int[starts[^1]];
        _levelByColumn = new int[starts[^1]];
        for (var axis = 0; axis < axes.Length; axis++)
        {
            for (var column = starts[axis]; column < starts[axis + 1]; column++)
            {
                _axisByColumn[column] = axis;
                _levelByColumn[column] = column - starts[axis] < axes[axis].LevelCount ? column - starts[axis] : -1;
            }
        }
    }

    /// <summary>Creates one row per positive count in table order. The count is the frequency.</summary>
    /// <param name="table">The counts. Its axes are the factors.</param>
    /// <exception cref="ArgumentException">The table has no counts.</exception>
    /// <exception cref="OverflowException">There are more columns, or more ones, than Int32 can count.</exception>
    public static CompleteIndicator FromTable(CountTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (table.Total == 0)
            throw new ArgumentException("The table has no counts.", nameof(table));
        TableAxis[] axes = [.. table.Axes];
        var starts = Starts(axes, new bool[axes.Length]);
        var counts = table.Counts;
        var rows = counts.Length - counts.Count(0L);
        var columns = new int[checked(rows * axes.Length)];
        var frequencies = new long[rows];
        var rowByInput = new int[counts.Length];
        for (int cell = 0, row = 0; cell < counts.Length; cell++)
        {
            if (counts[cell] == 0)
            {
                rowByInput[cell] = -1;
                continue;
            }

            frequencies[row] = counts[cell];
            for (var axis = 0; axis < axes.Length; axis++)
                columns[row * axes.Length + axis] = starts[axis] + table.Layout.Level(cell, axis);
            rowByInput[cell] = row++;
        }

        return new CompleteIndicator(axes, starts, columns, frequencies, rowByInput);
    }

    /// <summary>Gives a row to each row of data.</summary>
    /// <param name="axes">The factors, with their levels in order.</param>
    /// <param name="levels">The position of each level in its axis, or −1 if it is missing. The levels of the first row come
    /// first, with one for each axis.</param>
    /// <param name="frequencies">The number of observations that each row stands for. If it is empty, each row stands for
    /// one.</param>
    /// <param name="missing">What to do with a row that lacks a level.</param>
    /// <exception cref="ArgumentException">
    /// There are no axes, an axis is null, or two have the same name. Or there are no rows, or an incomplete one. Or a level is
    /// missing and <paramref name="missing"/> refuses it, or no row is left. Or the number of frequencies is wrong.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A level is not in its axis, a frequency is not positive, or the choice for
    /// missing levels is unknown.</exception>
    /// <exception cref="OverflowException">The frequencies add up to more than Int64 can hold, or there are more columns than
    /// Int32 can count.</exception>
    public static CompleteIndicator FromRows(TableAxis[] axes, ReadOnlySpan<int> levels,
        ReadOnlySpan<long> frequencies = default, MissingLevelHandling missing = MissingLevelHandling.Refuse)
    {
        ArgumentNullException.ThrowIfNull(axes);
        if (axes.Length == 0 || Array.Exists(axes, axis => axis is null))
            throw new ArgumentException("There must be at least one axis, and none can be null.", nameof(axes));
        if (axes.DistinctBy(axis => axis.Name, StringComparer.Ordinal).Count() != axes.Length)
            throw new ArgumentException("Two axes have the same name.", nameof(axes));
        if (missing is < MissingLevelHandling.Refuse or > MissingLevelHandling.AddCategory)
            throw new ArgumentOutOfRangeException(nameof(missing), missing, "The choice for missing levels is unknown.");
        if (levels.IsEmpty || levels.Length % axes.Length != 0)
        {
            throw new ArgumentException($"Each row needs {axes.Length} levels, and there are {levels.Length} in all.",
                nameof(levels));
        }

        var count = levels.Length / axes.Length;
        if (!frequencies.IsEmpty && frequencies.Length != count)
            throw new ArgumentException($"There are {frequencies.Length} frequencies for {count} rows.", nameof(frequencies));

        var lacks = new bool[axes.Length];
        var rowByInput = new int[count];
        var kept = 0;
        for (var row = 0; row < count; row++)
        {
            if (!frequencies.IsEmpty)
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frequencies[row], nameof(frequencies));
            var complete = true;
            for (var axis = 0; axis < axes.Length; axis++)
            {
                var level = levels[row * axes.Length + axis];
                if (level < -1 || level >= axes[axis].LevelCount)
                {
                    throw new ArgumentOutOfRangeException(nameof(levels), level,
                        $"Row {row} has no such level for axis {axis}, which has {axes[axis].LevelCount}.");
                }

                if (level >= 0)
                    continue;
                if (missing == MissingLevelHandling.Refuse)
                {
                    throw new ArgumentException($"Row {row} lacks a level for axis {axis}. {nameof(MissingLevelHandling)} has other " +
                        "choices.", nameof(levels));
                }

                complete = false;
                lacks[axis] |= missing == MissingLevelHandling.AddCategory;
            }

            rowByInput[row] = complete || missing == MissingLevelHandling.AddCategory ? kept++ : -1;
        }

        if (kept == 0)
            throw new ArgumentException("Every row lacks a level, so none is left.", nameof(levels));

        TableAxis[] factors = [.. axes];
        var starts = Starts(factors, lacks);
        var columns = new int[kept * axes.Length];
        var weights = new long[kept];
        for (var row = 0; row < count; row++)
        {
            if (rowByInput[row] is not (>= 0 and var target))
                continue;
            weights[target] = frequencies.IsEmpty ? 1 : frequencies[row];
            for (var axis = 0; axis < axes.Length; axis++)
            {
                var level = levels[row * axes.Length + axis];
                columns[target * axes.Length + axis] = level < 0 ? starts[axis + 1] - 1 : starts[axis] + level;
            }
        }

        return new CompleteIndicator(factors, starts, columns, weights, rowByInput);
    }

    /// <summary>Gets the factors.</summary>
    public IReadOnlyList<TableAxis> Axes { get; }

    /// <summary>Gets the number of rows.</summary>
    public int RowCount => _frequencies.Length;

    /// <summary>Gets the number of columns, one for each level of each axis and each category for missing levels.</summary>
    public int ColumnCount => _starts[^1];

    /// <summary>Gets the number of observations that each row stands for.</summary>
    public ReadOnlySpan<long> Frequencies => _frequencies;

    /// <summary>Gets the number of observations, the sum of the frequencies.</summary>
    public long Total { get; }

    /// <summary>Gets the number of observations with a 1 in each column.</summary>
    public ReadOnlySpan<long> ColumnTotals => _columnTotals;

    /// <summary>Gets the position in <see cref="Axes"/> of the axis of each column.</summary>
    public ReadOnlySpan<int> AxisByColumn => _axisByColumn;

    /// <summary>Gets the level of each column in its axis, or −1 for the category of missing levels.</summary>
    public ReadOnlySpan<int> LevelByColumn => _levelByColumn;

    /// <summary>Gets the row for each row of the data, or for each cell of the table. It is −1 for a row that was left out and
    /// for a cell with no counts.</summary>
    public ReadOnlySpan<int> RowByInput => _rowByInput;

    /// <summary>Gets the column of a level.</summary>
    /// <param name="axis">The position in <see cref="Axes"/>.</param>
    /// <param name="level">The level, or −1 for the category of missing levels.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such axis, level or category.</exception>
    public int GetColumn(int axis, int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(axis);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(axis, _axes.Length);
        var column = level == -1 ? _starts[axis + 1] - 1 : _starts[axis] + level;
        return level >= -1 && level < _axes[axis].LevelCount && _levelByColumn[column] == level ? column
            : throw new ArgumentOutOfRangeException(nameof(level), level, $"Axis {axis} has no such level or category.");
    }

    /// <summary>Gets the columns with a 1 in a row, one for each axis.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such row.</exception>
    public ReadOnlySpan<int> Columns(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RowCount);
        return _columns.AsSpan(row * _axes.Length, _axes.Length);
    }

    /// <summary>Creates the matrix of zeros and ones. The frequencies are not in it.</summary>
    /// <exception cref="OverflowException">The matrix has more entries than Int32 can count.</exception>
    public ReadOnlyNumericMatrix<double> ToMatrix()
    {
        var values = new double[checked(RowCount * ColumnCount)];
        for (var i = 0; i < _columns.Length; i++)
            values[i / _axes.Length * ColumnCount + _columns[i]] = 1;
        return new ReadOnlyNumericMatrix<double>(values, RowCount, ColumnCount);
    }

    /// <summary>Counts the observations with a 1 in both of two columns, for each pair of columns.</summary>
    /// <remarks>
    /// The matrix is also called the Burt matrix. The block for two different axes is their two-way table. The block for one
    /// axis has the totals of its levels on the diagonal and zeros elsewhere. The matrix therefore has nothing about three or
    /// more factors at once.
    /// </remarks>
    /// <exception cref="OverflowException">The matrix has more entries than Int32 can count.</exception>
    public ReadOnlyNumericMatrix<long> CrossProducts()
    {
        var values = new long[checked(ColumnCount * ColumnCount)];
        for (var row = 0; row < RowCount; row++)
        {
            var columns = Columns(row);
            foreach (var first in columns)
            {
                foreach (var second in columns)
                    values[first * ColumnCount + second] += _frequencies[row];
            }
        }

        return new ReadOnlyNumericMatrix<long>(values, ColumnCount, ColumnCount);
    }

    /// <summary>Puts rows with the same levels together and adds up their frequencies.</summary>
    /// <remarks>The rows keep the order in which each first appears. A smaller matrix takes less time and memory, and gives
    /// the same map.</remarks>
    public CompleteIndicator Merge()
    {
        var known = new Dictionary<int[], int>(new SequenceComparer<int>());
        var lookup = known.GetAlternateLookup<ReadOnlySpan<int>>();
        var columns = new List<int>();
        var frequencies = new List<long>();
        var targets = new int[RowCount];
        for (var row = 0; row < RowCount; row++)
        {
            if (!lookup.TryGetValue(Columns(row), out targets[row]))
            {
                targets[row] = frequencies.Count;
                lookup[Columns(row)] = frequencies.Count;
                columns.AddRange(Columns(row));
                frequencies.Add(0);
            }

            frequencies[targets[row]] += _frequencies[row];
        }

        return new CompleteIndicator(_axes, _starts, [.. columns], [.. frequencies],
            Array.ConvertAll(_rowByInput, row => row < 0 ? -1 : targets[row]));
    }

    private static int[] Starts(TableAxis[] axes, bool[] lacks)
    {
        var starts = new int[axes.Length + 1];
        for (var axis = 0; axis < axes.Length; axis++)
            starts[axis + 1] = checked(starts[axis] + axes[axis].LevelCount + (lacks[axis] ? 1 : 0));
        return starts;
    }
}
