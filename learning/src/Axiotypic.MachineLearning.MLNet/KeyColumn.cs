// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>A category for each row, as ML.NET stores it in a key column.</summary>
/// <remarks>ML.NET stores 0 for a missing key, and counts the labels from 1. Here a missing key is null, and
/// <see cref="Rows"/> holds positions in <see cref="Labels"/>, which start at 0. Both lists are read-only.
/// To change a column, copy the lists with <c>ToArray()</c>, edit the copies and construct a new column.</remarks>
public sealed class KeyColumn
{
    /// <summary>Copies the labels and the rows.</summary>
    /// <exception cref="ArgumentException">There are no labels, a label is null or repeated, or a row has no such
    /// label.</exception>
    public KeyColumn(IEnumerable<string> labels, IEnumerable<int?> rows)
        : this(labels, rows, nameof(labels))
    {
    }

    private KeyColumn(IEnumerable<string> labels, IEnumerable<int?> rows, string labelParameter)
    {
        ArgumentNullException.ThrowIfNull(labels, labelParameter);
        ArgumentNullException.ThrowIfNull(rows);

        // An array wrapped with Array.AsReadOnly can still be changed through ICollection.SyncRoot.
        Labels = new ReadOnlyListCollection<string>(labels);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (Labels.Count == 0 || Labels.Any(label => label is null || !seen.Add(label)))
        {
            throw new ArgumentException("Supply at least one label. Each label must be distinct and non-null.", labelParameter);
        }

        Rows = new ReadOnlyListCollection<int?>(rows);
        if (Rows.Any(row => row < 0 || row >= Labels.Count))
        {
            throw new ArgumentException("A row has no label at its position.", nameof(rows));
        }
    }

    /// <summary>The labels, in the order of their keys.</summary>
    public IReadOnlyList<string> Labels { get; }

    /// <summary>The position of each row's label, or null if the key is missing.</summary>
    public IReadOnlyList<int?> Rows { get; }

    /// <summary>Reads a key column and the text labels of its keys.</summary>
    /// <param name="view">The view to read.</param>
    /// <param name="column">The name of the key column.</param>
    /// <param name="cancellationToken">Checked before each row. A cursor has no token, so one slow row can delay it.</param>
    /// <exception cref="ArgumentException">The column is absent, holds no keys or lacks a distinct text label
    /// for each key. An omitted label in a sparse annotation is the empty string.</exception>
    /// <exception cref="InvalidDataException">A key is larger than the number of labels.</exception>
    public static KeyColumn Read(IDataView view, string column, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(view);
        cancellationToken.ThrowIfCancellationRequested();
        var source = Columns.Find(view.Schema, column);
        if (source.Type is not KeyDataViewType type)
        {
            throw new ArgumentException($"Column '{column}' has type {source.Type}. Expected a key.", nameof(column));
        }

        VBuffer<ReadOnlyMemory<char>> labels = default;
        if (source.HasKeyValues())
        {
            source.GetKeyValues(ref labels);
        }

        // The annotation declares a length, and its buffer has one too. Both must match the type.
        if ((ulong)labels.Length != type.Count)
        {
            throw new ArgumentException($"Column '{column}' does not have one text label for each of its {type.Count} keys.",
                nameof(column));
        }

        // Every omitted slot means empty text. Reject duplicates before expanding a sparse annotation.
        if (labels.Length - labels.GetValues().Length > 1)
        {
            throw new ArgumentException($"Column '{column}' repeats the empty label.", nameof(column));
        }

        // The constructor checks the labels before this iterator opens a cursor.
        return new KeyColumn(labels.DenseValues().Select(label => label.ToString()), ReadRows(), nameof(column));

        IEnumerable<int?> ReadRows()
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var cursor = view.GetRowCursor([source]);
            var key = Key(cursor, source, type);
            while (cursor.MoveNext())
            {
                var value = key();
                if (value > type.Count)
                {
                    throw new InvalidDataException($"Column '{column}' has key {value} at row {cursor.Position}, but only " +
                        $"{type.Count} labels.");
                }

                yield return value == 0 ? null : (int)value - 1;
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    /// <summary>Makes a view with one key column and its labels.</summary>
    public IDataView ToDataView(string column)
    {
        var annotations = new DataViewSchema.Annotations.Builder();
        DataViews.AddNames(annotations, "KeyValues", Labels);
        return new ArrayDataView(Rows.Count,
        [
            ArrayColumn.Create(column, new KeyDataViewType(typeof(uint), Labels.Count),
                (int row, ref uint value) => value = Rows[row] is { } label ? (uint)label + 1 : 0,
                annotations.ToAnnotations()),
        ]);
    }

    private static Func<ulong> Key(DataViewRow row, DataViewSchema.Column column, KeyDataViewType type)
    {
        return Type.GetTypeCode(type.RawType) switch
        {
            TypeCode.Byte => Read<byte>(value => value),
            TypeCode.UInt16 => Read<ushort>(value => value),
            TypeCode.UInt32 => Read<uint>(value => value),
            _ => Read<ulong>(value => value),
        };

        Func<ulong> Read<T>(Func<T, ulong> widen)
        {
            var getter = row.GetGetter<T>(column);
            return () =>
            {
                T value = default!;
                getter(ref value);
                return widen(value);
            };
        }
    }
}
