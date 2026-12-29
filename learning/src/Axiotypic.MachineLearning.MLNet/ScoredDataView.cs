// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Adds a <c>Score</c> column to the rows of another view. It keeps the other columns and the row ids.</summary>
/// <remarks>
/// The view computes a score when a cursor asks for it. It scores one row at a time, because the other columns come from
/// the same cursor, which cannot read ahead. To score many rows in batches, use
/// <see cref="DataViews.Predict(IRegressionModel, IDataView, string, int, CancellationToken)"/>.
/// The score is Single, because the ML.NET evaluators need that type. A view takes no cancellation token, so stop
/// reading the cursor instead.
/// </remarks>
public sealed class ScoredDataView : IDataView, IRowToRowMapper
{
    /// <summary>The name of the column that this view adds.</summary>
    public const string ScoreName = "Score";

    private readonly IDataView? _input;
    private readonly IRegressionModel _model;
    private readonly DataViewSchema.Column _features;

    /// <summary>Checks the features column. It reads no rows.</summary>
    public ScoredDataView(IDataView input, IRegressionModel model, string features = "Features")
        : this(input?.Schema ?? throw new ArgumentNullException(nameof(input)), model, features) => _input = input;

    internal ScoredDataView(DataViewSchema inputSchema, IRegressionModel model, string features)
    {
        ArgumentNullException.ThrowIfNull(inputSchema);
        ArgumentNullException.ThrowIfNull(model);
        InputSchema = inputSchema;
        _model = model;
        _features = Columns.Find(inputSchema, features);
        DataViews.CheckWidth(model, FeatureReader.CheckWidth(_features), features);

        // The columns of the input keep their indices, and the score comes last.
        var schema = new DataViewSchema.Builder();
        schema.AddColumns(inputSchema);
        schema.AddColumn(ScoreName, NumberDataViewType.Single);
        Schema = schema.ToSchema();
    }

    /// <inheritdoc/>
    public DataViewSchema InputSchema { get; }

    /// <inheritdoc/>
    public DataViewSchema Schema { get; }

    DataViewSchema IRowToRowMapper.OutputSchema => Schema;

    /// <inheritdoc/>
    public bool CanShuffle => Input.CanShuffle;

    private IDataView Input => _input ?? throw new InvalidOperationException("This mapping has no rows of its own.");

    /// <inheritdoc/>
    public long? GetRowCount() => Input.GetRowCount();

    /// <inheritdoc/>
    public DataViewRowCursor GetRowCursor(IEnumerable<DataViewSchema.Column> columnsNeeded, Random? rand = null)
    {
        DataViewSchema.Column[] needed = [.. columnsNeeded];
        return new Cursor(this, Input.GetRowCursor(GetDependencies(needed), rand), needed);
    }

    /// <summary>Returns one cursor. ML.NET allows fewer cursors than it asks for.</summary>
    public DataViewRowCursor[] GetRowCursorSet(IEnumerable<DataViewSchema.Column> columnsNeeded, int n, Random? rand = null)
    {
#pragma warning disable CA2000 // The caller disposes each cursor in the array.
        var cursor = GetRowCursor(columnsNeeded, rand);
#pragma warning restore CA2000
        return [cursor];
    }

    /// <summary>Gets the input columns that some columns of this view need.</summary>
    public IEnumerable<DataViewSchema.Column> GetDependencies(IEnumerable<DataViewSchema.Column> dependingColumns) =>
        dependingColumns.Select(column => IsScore(column) ? _features : InputSchema[column.Index]).DistinctBy(column => column.Index);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The row has another schema than <see cref="InputSchema"/>.</exception>
    public DataViewRow GetRow(DataViewRow input, IEnumerable<DataViewSchema.Column> activeColumns)
    {
        ArgumentNullException.ThrowIfNull(input);

        // The columns are found by index, so a row with other columns could give a score of the wrong one.
        return ReferenceEquals(input.Schema, InputSchema)
            ? new Row(this, input, activeColumns)
            : throw new ArgumentException("The row must have the schema that this mapping was made for.", nameof(input));
    }

    private bool IsScore(DataViewSchema.Column column) => column.Index == InputSchema.Count;

    // Both a row and a cursor need this, and a cursor cannot inherit from both.
    private sealed class Row(ScoredDataView view, DataViewRow input, IEnumerable<DataViewSchema.Column> activeColumns) : DataViewRow
    {
        private readonly HashSet<int> _active = [.. activeColumns.Select(column => column.Index)];

        public override DataViewSchema Schema => view.Schema;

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

            return view.IsScore(column)
                ? Columns.Cast<TValue>(CreateScore(), column)
                : input.GetGetter<TValue>(view.InputSchema[column.Index]);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                input.Dispose();
            }

            base.Dispose(disposing);
        }

        private ValueGetter<float> CreateScore()
        {
            var reader = new FeatureReader(input, view._features);
            var features = new double[reader.Width];
            return (ref float value) =>
            {
                reader.Read(features);
                var score = 0.0;
                view._model.PredictInto(features.AsReadOnlyTensorSpan([1, features.Length]), new Span<double>(ref score));
                value = DataViews.ToSingle(score);
            };
        }
    }

    private sealed class Cursor(ScoredDataView view, DataViewRowCursor input, IEnumerable<DataViewSchema.Column> activeColumns)
        : DataViewRowCursor
    {
        private readonly Row _row = new(view, input, activeColumns);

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
