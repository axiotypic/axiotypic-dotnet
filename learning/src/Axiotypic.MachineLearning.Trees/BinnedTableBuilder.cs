// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Builds a <see cref="BinnedTable"/> from one column at a time.</summary>
/// <remarks>
/// Add the columns in the order of the model's features. Each call reads its column and keeps one byte per row, so the
/// caller can reuse or release the column before loading the next. No matrix of all the original values is needed.
/// <para>Each row counts once when the builder chooses the ranges of a column. If a column has more than 65,536 rows,
/// an evenly spaced sample of that many rows sets its ranges. A matrix with the same values gives the same ranges.</para>
/// <para>Use a builder from one thread at a time.</para>
/// </remarks>
public sealed class BinnedTableBuilder
{
    private readonly int _maxDegreeOfParallelism;
    private readonly List<BinnedColumn> _columns = [];

    // Columns of categories take turns with one buffer. A new one each time would leave many times its size to collect.
    private int[]? _codes;

    /// <summary>Starts a table without columns.</summary>
    /// <param name="rowCount">The positive number of rows in every column.</param>
    /// <param name="maxDegreeOfParallelism">The positive number of workers that can bin one column of numbers.
    /// It does not change the table.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is not positive.</exception>
    public BinnedTableBuilder(int rowCount, int maxDegreeOfParallelism = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDegreeOfParallelism);
        RowCount = rowCount;
        _maxDegreeOfParallelism = maxDegreeOfParallelism;
    }

    /// <summary>Gets the number of rows that every column must have.</summary>
    public int RowCount { get; }

    /// <summary>Gets the number of columns added so far, which is also the position of the next one.</summary>
    public int ColumnCount => _columns.Count;

    /// <summary>Adds a column of numbers, which trees split at a threshold.</summary>
    /// <typeparam name="T">The numeric type of the column. Each value converts to <see cref="double"/>.</typeparam>
    /// <param name="values">One value per row. NaN marks a missing value.</param>
    /// <param name="cancellationToken">Cancels the call. The builder then has no new column.</param>
    /// <exception cref="ArgumentException">The column has the wrong length, or a value is infinite or outside the range
    /// of <see cref="double"/>.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the call.</exception>
    public void AddNumbers<T>(ReadOnlySpan<T> values, CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T>
    {
        CheckLength(values.Length);
        _columns.Add(BinnedColumn.CreateNumbers(values, ColumnCount, new ParallelOptions
        {
            MaxDegreeOfParallelism = _maxDegreeOfParallelism,
            CancellationToken = cancellationToken,
        }));
    }

    /// <summary>Adds a column of category codes, which trees split by membership.</summary>
    /// <remarks>Mark the same position in the plan's <see cref="CategoryColumns"/>. A column with more than 254 codes
    /// keeps the 254 that occur in the most rows. The others then follow missing values.
    /// <para>The builder needs four more bytes per row from the first column of categories until <see cref="Build"/>.</para></remarks>
    /// <typeparam name="T">The integer type of the codes.</typeparam>
    /// <param name="codes">One code per row, from 0 to <see cref="int.MaxValue"/>, or -1 if it is missing.</param>
    /// <param name="cancellationToken">Cancels the call. The builder then has no new column.</param>
    /// <exception cref="ArgumentException">The column has the wrong length, or a code is outside the range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the call.</exception>
    public void AddCategories<T>(ReadOnlySpan<T> codes, CancellationToken cancellationToken = default)
        where T : struct, IBinaryInteger<T>
    {
        CheckLength(codes.Length);
        cancellationToken.ThrowIfCancellationRequested();
        _columns.Add(BinnedColumn.CreateCategories(codes, ColumnCount, _codes ??= new int[RowCount], cancellationToken));
    }

    /// <summary>Returns a table of the columns added so far.</summary>
    /// <returns>A table that later calls to this builder do not change.</returns>
    /// <exception cref="InvalidOperationException">The builder has no columns.</exception>
    public BinnedTable Build()
    {
        _codes = null;
        return _columns.Count > 0
            ? new BinnedTable(RowCount, [.. _columns]) : throw new InvalidOperationException("Add at least one column first.");
    }

    private void CheckLength(int length)
    {
        if (length != RowCount)
        {
            throw new ArgumentException($"Column {ColumnCount} has {length} rows, but the table has {RowCount}.");
        }
    }
}
