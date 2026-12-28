// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Rows with many zeros, and a pipeline fitted to them without ML.NET.</summary>
internal static class Example
{
    // More rows than two default batches, and not a multiple of one.
    public const int Rows = (2 * DataViewBatchReader.DefaultBatchRows) + 89;
    public const int Width = 12;

    /// <summary>The features as Single, so that both libraries can hold them exactly.</summary>
    public static float[][] Features { get; } = [.. Enumerable.Range(0, Rows).Select(row =>
        Enumerable.Range(0, Width).Select(slot => ((row * 7) + (slot * 5)) % 11 < 8 ? 0 : (((row * 31) + (slot * 17)) % 23) - 9.7f)
            .ToArray())];

    public static float[] Labels { get; } =
        [.. Features.Select((row, index) => (3 * row[0]) - (2 * row[5]) + row[11] + (index % 5))];

    public static Tensor<double> Matrix { get; } = ToMatrix(Features);

    public static FittedPipeline<RidgeRegressionModel> Pipeline { get; } =
        Plan.Fit(Matrix, [.. Labels.Select(label => (double)label)], cancellationToken: TestContext.Current.CancellationToken);

    public static RegressionPipeline<RidgeRegressionModel> Plan => MachineLearning.Pipeline.Start(Transforms.Standardize())
        .Then(Regressors.Ridge(penalty: 2));

    public static double[] Scores => Pipeline.Predict(Matrix);

    public static Tensor<double> ToMatrix(float[][] rows) =>
        Tensor.Create([.. rows.SelectMany(row => row).Select(value => (double)value)], [rows.Length, rows[0].Length]);

    public static T[] Column<T>(IDataView view, string name) => [.. view.GetColumn<T>(name)];

    /// <summary>Copies each row, because <c>GetColumn</c> gives every row in the same buffer.</summary>
    public static T[][] Vectors<T>(IDataView view, string name) =>
        [.. view.GetColumn<VBuffer<T>>(name).Select(row => row.DenseValues().ToArray())];
}

/// <summary>A view that does not know its length, and that puts every row into the same two arrays, as ML.NET can.</summary>
internal sealed class ReusingView : IDataView
{
    // How often a row is sparse: never, always, or every second row.
    public const int Dense = 0;
    public const int Sparse = 1;
    public const int Alternating = 2;

    private readonly float[][] _rows;
    private readonly float[] _labels;
    private readonly int _sparseEvery;

    public ReusingView(float[][] rows, float[] labels, int sparseEvery, int width = Example.Width)
    {
        (_rows, _labels, _sparseEvery) = (rows, labels, sparseEvery);
        var schema = new DataViewSchema.Builder();
        schema.AddColumn("Features", new VectorDataViewType(NumberDataViewType.Single, width));
        schema.AddColumn("Label", NumberDataViewType.Single);
        schema.AddColumn("Unused", NumberDataViewType.Single);
        Schema = schema.ToSchema();
    }

    public int OpenCursors { get; private set; }

    public int RowsRead { get; private set; }

    /// <summary>The columns that the last cursor was asked for.</summary>
    public string[] Requested { get; private set; } = [];

    public Action<int>? OnRow { get; init; }

    public bool CanShuffle => false;

    public DataViewSchema Schema { get; }

    public long? GetRowCount() => null;

    public DataViewRowCursor GetRowCursor(IEnumerable<DataViewSchema.Column> columnsNeeded, Random? rand = null)
    {
        Requested = [.. columnsNeeded.Select(column => column.Name)];
        OpenCursors++;
        return new Cursor(this);
    }

    public DataViewRowCursor[] GetRowCursorSet(IEnumerable<DataViewSchema.Column> columnsNeeded, int n, Random? rand = null) =>
        throw new NotSupportedException();

    private sealed class Cursor(ReusingView view) : DataViewRowCursor
    {
        private readonly float[] _values = new float[Example.Width];
        private readonly int[] _slots = new int[Example.Width];
        private int _count;
        private int _row = -1;
        private bool _disposed;

        public override DataViewSchema Schema => view.Schema;

        public override long Position => _row;

        public override long Batch => 0;

        public override bool MoveNext()
        {
            if (++_row >= view._rows.Length)
            {
                _row = -1;
                return false;
            }

            view.RowsRead++;
            view.OnRow?.Invoke(_row);

            // Leave values behind that a reader must not use.
            Array.Fill(_values, float.NaN);
            _count = 0;
            var row = view._rows[_row];
            for (var slot = 0; slot < row.Length; slot++)
            {
                if (!IsSparse || row[slot] != 0)
                {
                    _slots[_count] = slot;
                    _values[_count++] = row[slot];
                }
            }

            return true;
        }

        private bool IsSparse => view._sparseEvery != Dense && _row % view._sparseEvery == view._sparseEvery - 1;

        public override bool IsColumnActive(DataViewSchema.Column column) => view.Requested.Contains(column.Name);

        public override ValueGetter<TValue> GetGetter<TValue>(DataViewSchema.Column column)
        {
            Assert.True(IsColumnActive(column));
            Delegate getter = column.Name switch
            {
                "Features" => (ValueGetter<VBuffer<float>>)((ref VBuffer<float> value) => value = IsSparse
                    ? new VBuffer<float>(view._rows[_row].Length, _count, _values, _slots)
                    : new VBuffer<float>(view._rows[_row].Length, _values)),
                _ => (ValueGetter<float>)((ref float value) => value = view._labels[_row]),
            };
            return (ValueGetter<TValue>)getter;
        }

        public override ValueGetter<DataViewRowId> GetIdGetter() =>
            (ref DataViewRowId value) => value = new DataViewRowId((ulong)(1000 + _row), 7);

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                view.OpenCursors--;
            }

            base.Dispose(disposing);
        }
    }
}
