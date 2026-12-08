// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class DataPointCollectionExtensionsTests
{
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
