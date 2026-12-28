// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics;

public sealed class TensorInteropTests
{
    [Fact]
    public void EmptySeriesRetainTheirShapeRegardlessOfBackingStorage()
    {
        var mutable = Series.Create<int>(Memory<int>.Empty);
        Assert.Equal(1, mutable.AsTensorSpan().Rank);
        Assert.True(mutable.AsTensorSpan([0, 2]).Lengths.SequenceEqual([0, 2]));
        Assert.True(mutable.AsTensorSpan([2, 0], [0, 0]).Lengths.SequenceEqual([2, 0]));

        IReadOnlySeries<int>[] samples = [mutable, Series.Create<int>(0), ReadOnlySeries<int>.Empty];
        foreach (var sample in samples)
        {
            Assert.True(sample.AsReadOnlyTensorSpan().Lengths.SequenceEqual([0]));
            Assert.True(sample.AsReadOnlyTensorSpan([0, 2]).Lengths.SequenceEqual([0, 2]));
            Assert.True(sample.AsReadOnlyTensorSpan([2, 0], [0, 0]).Lengths.SequenceEqual([2, 0]));
        }

        IReadOnlySeries<int>? none = null;
        Assert.Equal(0, none.AsReadOnlyTensorSpan().Rank);
        _ = Assert.ThrowsAny<ArgumentException>(() => mutable.AsTensorSpan([1]));
    }

    [Fact]
    public void SeriesFactoriesCopyLogicalElementsAndCheckCategories()
    {
        int[] values = [1, 99, 2, 99, 3];
        var source = values.AsTensorSpan([3], [2]);
        var mutable = Series.Create(source, "sample", CategorySet.CreateOrdered(1, 2, 3));
        var readOnly = ReadOnlySeries.Create(source.AsReadOnlyTensorSpan(), "sample");
        values[0] = 10;
        mutable[1] = 1;
        Assert.Equal("sample", mutable.Name);
        Assert.True(mutable.IsOrdinal);
        Assert.Equal([1, 1, 3], mutable.ToArray());
        Assert.Equal([1, 2, 3], readOnly.ToArray());
        Assert.Equal(2, values[2]);
        _ = Assert.Throws<NumericsArgumentException>(() =>
            Series.Create(values.AsReadOnlyTensorSpan([3], [2]), categories: CategorySet.CreateOrdered(1, 2, 3)));
        _ = Assert.Throws<NumericsArgumentException>(() => ReadOnlySeries.Create(values.AsTensorSpan([1, 5])));
    }

    [Fact]
    public void MatrixViewsShareStorageAndCopiesKeepLogicalRows()
    {
        int[] data = [1, 2, 3, 4, 5, 6];
        var source = data.AsTensorSpan([3, 2], [1, 3]);
        var matrix = Matrix.Create(source);
        Assert.True(matrix.TryAsTensorSpan(out var view));
        Assert.True(matrix.TryAsReadOnlyTensorSpan(out var read));
        Assert.True(view.Lengths.SequenceEqual([3, 2]));
        Assert.True(matrix.RowSpan(0).SequenceEqual([1, 4]));
        Assert.True(matrix.RowSpan(2).SequenceEqual([3, 6]));
        view[1, 1] = 50;
        Assert.Equal(50, read[1, 1]);
        Assert.Equal(50, matrix[1, 1]);
        Assert.Equal(5, data[4]);
        matrix[1, 0] = 20;
        Assert.Equal(20, view[1, 0]);
        matrix.AsTensorSpan()[2, 0] = 30;
        Assert.Equal(30, matrix[2, 0]);
        Assert.Equal(30, matrix.AsReadOnlyTensorSpan()[2, 0]);
        Assert.Equal(30, ((ReadOnlyNumericMatrix<int>)matrix).AsReadOnlyTensorSpan()[2, 0]);
        _ = Assert.Throws<NumericsArgumentException>(() => Matrix.Create(data.AsReadOnlyTensorSpan()));
    }

    [Fact]
    public void EmptyMatricesPreserveDimensionsAndPaddedMatricesDeclineFlatViews()
    {
        Assert.True(NumericMatrix<int>.Empty.TryAsTensorSpan(out var empty));
        Assert.True(empty.Lengths.SequenceEqual([0, 0]));
        Assert.Equal(NumericMatrix<int>.Empty, Matrix.Create(empty));
        var matrix = Matrix.Create(Array.Empty<int>().AsReadOnlyTensorSpan([0, 2]));
        Assert.True(matrix.TryAsReadOnlyTensorSpan(out var read));
        Assert.True(read.Lengths.SequenceEqual([0, 2]));
        Assert.True(matrix.AsTensorSpan().Lengths.SequenceEqual([0, 2]));
        Assert.True(matrix.AsReadOnlyTensorSpan().Lengths.SequenceEqual([0, 2]));

        int[] data = [1, 2, 90, 3, 4, 91];
        var padded = new NumericMatrix<int>(new Memory2D<int>(data, 0, 2, 2, 1));
        Assert.False(padded.TryAsTensorSpan(out var view));
        Assert.True(view.IsEmpty);
        Assert.False(padded.TryAsReadOnlyTensorSpan(out _));
        _ = Assert.Throws<InvalidOperationException>(() => padded.AsTensorSpan().IsEmpty);
        _ = Assert.Throws<InvalidOperationException>(() => padded.AsReadOnlyTensorSpan().IsEmpty);
        _ = Assert.Throws<InvalidOperationException>(() =>
            ((ReadOnlyNumericMatrix<int>)padded).AsReadOnlyTensorSpan().IsEmpty);
        Assert.Equal(ChiSquaredTest.Independence(padded),
            ChiSquaredTest.Independence(data.AsTensorSpan([2, 2], [3, 1])));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IndependenceReadsTransposedCounts(bool correction)
    {
        // Transposing alone leaves this statistic unchanged. Padding makes an ignored stride visible.
        int[] data = [35, 3, -1, 12, 21];
        var counts = data.AsReadOnlyTensorSpan([2, 2], [1, 3]);
        var matrix = new NumericMatrix<int>([35, 12, 3, 21], 2, 2);
        Assert.Equal(ChiSquaredTest.Independence(matrix, correction), ChiSquaredTest.Independence(counts, correction));
        _ = Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.Independence(data.AsTensorSpan()));
    }

    [Fact]
    public void RegressionConsumesPointTensorsAndColumnMajorStorage()
    {
        DataPoint<int>[] points = [new(1, 2), new(3, 6), new(4, 8)];
        int[] x = [1, 3, 4];
        int[] y = [2, 6, 8];
        Assert.Equal(LinearRegression.Fit(x, y), LinearRegression.Fit(points.ToTensorSpan()));
        int[] padded = [-1, 1, 2, -1, 3, 6, -1, 4, 8];
        var pairs = padded.AsReadOnlyTensorSpan(1, [3, 2], [3, 1]);
        Assert.Equal(LinearRegression.Fit(x, y), LinearRegression.Fit(pairs));

        int[] columns = [.. x, .. y];
        var tensor = columns.AsReadOnlyTensorSpan([3, 2], [1, 3]);
        Assert.Equal(LinearRegression.Fit(x, y, includeIntercept: false),
            LinearRegression.Fit(tensor, includeIntercept: false));
        _ = Assert.Throws<NumericsArgumentException>(() => LinearRegression.Fit(columns.AsTensorSpan([2, 3])));
        _ = Assert.Throws<NumericsArgumentException>(() =>
            LinearRegression.Fit(Array.Empty<DataPoint<int>>().ToTensorSpan()));
    }
}
