// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public class DataPointCollectionExtensionsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void TensorMaterialization_UsesEnumeratedCountWhenCountChanges(int reportedCount)
    {
        var points = new Points(reportedCount);
        var flat = new int[4];
        var tensor = points.ToTensor();
        Assert.Equal(2, tensor.Lengths[0]);
        tensor.FlattenTo(flat);
        Assert.Equal([1, 2, 3, 4], flat);

        var span = points.ToTensorSpan();
        Assert.Equal(2, span.Lengths[0]);
        Assert.Equal(4, span[1, 1]);
    }

    [Fact]
    public void TensorMaterialization_RejectsAnUnrepresentableCoordinateCount()
    {
        var points = new Points(int.MaxValue);
        _ = Assert.Throws<OverflowException>(() => points.ToTensor());
    }

    private sealed class Points(int count) : IReadOnlyCollection<DataPoint<int>>
    {
        public int Count => count;

        public IEnumerator<DataPoint<int>> GetEnumerator()
        {
            yield return new(1, 2);
            yield return new(3, 4);
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void ToTensorSpan()
    {
        var x = new[] { 1, 2, 3 };
        var y = new[] { 4, 5, 6 };

        var points = DataPoint.CreateRange(x, y).ToArray();

        Assert.Equal(3, points.Length);

        var ts = points.ToTensorSpan();

        Assert.Equal(3, ts.Lengths[0]);
        Assert.Equal(2, ts.Lengths[1]);

        var flat = new int[(int)ts.FlattenedLength];
        ts.FlattenTo(flat);

        Assert.Equal([1, 4, 2, 5, 3, 6], flat);
    }

    [Fact]
    public void ToTensorSpan_EmptySource_ReturnsZeroRowsTwoColumns()
    {
        var ts = Array.Empty<DataPoint<int>>().ToTensorSpan();

        Assert.Equal(0, ts.Lengths[0]);
        Assert.Equal(2, ts.Lengths[1]);
        Assert.Equal(0, ts.FlattenedLength);
    }

    [Fact]
    public void ToTensorSpan_EnumeratesSourceOnce()
    {
        var enumerated = false;

        IEnumerable<DataPoint<int>> Source()
        {
            if (enumerated)
            {
                throw new InvalidOperationException("Source was enumerated more than once.");
            }

            enumerated = true;

            yield return new DataPoint<int>(1, 4);
            yield return new DataPoint<int>(2, 5);
        }

        var ts = Source().ToTensorSpan();
        var flat = new int[(int)ts.FlattenedLength];
        ts.FlattenTo(flat);

        Assert.Equal([1, 4, 2, 5], flat);
    }

    [Fact]
    public void ToTensor()
    {
        var x = new[] { 1, 2, 3 };
        var y = new[] { 4, 5, 6 };

        var points = DataPoint.CreateRange(x, y).ToArray();

        Assert.Equal(3, points.Length);

        var tensor = points.ToTensor();

        Assert.Equal(3, tensor.Lengths[0]);
        Assert.Equal(2, tensor.Lengths[1]);

        var flat = new int[(int)tensor.FlattenedLength];
        tensor.FlattenTo(flat);

        Assert.Equal([1, 4, 2, 5, 3, 6], flat);
    }

    [Fact]
    public void ToTensor_EmptySource_ReturnsZeroRowsTwoColumns()
    {
        var tensor = Array.Empty<DataPoint<int>>().ToTensor();

        Assert.Equal(0, tensor.Lengths[0]);
        Assert.Equal(2, tensor.Lengths[1]);
        Assert.Equal(0, tensor.FlattenedLength);
    }

    [Fact]
    public void ToTensor_EnumeratesSourceOnce()
    {
        var enumerated = false;

        IEnumerable<DataPoint<int>> Source()
        {
            if (enumerated)
            {
                throw new InvalidOperationException("Source was enumerated more than once.");
            }

            enumerated = true;

            yield return new DataPoint<int>(1, 4);
            yield return new DataPoint<int>(2, 5);
        }

        var tensor = Source().ToTensor();
        var flat = new int[(int)tensor.FlattenedLength];
        tensor.FlattenTo(flat);

        Assert.Equal([1, 4, 2, 5], flat);
    }
}
