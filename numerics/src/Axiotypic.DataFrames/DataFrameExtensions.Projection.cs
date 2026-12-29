// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class DataFrameExtensions
{
    /// <summary>Returns columns in the requested order. Each reference must identify one distinct column.</summary>
    /// <remarks>Built-in columns share values with the input. Use <see cref="Snapshot"/> to copy them.</remarks>
    public static ReadOnlyDataFrame SelectColumns(this IReadOnlyDataFrame frame, params ColumnRef[] columns) =>
        Project(frame, columns, drop: false);

    /// <summary>Removes the specified columns and keeps the others in input order.</summary>
    /// <exception cref="ArgumentException">The result would lose the row count or contain a duplicate name, or a reference is invalid.</exception>
    public static ReadOnlyDataFrame DropColumns(this IReadOnlyDataFrame frame, params ColumnRef[] columns) =>
        Project(frame, columns, drop: true);

    /// <summary>Gives one column a new name in the result. The input keeps its original name.</summary>
    public static ReadOnlyDataFrame RenameColumn(this IReadOnlyDataFrame frame, ColumnRef column, string name)
    {
        ArgumentNullException.ThrowIfNull(column);
        var index = IndexColumns(frame);
        return Rename(frame, index, index.Require(column, nameof(frame)), name);
    }

    /// <summary>Renames a column by zero-based position, including an unnamed column.</summary>
    public static ReadOnlyDataFrame RenameColumn(this IReadOnlyDataFrame frame, int index, string name)
    {
        var columns = IndexColumns(frame);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, columns.Count);
        return Rename(frame, columns, index, name);
    }

    /// <summary>Replaces a column by name or appends a new name. Built-in series share their values with the result.</summary>
    /// <remarks>The first column sets the row count. Subsequent columns must match it, even when it is zero.</remarks>
    public static ReadOnlyDataFrame WithColumn<T>(this IReadOnlyDataFrame frame, IReadOnlySeries<T> column) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        var name = column.Name;
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("The column must have a nonblank name.", nameof(column));
        }

        Series.ThrowIfNotSupported<T>();
        var index = IndexColumns(frame);
        if (column.ItemType != typeof(T) || column.Length < 0 || (index.Count > 0 && column.Length != index.RowCount))
        {
            throw new ArgumentException($"Column '{MessageText.Describe(name)}' must supply {typeof(T)} values and match the frame length.", nameof(column));
        }

        var position = ReplacementPosition(index, name);
        var result = Series.OperationsFor(column).View(column, name, 0, column.Length, nameof(column));
        return Replace(frame, index, position, result);
    }

    /// <summary>Evaluates the expression against the input. Replaces its output name in place or appends a new column.</summary>
    public static ReadOnlyDataFrame WithColumn(this IReadOnlyDataFrame frame, ColumnExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var index = IndexColumns(frame);
        var position = ReplacementPosition(index, expression.Name);
        return Replace(frame, index, position, expression.Evaluate(index));
    }

    private static FrameColumnIndex IndexColumns(IReadOnlyDataFrame frame, string parameterName = "frame")
    {
        ArgumentNullException.ThrowIfNull(frame, parameterName);
        var index = new FrameColumnIndex(frame, parameterName);
        for (var i = 0; i < index.Count; i++)
        {
            var series = index[i].Series;
            if (!Series.OperationsFor(series).Accepts(series))
            {
                throw new ArgumentException($"Column {i} does not expose its declared element type {series.ItemType}.", parameterName);
            }
        }

        return index;
    }

    private static ReadOnlyDataFrame Project(IReadOnlyDataFrame frame, ColumnRef[] columns, bool drop)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(columns);
        var index = IndexColumns(frame);
        var requested = new bool[index.Count];
        var positions = drop ? null : new int[columns.Length];
        for (var i = 0; i < columns.Length; i++)
        {
            var field = columns[i];
            ArgumentNullException.ThrowIfNull(field, nameof(columns));
            var position = index.Require(field, nameof(frame));
            if (requested[position])
            {
                throw new ArgumentException($"Column '{MessageText.Describe(field.Name)}' was requested twice.", nameof(columns));
            }

            requested[position] = true;
            if (positions is not null)
            {
                positions[i] = position;
            }
        }

        var count = drop ? index.Count - columns.Length : columns.Length;
        if (count == 0 && index.RowCount > 0)
        {
            throw new ArgumentException("A frame with rows must keep at least one column.", nameof(columns));
        }

        var result = new List<ReadOnlySeries>(count);
        if (positions is null)
        {
            // Only unique names could have been dropped, so any duplicate would survive.
            RequireUniqueNames(index);
            for (var i = 0; i < index.Count; i++)
            {
                if (!requested[i])
                {
                    result.Add(View(index, i));
                }
            }
        }
        else
        {
            foreach (var position in positions)
            {
                result.Add(View(index, position));
            }
        }

        return new(ReadOnlyListCollection.CreateUnsafe(result), frame.Name);
    }

    internal static ReadOnlySeries View(FrameColumnIndex index, int position)
    {
        var (name, series) = index[position];
        return Series.OperationsFor(series).View(series, name, 0, index.RowCount);
    }

    private static ReadOnlyDataFrame Rename(IReadOnlyDataFrame frame, FrameColumnIndex index, int position, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (index.TryFind(name, out var found) && (found.First != position || found.Second is not null))
        {
            throw new ArgumentException($"Duplicate output column '{MessageText.Describe(name)}'.", nameof(name));
        }

        RequireUniqueNames(index, position);
        var series = index[position].Series;
        return Replace(frame, index, position, Series.OperationsFor(series).View(series, name, 0, index.RowCount));
    }

    private static int ReplacementPosition(FrameColumnIndex index, string name)
    {
        RequireUniqueNames(index);
        return index.TryFind(name, out var match) ? match.First : index.Count;
    }

    private static void RequireUniqueNames(FrameColumnIndex frame, int rename = -1)
    {
        if (!frame.HasDuplicateNames)
        {
            return;
        }

        // Only a positional rename can resolve an existing duplicate. Its new name was checked separately.
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < frame.Count; i++)
        {
            var name = frame[i].Name;
            if (i != rename && name is not null && !names.Add(name))
            {
                throw new ArgumentException($"Duplicate output column '{MessageText.Describe(name)}'.", nameof(frame));
            }
        }
    }

    private static ReadOnlyDataFrame Replace(IReadOnlyDataFrame frame, FrameColumnIndex index, int position, ReadOnlySeries column)
    {
        var result = new List<ReadOnlySeries>(Math.Max(index.Count, position + 1));
        for (var i = 0; i < index.Count; i++)
        {
            result.Add(i == position ? column : View(index, i));
        }

        if (position == index.Count)
        {
            result.Add(column);
        }

        return new(ReadOnlyListCollection.CreateUnsafe(result), frame.Name);
    }
}
