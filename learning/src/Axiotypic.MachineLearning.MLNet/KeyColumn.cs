// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Stores named categories as a list of labels and one optional label index per row.</summary>
/// <remarks>
/// An ML.NET key identifies a category. Key zero means missing, and key one denotes the first label.
/// Here <see cref="Rows"/> uses null for missing and counts positions in <see cref="Labels"/> from zero.
/// The labels name categories, independently of the numeric targets used for regression.
/// <para>Both lists are read-only. To change the mapping, copy the data and construct a new column.
/// For numeric features, use ML.NET's <c>MapKeyToVector</c> to create one indicator slot per category.</para>
/// </remarks>
/// <example>
/// The first row selects blue, the second has no color and the third selects red.
/// <code>
/// using Axiotypic.MachineLearning.MLNet;
///
/// var colors = new KeyColumn(["red", "blue"], [1, null, 0]);
/// var view = colors.ToDataView("Color"); // ML.NET keys 2, 0, 1
/// var copy = KeyColumn.Read(view, "Color");
/// var rows = copy.Rows; // 1, null, 0
/// </code>
/// </example>
public sealed class KeyColumn
{
    /// <summary>Copies the category names and the row indices in the supplied order.</summary>
    /// <param name="labels">One or more non-null names, distinct under ordinal, case-sensitive comparison.</param>
    /// <param name="rows">One zero-based label index or null per row. The sequence can be empty.</param>
    /// <exception cref="ArgumentNullException">Either sequence is null.</exception>
    /// <exception cref="ArgumentException">The label list is empty, a name is null or repeated, or an index
    /// falls outside the list.</exception>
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

    /// <summary>Gets the category names in key order. Index zero names ML.NET key one.</summary>
    public IReadOnlyList<string> Labels { get; }

    /// <summary>Gets each row's zero-based index into <see cref="Labels"/>, or null for a missing key.</summary>
    public IReadOnlyList<int?> Rows { get; }

    /// <summary>Reads a scalar ML.NET key column and its text labels into memory.</summary>
    /// <remarks>Labels are checked before the first row is read. Each omitted slot in a sparse
    /// <c>KeyValues</c> annotation counts as an empty string, so at most one slot can be omitted.</remarks>
    /// <param name="view">The source of the keys and their label mapping.</param>
    /// <param name="column">Name of a key column with one text value per key in its <c>KeyValues</c> annotation.</param>
    /// <param name="cancellationToken">Checked before inspecting the schema and after each row.
    /// An operation in progress can delay cancellation.</param>
    /// <returns>A copy of the labels in key order and the converted indices in cursor order.
    /// Key zero becomes null, including when an encoder uses it for a previously unseen category.</returns>
    /// <exception cref="ArgumentNullException">The view or column name is null.</exception>
    /// <exception cref="ArgumentException">The column is absent, is not a scalar key, or lacks a valid list
    /// of distinct text labels matching the number of keys.</exception>
    /// <exception cref="InvalidDataException">A row contains a key larger than the number of labels.</exception>
    /// <exception cref="OperationCanceledException">The read was canceled.</exception>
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

    /// <summary>Creates a view containing a single unsigned 32-bit key column in row order.</summary>
    /// <param name="column">Nonempty name for the new column.</param>
    /// <returns>A view with <see cref="Labels"/> as its <c>KeyValues</c> annotation. Each index becomes
    /// a one-based key and each null becomes key zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="column"/> is null or empty.</exception>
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
