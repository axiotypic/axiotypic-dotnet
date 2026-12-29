// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

public sealed class DataViewTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AMatrixKeepsItsValuesAndNamesBothWays()
    {
        double[] values = [0.1, double.MaxValue, 0, -0.0, double.Epsilon, 3];
        var view = DataViews.FromMatrix(Tensor.Create(values, [3, 2]), [1.5, -2, 0.1], ["size", "age"]);

        using var reader = new DataViewBatchReader(view, label: "Label", cancellationToken: Token);
        Assert.True(reader.Read());
        var read = new double[6];
        reader.Features.FlattenTo(read);
        Assert.Equal(values.Select(BitConverter.DoubleToInt64Bits), read.Select(BitConverter.DoubleToInt64Bits));
        Assert.Equal([1.5, -2, 0.1f], reader.Labels.ToArray());
        Assert.False(reader.Read());
        Assert.False(reader.Read());

        VBuffer<ReadOnlyMemory<char>> names = default;
        view.Schema["Features"].GetSlotNames(ref names);
        Assert.Equal(["size", "age"], names.DenseValues().Select(name => name.ToString()));
    }

    [Fact]
    public void AViewOwnsItsData()
    {
        var matrix = Tensor.Create<double>([1, 2, 3, 4], [2, 2]);
        double[] labels = [5, 6];
        var view = DataViews.FromMatrix(matrix, labels);
        matrix[0, 0] = 9;
        labels[0] = 9;

        // A caller may change the buffer that a getter filled, and pass it back.
        using (var cursor = view.GetRowCursor(view.Schema))
        {
            var getter = cursor.GetGetter<VBuffer<double>>(view.Schema["Features"]);
            VBuffer<double> buffer = default;
            Assert.Throws<InvalidOperationException>(() => getter(ref buffer));
            Assert.True(cursor.MoveNext());
            getter(ref buffer);
            VBufferEditor.CreateFromBuffer(ref buffer).Values.Fill(-1);
        }

        Assert.Equal([[1, 2], [3, 4]], Example.Vectors<double>(view, "Features"));
        Assert.Equal([5, 6], Example.Column<float>(view, "Label"));
    }

    [Fact]
    public void AReaderGivesBoundedBatches()
    {
        var view = new ReusingView(Example.Features, Example.Labels, ReusingView.Alternating);
        using var reader = new DataViewBatchReader(view, label: "Label", batchRows: 100, cancellationToken: Token);
        List<int> counts = [];
        List<double> labels = [];
        while (reader.Read())
        {
            counts.Add(reader.RowCount);
            labels.AddRange(reader.Labels);
            Assert.Equal(labels.Count, view.RowsRead);
        }

        Assert.Equal([100, 100, 100, 100, 100, 100, 1], counts);
        Assert.Equal(Example.Labels.Select(label => (double)label), labels);
    }

    [Fact]
    public void CancellationStopsBetweenRows()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var view = new ReusingView(Example.Features, Example.Labels, ReusingView.Dense)
        {
            OnRow = row =>
            {
                if (row == 10)
                {
                    source.Cancel();
                }
            },
        };

        Assert.Throws<OperationCanceledException>(() => Example.Pipeline.Predict(view, cancellationToken: source.Token));
        Assert.Equal((11, 0), (view.RowsRead, view.OpenCursors));
        Assert.Throws<OperationCanceledException>(() => Example.Plan.Fit(view, cancellationToken: source.Token));
        Assert.Equal((11, 0), (view.RowsRead, view.OpenCursors));
    }

    [Fact]
    public void AMissingValueNamesItsRowAndSlot()
    {
        float[][] rows = [.. Example.Features.Select(row => (float[])row.Clone())];
        rows[300][4] = float.NaN;
        var view = new ReusingView(rows, Example.Labels, ReusingView.Sparse);

        var error = Assert.Throws<InvalidDataException>(() => Example.Pipeline.Predict(view, cancellationToken: Token));
        Assert.Contains("Slot 4 of column 'Features' at row 300", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<InvalidDataException>(
            () => Example.Column<float>(new ScoredDataView(view, Example.Pipeline), "Score"));
        Assert.Contains("at row 300", error.Message, StringComparison.Ordinal);

        float[] labels = [.. Example.Labels];
        labels[5] = float.PositiveInfinity;
        error = Assert.Throws<InvalidDataException>(
            () => Example.Plan.Fit(new ReusingView(Example.Features, labels, ReusingView.Dense), cancellationToken: Token));
        Assert.Contains("'Label' at row 5", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, view.OpenCursors);
    }

    [Fact]
    public void ARowOfTheWrongLengthIsRefused()
    {
        float[][] rows = [Example.Features[0], [1, 2, 3]];
        var view = new ReusingView(rows, [0, 0], ReusingView.Dense);

        Assert.Throws<InvalidDataException>(() => Example.Pipeline.Predict(view, cancellationToken: Token));
    }

    [Fact]
    public void PredictionChecksTheWidthBeforeAllocatingABatch()
    {
        const int width = 1 << 24;
        var view = new ArrayDataView(DataViewBatchReader.DefaultBatchRows,
        [
            ArrayColumn.Create("Features", new VectorDataViewType(NumberDataViewType.Double, width),
                (int _, ref VBuffer<double> _) => throw new InvalidOperationException()),
        ]);

        Assert.Throws<ArgumentException>("features", () => Example.Pipeline.Predict(view, cancellationToken: Token));
    }

    [Fact]
    public void AColumnOfTheWrongTypeIsRefusedBeforeTheFirstRow()
    {
        var context = new MLContext(seed: 1);
        var view = context.Data.LoadFromEnumerable([new Typed()]);
        var keyed = context.Transforms.Conversion.MapValueToKey("Key", nameof(Typed.Text))
            .Append(context.Transforms.Conversion.MapValueToKey("KeyVector", nameof(Typed.Words))).Fit(view).Transform(view);

        foreach (var name in (string[])["Absent", nameof(Typed.Scalar), nameof(Typed.Integers), nameof(Typed.Unbounded), "KeyVector"])
        {
            Assert.Throws<ArgumentException>("features", () => new DataViewBatchReader(keyed, name, cancellationToken: Token));
        }

        foreach (var name in (string[])["Absent", nameof(Typed.Text), nameof(Typed.Two), "Key"])
        {
            Assert.Throws<ArgumentException>("label",
                () => new DataViewBatchReader(keyed, nameof(Typed.Two), name, cancellationToken: Token));
        }

        // A key is a number, so the reason needs to be clear.
        var error = Assert.Throws<ArgumentException>(() => new DataViewBatchReader(keyed, "KeyVector", cancellationToken: Token));
        Assert.Contains("categories", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>(
            () => new DataViewBatchReader(keyed, nameof(Typed.Two), "Key", cancellationToken: Token));
        Assert.Contains("categories", error.Message, StringComparison.Ordinal);

        // The width is part of the type.
        Assert.Throws<ArgumentException>(() => Example.Pipeline.Predict(keyed, nameof(Typed.Two), cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => new ScoredDataView(keyed, Example.Pipeline, nameof(Typed.Two)));
    }

    private sealed class Typed
    {
        public float Scalar { get; set; }

        public string Text { get; set; } = "a";

        [VectorType(2)]
        public string[] Words { get; set; } = ["a", "b"];

        [VectorType(2)]
        public float[] Two { get; set; } = [1, 2];

        [VectorType(2)]
        public int[] Integers { get; set; } = [1, 2];

        public float[] Unbounded { get; set; } = [1, 2];
    }
}
