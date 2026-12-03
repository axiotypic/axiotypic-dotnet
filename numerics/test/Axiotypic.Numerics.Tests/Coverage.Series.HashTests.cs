// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Hashing of <see cref="Series{T}"/> and <see cref="ReadOnlySeries{T}"/>. Equality compares the
/// name and the elements, which can change after a series goes into a hash set or dictionary, so
/// the hash uses only the element type and length, which cannot.
/// </summary>
public sealed class SeriesHashTests
{
    [Fact]
    public void AWriteThroughTheIndexer_LeavesTheSeriesFindable()
    {
        Series<int> series = [1, 2, 3];
        HashSet<Series<int>> set = [series];
        var dictionary = new Dictionary<Series<int>, string> { [series] = "value" };
        var hash = series.GetHashCode();

        series[0] = 9;

        Assert.Equal(hash, series.GetHashCode());
        Assert.Contains(series, set);
        Assert.Equal("value", dictionary[series]);
    }

    [Fact]
    public void AWriteToTheWrappedArrayOrTheSpan_LeavesTheSeriesFindable()
    {
        int[] values = [1, 2, 3];
        var series = Series.Create(values);
        HashSet<Series<int>> set = [series];
        var hash = series.GetHashCode();

        values[1] = 20;
        series.AsSpan()[2] = 30;

        Assert.Equal([1, 20, 30], series.ToArray());
        Assert.Equal(hash, series.GetHashCode());
        Assert.Contains(series, set);
    }

    [Fact]
    public void ARename_LeavesTheSeriesFindable()
    {
        var series = Series.Create([1, 2, 3], "before");
        HashSet<Series<int>> set = [series];
        var hash = series.GetHashCode();

        series.Name = "after";

        Assert.Equal(hash, series.GetHashCode());
        Assert.Contains(series, set);
    }

    [Fact]
    public void AReadOnlyView_StaysFindable_WhenItsStorageChanges()
    {
        int[] values = [1, 2, 3];
        var view = ReadOnlySeries.Create(values, "view");
        var source = Series.Create([4, 5, 6]);
        var sourceView = source.AsReadOnly();
        HashSet<ReadOnlySeries<int>> set = [view, sourceView];
        var hash = view.GetHashCode();

        values[0] = 10;
        source[0] = 40;

        Assert.Equal(hash, view.GetHashCode());
        Assert.Contains(view, set);
        Assert.Contains(sourceView, set);
    }

    [Fact]
    public void EqualSeries_HashAlike_InEitherForm()
    {
        var series = Series.Create([1.5, double.NaN, 0.0], "s");
        var copy = Series.Create([1.5, double.NaN, -0.0], "s");
        var readOnly = ReadOnlySeries.Create([1.5, double.NaN, 0.0], "s");

        // Element equality is IEquatable<double>.Equals: two NaNs are equal, and so are 0 and -0.
        Assert.True(series.Equals(copy));
        Assert.True(series.Equals(readOnly));
        Assert.True(readOnly.Equals(series));
        Assert.Equal(series.GetHashCode(), copy.GetHashCode());
        Assert.Equal(series.GetHashCode(), readOnly.GetHashCode());
        Assert.Equal(series.GetHashCode(), series.AsReadOnly().GetHashCode());
    }

    [Fact]
    public void AHashSet_KeepsUnequalSeriesOfTheSameLengthApart()
    {
        // They share a hash code, so the set tells them apart by equality.
        Series<int> first = [1, 2, 3];
        Series<int> second = [3, 2, 1];
        var renamed = Series.Create([1, 2, 3], "renamed");

        HashSet<Series<int>> set = [first, second, renamed, Series.Create([1, 2, 3])];

        Assert.Equal(3, set.Count);
        Assert.Contains(Series.Create([3, 2, 1]), set);
        Assert.DoesNotContain(Series.Create([3, 2, 2]), set);
    }

    [Fact]
    public void AnEmptySeries_HasAHashCode()
    {
        Assert.Equal(new Series<int>(0).GetHashCode(), ReadOnlySeries<int>.Empty.GetHashCode());
    }
}
