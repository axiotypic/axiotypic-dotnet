// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The tensor-span views of a series: one-dimensional, shaped by lengths, and shaped by lengths
/// and strides, for the read-only and the writable form.
/// </summary>
public sealed class SeriesTensorSpanCoverageTests
{
    [Fact]
    public void AsReadOnlyTensorSpan_IsAOneDimensionalViewOfTheElements()
    {
        var series = Series.Create([1, 2, 3, 4, 5, 6]);

        var tensor = series.AsReadOnlyTensorSpan();

        Assert.Equal(1, tensor.Rank);
        Assert.Equal(6, tensor.FlattenedLength);
        Assert.Equal(6, tensor.Lengths[0]);
        Assert.Equal(1, tensor[0]);
        Assert.Equal(6, tensor[5]);

        // A view, not a copy.
        series[0] = 10;
        Assert.Equal(10, tensor[0]);
    }

    [Fact]
    public void AsReadOnlyTensorSpan_OfAReadOnlySeries()
    {
        var series = ReadOnlySeries.Create([1.5, 2.5, 3.5]);

        var tensor = series.AsReadOnlyTensorSpan();

        Assert.Equal(3, tensor.FlattenedLength);
        Assert.Equal(2.5, tensor[1]);
    }

    [Fact]
    public void AsReadOnlyTensorSpan_WithLengths_ShapesTheElementsRowByRow()
    {
        var series = Series.Create([1, 2, 3, 4, 5, 6]);

        var tensor = series.AsReadOnlyTensorSpan([2, 3]);

        Assert.Equal(2, tensor.Rank);
        Assert.Equal(6, tensor.FlattenedLength);
        Assert.Equal(2, tensor.Lengths[0]);
        Assert.Equal(3, tensor.Lengths[1]);
        Assert.Equal(1, tensor[0, 0]);
        Assert.Equal(3, tensor[0, 2]);
        Assert.Equal(4, tensor[1, 0]);
        Assert.Equal(6, tensor[1, 2]);
    }

    [Fact]
    public void AsReadOnlyTensorSpan_WithLengthsAndStrides_StepsThroughTheElements()
    {
        var series = Series.Create([1, 2, 3, 4, 5, 6]);

        // Three elements, two apart: 1, 3, 5.
        var everyOther = series.AsReadOnlyTensorSpan([3], [2]);
        Assert.Equal(1, everyOther.Rank);
        Assert.Equal(3, everyOther.FlattenedLength);
        Assert.Equal(1, everyOther[0]);
        Assert.Equal(3, everyOther[1]);
        Assert.Equal(5, everyOther[2]);

        // Row-major strides give the same view as lengths alone.
        var rows = series.AsReadOnlyTensorSpan([2, 3], [3, 1]);
        Assert.Equal(4, rows[1, 0]);
        Assert.Equal(6, rows[1, 2]);
    }

    [Fact]
    public void AsReadOnlyTensorSpan_OfANullSeries_IsTheDefaultSpan()
    {
        IReadOnlySeries<int>? none = null;

        Assert.True(none.AsReadOnlyTensorSpan().IsEmpty);
        Assert.Equal(0, none.AsReadOnlyTensorSpan().FlattenedLength);
        Assert.True(none.AsReadOnlyTensorSpan([2, 3]).IsEmpty);
        Assert.True(none.AsReadOnlyTensorSpan([3], [2]).IsEmpty);
    }

    [Fact]
    public void AsReadOnlyTensorSpan_OfAnEmptySeries_IsEmpty()
    {
        Assert.True(Series.Create<int>(0).AsReadOnlyTensorSpan().IsEmpty);
        Assert.True(Series.Create<int>(0).AsTensorSpan().IsEmpty);
    }

    [Fact]
    public void AsTensorSpan_WritesThroughToTheSeries()
    {
        var series = Series.Create([1, 2, 3, 4, 5, 6]);

        var tensor = series.AsTensorSpan();
        tensor[1] = 20;

        Assert.Equal(1, tensor.Rank);
        Assert.Equal(6, tensor.FlattenedLength);
        Assert.Equal(20, series[1]);
    }

    [Fact]
    public void AsTensorSpan_WithLengths_WritesThroughToTheSeries()
    {
        var series = Series.Create([1, 2, 3, 4, 5, 6]);

        var tensor = series.AsTensorSpan([3, 2]);
        tensor[2, 1] = 60;
        tensor[1, 0] = 30;

        Assert.Equal(2, tensor.Rank);
        Assert.Equal(3, tensor.Lengths[0]);
        Assert.Equal(2, tensor.Lengths[1]);
        Assert.Equal([1, 2, 30, 4, 5, 60], series.ToArray());
    }

    [Fact]
    public void AsTensorSpan_WithLengthsAndStrides_WritesThroughToTheSeries()
    {
        var series = Series.Create([1, 2, 3, 4, 5, 6]);

        var everyOther = series.AsTensorSpan([3], [2]);
        everyOther[0] = 10;
        everyOther[2] = 50;

        Assert.Equal(3, everyOther.FlattenedLength);
        Assert.Equal(3, everyOther[1]);
        Assert.Equal([10, 2, 3, 4, 50, 6], series.ToArray());
    }

    [Fact]
    public void AsTensorSpan_OfANullSeries_IsTheDefaultSpan()
    {
        ISeries<int>? none = null;

        Assert.True(none.AsTensorSpan().IsEmpty);
        Assert.Equal(0, none.AsTensorSpan().FlattenedLength);
        Assert.True(none.AsTensorSpan([2, 3]).IsEmpty);
        Assert.True(none.AsTensorSpan([3], [2]).IsEmpty);
    }
}
