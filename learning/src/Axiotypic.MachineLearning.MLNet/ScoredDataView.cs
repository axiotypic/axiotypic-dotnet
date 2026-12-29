// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Appends a regression prediction named <c>Score</c> to each row of an ML.NET view.</summary>
/// <remarks>
/// The view preserves input columns and row identifiers. It computes a prediction only when a caller
/// reads the score. Reading it twice scores the row twice. The input cursor stays on that row so the
/// caller can still read its other columns.
/// <para>ML.NET's regression evaluator expects Single labels and scores. This view leaves the label type
/// unchanged. Conversion of the prediction to Single can round it and throws <see cref="OverflowException"/>
/// if a finite prediction would become infinite. To evaluate in double precision, pass the original targets
/// and the results of <see cref="DataViews.Predict"/> to <see cref="Metrics"/> in the same row order.</para>
/// <para>If the input already has a column named <c>Score</c>, the new column takes that name in lookups.
/// The old column is still available at its original index.</para>
/// </remarks>
public sealed class ScoredDataView : IDataView, IRowToRowMapper
{
    /// <summary>The name of the added single-precision prediction column.</summary>
    public const string ScoreName = "Score";

    private readonly IDataView? _input;
    private readonly IRegressionModel _model;
    private readonly DataViewSchema.Column _features;

    /// <summary>Checks the feature column and builds the output schema without reading any rows.</summary>
    /// <param name="input">The view to score. A label column is optional.</param>
    /// <param name="model">A fitted regression model that expects the supplied features in slot order.</param>
    /// <param name="features">Name of a fixed-length Single or Double vector column. Its width must match
    /// <see cref="IRegressionModel.FeatureCount"/>.</param>
    /// <exception cref="ArgumentNullException">The input, model or column name is null.</exception>
    /// <exception cref="ArgumentException">The feature column is missing or has the wrong type or width.</exception>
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

    /// <summary>Gets the schema of the original rows, before adding the score.</summary>
    public DataViewSchema InputSchema { get; }

    /// <summary>Gets the input columns in their original positions followed by the new <c>Score</c> column.</summary>
    public DataViewSchema Schema { get; }

    /// <summary>Gets the same columns as <see cref="Schema"/> when using this view as a row mapper.</summary>
    DataViewSchema IRowToRowMapper.OutputSchema => Schema;

    /// <summary>Gets whether the input view supports shuffling its rows.</summary>
    public bool CanShuffle => Input.CanShuffle;

    private IDataView Input => _input ?? throw new InvalidOperationException("This mapping has no rows of its own.");

    /// <summary>Asks the input view for its row count without scoring any rows.</summary>
    /// <returns>The input row count, or null when the count is unknown.</returns>
    public long? GetRowCount() => Input.GetRowCount();

    /// <summary>Opens a cursor that exposes just the requested output columns.</summary>
    /// <param name="columnsNeeded">Columns from <see cref="Schema"/> to make active on the cursor.</param>
    /// <param name="rand">Optional random generator passed to the input view for shuffling.</param>
    /// <returns>A cursor to advance with <c>MoveNext</c>. Dispose it even if you stop early.</returns>
    /// <remarks>
    /// Requesting only <c>Score</c> activates the feature vector on the input. To read the features yourself,
    /// also request them on the output. Use a <see cref="float"/> getter for the score. Calling that getter
    /// can throw <see cref="InvalidDataException"/> for a nonfinite feature or a row of the wrong length, or
    /// <see cref="OverflowException"/> for a prediction outside the supported range.
    /// </remarks>
    public DataViewRowCursor GetRowCursor(IEnumerable<DataViewSchema.Column> columnsNeeded, Random? rand = null)
    {
        DataViewSchema.Column[] needed = [.. columnsNeeded];
        return new Cursor(this, Input.GetRowCursor(GetDependencies(needed), rand), needed);
    }

    /// <summary>Opens one cursor for the entire view, even when more are requested.</summary>
    /// <param name="columnsNeeded">Columns from <see cref="Schema"/> to make active.</param>
    /// <param name="n">Requested cursor count. This view always supplies one.</param>
    /// <param name="rand">Optional random generator passed to the input view for shuffling.</param>
    /// <returns>A one-element array. Dispose the cursor after use.</returns>
    public DataViewRowCursor[] GetRowCursorSet(IEnumerable<DataViewSchema.Column> columnsNeeded, int n, Random? rand = null)
    {
#pragma warning disable CA2000 // The caller disposes each cursor in the array.
        var cursor = GetRowCursor(columnsNeeded, rand);
#pragma warning restore CA2000
        return [cursor];
    }

    /// <summary>Finds the input columns required to produce the requested outputs.</summary>
    /// <param name="dependingColumns">The columns to read from <see cref="Schema"/>.</param>
    /// <returns>Each required input column once. The added score needs only the feature vector.
    /// Each original column needs its counterpart at the same index in <see cref="InputSchema"/>.</returns>
    public IEnumerable<DataViewSchema.Column> GetDependencies(IEnumerable<DataViewSchema.Column> dependingColumns) =>
        dependingColumns.Select(column => IsScore(column) ? _features : InputSchema[column.Index]).DistinctBy(column => column.Index);

    /// <summary>Wraps an input row so a caller can read its columns and the model's score.</summary>
    /// <param name="input">A row with the dependencies from <see cref="GetDependencies"/> active.</param>
    /// <param name="activeColumns">The columns from <see cref="Schema"/> to expose on the result.</param>
    /// <returns>A row that follows the input's current position. Disposing it also disposes the input row.</returns>
    /// <exception cref="ArgumentNullException">The input row is null.</exception>
    /// <exception cref="ArgumentException">The input row does not use the exact <see cref="InputSchema"/>
    /// instance supplied to this mapper, even if the column names and types match.</exception>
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
