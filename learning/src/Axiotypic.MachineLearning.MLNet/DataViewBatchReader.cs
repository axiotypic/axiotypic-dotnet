// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Microsoft.ML;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Reads an ML.NET view through one cursor into reusable batches of double-precision values.</summary>
/// <remarks>
/// Call <see cref="Read"/> in a loop and consume <see cref="Features"/> and <see cref="Labels"/> before
/// the next call. Both refer to the reader's buffers. Copy any data you need to keep. Dispose the reader
/// to release the cursor, including when you leave the loop early.
/// <para>Each row becomes a dense vector. A sparse vector that stores only 7 in slot 1 of three slots
/// becomes <c>[0, 7, 0]</c>. An explicit NaN is an error, even when a model accepts missing values.</para>
/// </remarks>
/// <example>
/// Request the labels explicitly. With a limit of two rows, the last batch contains just one row.
/// <code>
/// using System.Collections.Generic;
/// using System.Numerics.Tensors;
/// using Axiotypic.MachineLearning.MLNet;
///
/// var x = Tensor.Create&lt;double&gt;([1, 2, 3], [3, 1]);
/// var view = DataViews.FromMatrix(x, [3, 5, 7]);
/// using var reader = new DataViewBatchReader(view, label: "Label", batchRows: 2);
/// var sizes = new List&lt;int&gt;();
/// double total = 0;
/// while (reader.Read())
/// {
///     sizes.Add(reader.RowCount);
///     foreach (var label in reader.Labels)
///     {
///         total += label;
///     }
/// }
/// // sizes contains 2 and 1. The total is 15.
/// </code>
/// </example>
public sealed class DataViewBatchReader : IDisposable
{
    /// <summary>The default maximum of 256 rows per batch.</summary>
    public const int DefaultBatchRows = 256;

    private readonly CancellationToken _cancellationToken;
    private readonly DataViewRowCursor _cursor;
    private readonly FeatureReader _reader;
    private readonly Func<double>? _label;
    private readonly double[] _features;
    private readonly double[] _labels;
    private readonly int _batchRows;
    private bool _finished;

    /// <summary>Checks the column types and opens a cursor without advancing to the first row.</summary>
    /// <param name="view">The input view. Its row count can be unknown.</param>
    /// <param name="features">Name of a fixed-length Single or Double vector column.</param>
    /// <param name="label">Name of a scalar Single or Double column, or null to read only features,
    /// even if the view contains a column named <c>Label</c>.</param>
    /// <param name="batchRows">Positive maximum number of rows in a batch.</param>
    /// <param name="cancellationToken">Checked when opening the reader and before advancing the cursor.
    /// An operation in progress can delay cancellation.</param>
    /// <exception cref="ArgumentNullException">The view or feature column name is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="batchRows"/> is less than one.</exception>
    /// <exception cref="ArgumentException">A requested column is missing, has the wrong type or holds keys.</exception>
    /// <exception cref="OverflowException">The feature buffer exceeds <see cref="int.MaxValue"/> elements.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was already requested.</exception>
    public DataViewBatchReader(IDataView view, string features = "Features", string? label = null,
        int batchRows = DefaultBatchRows, CancellationToken cancellationToken = default)
        : this(view, features, label, batchRows, null, cancellationToken)
    {
    }

    internal DataViewBatchReader(IDataView view, string features, string? label, int batchRows, IRegressionModel? model,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchRows);
        cancellationToken.ThrowIfCancellationRequested();
        var featureColumn = Columns.Find(view.Schema, features);
        FeatureCount = FeatureReader.CheckWidth(featureColumn);
        if (model is not null)
        {
            DataViews.CheckWidth(model, FeatureCount, features);
        }

        List<DataViewSchema.Column> active = [featureColumn];
        if (label is not null)
        {
            var labelColumn = Columns.Find(view.Schema, label);
            Columns.CheckNumber(labelColumn, nameof(label));
            active.Add(labelColumn);
        }

        // Many views do not know how many rows they have. The number only makes the buffer smaller.
        _batchRows = (int)Math.Clamp(view.GetRowCount() ?? batchRows, 1, batchRows);
        _features = new double[checked(_batchRows * FeatureCount)];
        _labels = new double[label is null ? 0 : _batchRows];
        _cancellationToken = cancellationToken;
        _cursor = view.GetRowCursor(active);
        try
        {
            _reader = new FeatureReader(_cursor, featureColumn);
            _label = label is null ? null : Columns.Number(_cursor, active[1]);
        }
        catch
        {
            _cursor.Dispose();
            throw;
        }
    }

    /// <summary>Gets the fixed number of feature slots in each row, available before the first read.</summary>
    public int FeatureCount { get; }

    /// <summary>Gets the batch size, zero before the first read and after <see cref="Read"/> returns false.</summary>
    public int RowCount { get; private set; }

    /// <summary>Gets the current batch as a borrowed matrix of shape <c>[RowCount, FeatureCount]</c>.</summary>
    /// <remarks>Entry <c>[i, j]</c> is slot <c>j</c> of row <c>i</c> within this batch. Both indices start at zero.
    /// The next call to <see cref="Read"/> can overwrite the values.</remarks>
    public ReadOnlyTensorSpan<double> Features =>
        new(_features, [RowCount, FeatureCount]);

    /// <summary>Gets one target per current row, or an empty span if no label column was requested.</summary>
    /// <remarks>The labels follow the same row order as <see cref="Features"/>. The next call to
    /// <see cref="Read"/> can overwrite them.</remarks>
    public ReadOnlySpan<double> Labels => _label is null ? default : _labels.AsSpan(0, RowCount);

    /// <summary>Fills the buffers with the next batch in cursor order.</summary>
    /// <returns>True if the batch contains at least one row. The last batch may be short.
    /// Once the cursor is exhausted, further calls return false.</returns>
    /// <remarks>If a read throws, dispose the reader. The cursor may already have advanced past part
    /// of a batch, so retrying can skip rows.</remarks>
    /// <exception cref="InvalidDataException">A feature or requested label is NaN or infinite, or a row's
    /// vector length differs from <see cref="FeatureCount"/>.</exception>
    /// <exception cref="OperationCanceledException">The supplied token signaled cancellation.</exception>
    public bool Read()
    {
        RowCount = 0;
        while (RowCount < _batchRows && !_finished)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (!_cursor.MoveNext())
            {
                _finished = true;
                break;
            }

            _reader.Read(_features.AsSpan(RowCount * FeatureCount, FeatureCount));
            if (_label is not null)
            {
                _labels[RowCount] = _label();
            }

            RowCount++;
        }

        return RowCount > 0;
    }

    /// <summary>Releases the cursor opened by this reader.</summary>
    public void Dispose() => _cursor.Dispose();
}
