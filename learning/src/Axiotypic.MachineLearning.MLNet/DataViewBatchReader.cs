// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Microsoft.ML;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Reads a view through one cursor, a bounded number of rows at a time.</summary>
/// <remarks>The reader has one buffer, so <see cref="Read"/> replaces the rows of the batch before.</remarks>
public sealed class DataViewBatchReader : IDisposable
{
    /// <summary>The number of rows in a batch unless the caller chooses another.</summary>
    public const int DefaultBatchRows = 256;

    private readonly CancellationToken _cancellationToken;
    private readonly DataViewRowCursor _cursor;
    private readonly FeatureReader _reader;
    private readonly Func<double>? _label;
    private readonly double[] _features;
    private readonly double[] _labels;
    private readonly int _batchRows;
    private bool _finished;

    /// <summary>Opens a cursor on the columns that the reader needs, and no others.</summary>
    /// <param name="view">The view to read.</param>
    /// <param name="features">A column of Single or Double vectors with a fixed length.</param>
    /// <param name="label">A column of Single or Double numbers, or null to read only features.</param>
    /// <param name="batchRows">The largest number of rows to hold at once.</param>
    /// <param name="cancellationToken">Checked before each row. A cursor has no token, so one slow row can delay it.</param>
    /// <exception cref="ArgumentException">A column is absent or has another type.</exception>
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

    /// <summary>The number of features in each row.</summary>
    public int FeatureCount { get; }

    /// <summary>The number of rows in the current batch.</summary>
    public int RowCount { get; private set; }

    /// <summary>The features of the current batch, one row after another. The next read overwrites them.</summary>
    public ReadOnlyTensorSpan<double> Features =>
        new(_features, [RowCount, FeatureCount]);

    /// <summary>The labels of the current batch, or nothing if the reader has no label. The next read overwrites them.</summary>
    public ReadOnlySpan<double> Labels => _label is null ? default : _labels.AsSpan(0, RowCount);

    /// <summary>Reads the next batch. Only the last one can have fewer rows than the others.</summary>
    /// <remarks>After an exception, dispose the reader. Another read would go on after the bad row.</remarks>
    /// <returns>False if no rows remain.</returns>
    /// <exception cref="InvalidDataException">A value is missing or infinite, or a row has the wrong length.</exception>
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

    /// <inheritdoc/>
    public void Dispose() => _cursor.Dispose();
}
