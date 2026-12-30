// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Writes the value at a row into a buffer that the caller owns.</summary>
internal delegate void RowGetter<TValue>(int row, ref TValue value);

/// <summary>Describes a column and creates a getter tied to the current position of each cursor.</summary>
internal sealed record ArrayColumn(string Name, DataViewType Type, DataViewSchema.Annotations? Annotations,
    Func<Func<int>, Delegate> CreateGetter)
{
    public static ArrayColumn Create<TValue>(string name, DataViewType type, RowGetter<TValue> getter,
        DataViewSchema.Annotations? annotations = null) =>
        new(name, type, annotations, row => (ValueGetter<TValue>)((ref TValue value) => getter(row(), ref value)));
}

/// <summary>Exposes data held by the column getters as one fixed sequence of rows.</summary>
/// <remarks>Each cursor has its own position. Its row identifier is the zero-based row index, so independent
/// passes over the view identify the same observations.</remarks>
internal sealed class ArrayDataView : IDataView
{
    private readonly int _rows;
    private readonly IReadOnlyList<ArrayColumn> _columns;

    public ArrayDataView(int rows, IReadOnlyList<ArrayColumn> columns)
    {
        _rows = rows;
        _columns = columns;
        var schema = new DataViewSchema.Builder();
        foreach (var column in columns)
        {
            schema.AddColumn(column.Name, column.Type, column.Annotations);
        }

        Schema = schema.ToSchema();
    }

    public bool CanShuffle => false;

    public DataViewSchema Schema { get; }

    public long? GetRowCount() => _rows;

    public DataViewRowCursor GetRowCursor(IEnumerable<DataViewSchema.Column> columnsNeeded, Random? rand = null) =>
        new Cursor(this, columnsNeeded);

    // ML.NET allows fewer cursors than it asks for.
    public DataViewRowCursor[] GetRowCursorSet(IEnumerable<DataViewSchema.Column> columnsNeeded, int n, Random? rand = null)
    {
#pragma warning disable CA2000 // The caller disposes each cursor in the array.
        var cursor = GetRowCursor(columnsNeeded, rand);
#pragma warning restore CA2000
        return [cursor];
    }

    private sealed class Cursor(ArrayDataView view, IEnumerable<DataViewSchema.Column> columnsNeeded) : DataViewRowCursor
    {
        private readonly HashSet<int> _active = [.. columnsNeeded.Select(column => column.Index)];
        private int _row = -1;
        private bool _finished;

        public override DataViewSchema Schema => view.Schema;

        public override long Position => _row;

        public override long Batch => 0;

        public override bool MoveNext()
        {
            _finished |= _row + 1 >= view._rows;
            _row = _finished ? -1 : _row + 1;
            return !_finished;
        }

        public override bool IsColumnActive(DataViewSchema.Column column) => _active.Contains(column.Index);

        public override ValueGetter<TValue> GetGetter<TValue>(DataViewSchema.Column column) => IsColumnActive(column)
            ? Columns.Cast<TValue>(view._columns[column.Index].CreateGetter(CurrentRow), column)
            : throw new InvalidOperationException($"Column '{column.Name}' is not active.");

        public override ValueGetter<DataViewRowId> GetIdGetter() =>
            (ref DataViewRowId value) => value = new DataViewRowId((ulong)CurrentRow(), 0);

        private int CurrentRow() => _row >= 0 ? _row : throw new InvalidOperationException("The cursor is not at a row.");
    }
}
