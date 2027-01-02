// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Adds a Single column after those of an input schema, and computes it from one input column on each read.</summary>
/// <remarks>The rows and cursors call the getter directly, so its exceptions reach the caller unchanged. A mapping from
/// ML.NET can wrap them in another exception when it reads on several threads.</remarks>
internal sealed class AppendedColumn
{
    private readonly DataViewSchema _inputSchema;
    private readonly DataViewSchema.Column _source;
    private readonly Func<DataViewRow, ValueGetter<float>> _createGetter;

    public AppendedColumn(DataViewSchema inputSchema, DataViewSchema.Column source, string name,
        Func<DataViewRow, ValueGetter<float>> createGetter)
    {
        (_inputSchema, _source, _createGetter) = (inputSchema, source, createGetter);

        // The columns of the input keep their indices, and the new one comes last.
        var schema = new DataViewSchema.Builder();
        schema.AddColumns(inputSchema);
        schema.AddColumn(name, NumberDataViewType.Single);
        Schema = schema.ToSchema();
    }

    public DataViewSchema Schema { get; }

    /// <summary>Finds each input column that the requested columns need, once.</summary>
    public IEnumerable<DataViewSchema.Column> GetDependencies(IEnumerable<DataViewSchema.Column> columns) =>
        columns.Select(column => IsAppended(column) ? _source : _inputSchema[column.Index]).DistinctBy(column => column.Index);

    public DataViewRow GetRow(DataViewRow input, IEnumerable<DataViewSchema.Column> activeColumns) =>
        new Row(this, input, activeColumns);

    public DataViewRowCursor GetRowCursor(IDataView input, IEnumerable<DataViewSchema.Column> columnsNeeded, Random? rand)
    {
        DataViewSchema.Column[] needed = [.. columnsNeeded];
        return new Cursor(this, input.GetRowCursor(GetDependencies(needed), rand), needed);
    }

    private bool IsAppended(DataViewSchema.Column column) => column.Index == _inputSchema.Count;

    // Both a row and a cursor need this, and a cursor cannot inherit from both.
    private sealed class Row(AppendedColumn owner, DataViewRow input, IEnumerable<DataViewSchema.Column> activeColumns) : DataViewRow
    {
        private readonly HashSet<int> _active = [.. activeColumns.Select(column => column.Index)];

        public override DataViewSchema Schema => owner.Schema;

        public override long Position => input.Position;

        public override long Batch => input.Batch;

        public override bool IsColumnActive(DataViewSchema.Column column) => _active.Contains(column.Index);

        public override ValueGetter<DataViewRowId> GetIdGetter() => input.GetIdGetter();

        public override ValueGetter<TValue> GetGetter<TValue>(DataViewSchema.Column column)
        {
            if (!IsColumnActive(column))
            {
                throw new InvalidOperationException($"Column '{column.Name}' is not active.");
            }

            return owner.IsAppended(column)
                ? Columns.Cast<TValue>(owner._createGetter(input), column)
                : input.GetGetter<TValue>(owner._inputSchema[column.Index]);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                input.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class Cursor(AppendedColumn owner, DataViewRowCursor input, IEnumerable<DataViewSchema.Column> activeColumns)
        : DataViewRowCursor
    {
        private readonly Row _row = new(owner, input, activeColumns);

        public override DataViewSchema Schema => _row.Schema;

        public override long Position => _row.Position;

        public override long Batch => _row.Batch;

        public override bool MoveNext() => input.MoveNext();

        public override bool IsColumnActive(DataViewSchema.Column column) => _row.IsColumnActive(column);

        public override ValueGetter<DataViewRowId> GetIdGetter() => _row.GetIdGetter();

        public override ValueGetter<TValue> GetGetter<TValue>(DataViewSchema.Column column) => _row.GetGetter<TValue>(column);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _row.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
