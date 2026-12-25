// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;

namespace Axiotypic.Numerics;

/// <summary>
/// Who may write to the storage of a series. <see cref="SeriesStorageCoverageTests"/> pins which
/// construction paths share the caller's array and which copy it. These cover the rest of the
/// contract in the remarks of <see cref="Series{T}"/> and <see cref="ReadOnlySeries{T}"/>: the
/// <c>With</c> methods and frame views share storage, a write through the storage skips the
/// category check, and a series read from JSON owns its array.
/// </summary>
public sealed class SeriesOwnershipTests
{
    private static CategorySet<int> Categories(params int[] values)
    {
        return new CategorySet<int>(values);
    }

    private static ReadOnlyCategorySet<int> ReadOnlyCategories(params int[] values)
    {
        return new ReadOnlyCategorySet<int>((IEnumerable<int>)values);
    }

    [Fact]
    public void WithMethods_ShareTheStorage()
    {
        int[] values = [1, 2, 3];
        var series = Series.Create(values, "s");
        var readOnly = ReadOnlySeries.Create(values, "r");

        var derived = new[]
        {
            series.WithName("n").AsReadOnly(),
            series.WithCategories(Categories(1, 2, 3, 9)).AsReadOnly(),
            series.WithValueLabels(new ValueLabelCollection<int> { { 1, "one" } }).AsReadOnly(),
            readOnly.WithName("n"),
            readOnly.WithCategories(ReadOnlyCategories(1, 2, 3, 9)),
            readOnly.WithValueLabels(new ReadOnlyValueLabelCollection<int>([new ValueLabel<int>(1, "one")])),
        };

        values[0] = 9;

        Assert.All(derived, d => Assert.Equal(9, d[0]));
    }

    [Fact]
    public void AReadOnlyView_SeesEveryWriteToTheSeriesItCameFrom()
    {
        var series = Series.Create([1, 2, 3]);
        var view = series.AsReadOnly();
        ReadOnlySeries<int> converted = series;

        series[0] = 10;
        series.AsSpan()[1] = 20;
        series.AsMemory().Span[2] = 30;

        Assert.Equal([10, 20, 30], view.AsReadOnlySpan().ToArray());
        Assert.Equal([10, 20, 30], converted.AsReadOnlySpan().ToArray());
    }

    [Fact]
    public void AFrameView_SeesWritesToTheFramesColumns()
    {
        var column = Series.Create([1, 2, 3], "c");
        var frame = new DataFrame { column };
        var view = frame.AsReadOnly();

        column[1] = 20;

        var viewed = Assert.IsType<ReadOnlySeries<int>>(view[0]);
        Assert.Equal(20, viewed[1]);
    }

    [Fact]
    public void OnlyTheIndexer_ChecksAWriteAgainstTheCategories()
    {
        int[] values = [1, 2];
        var series = Series.Create(values, categories: Categories(1, 2));

        _ = Assert.Throws<NumericsArgumentException>(() => series[0] = 3);

        // A write through the storage is the writer's responsibility, as the remarks say.
        values[0] = 3;
        series.AsSpan()[1] = 4;

        Assert.Equal([3, 4], series.ToArray());
        Assert.DoesNotContain(series[0], (ISet<int>)series.Categories);
    }

    [Fact]
    public void AnUncheckedReadOnlyView_DiffersFromAReadOnlyViewOnlyInTheCheck()
    {
        int[] values = [1, 2];
        var labels = new ValueLabelCollection<int> { { 1, "one" } };
        var series = new Series<int>(values, "s", Categories(1, 2, 3), labels);

        ReadOnlySeries<int>[] views = [series.AsReadOnly(), Assert.IsType<ReadOnlySeries<int>>(series.AsReadOnlyUnchecked())];
        values[0] = 4;

        Assert.All(views, view =>
        {
            Assert.Equal("s", view.Name);
            Assert.Equal([1, 2, 3], view.Categories.ToArray());
            Assert.Equal("one", view.ValueLabels[1]);
            Assert.Equal([4, 2], view.AsReadOnlySpan().ToArray());
        });

        _ = Assert.Throws<NumericsArgumentException>(() => series.AsReadOnly());
        Assert.Equal(4, Assert.IsType<ReadOnlySeries<int>>(series.AsReadOnlyUnchecked())[0]);
    }

    [Theory]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"l\":3,\"v\":[1,2,3]}}")]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"v\":[1,2,3]}}")]
    public void ASeriesReadFromJson_KeepsItsValues_WhenThePoolHandsTheReadersBufferOut(string json)
    {
        // Without a declared length the reader builds the values in a buffer rented from the
        // shared array pool and returns it when done. The series must hold a copy: renting the
        // same size again on this thread gets that buffer back, and writing to it must not
        // reach the series.
        var series = JsonSerializer.Deserialize<Series<int>>(json);
        var readOnly = JsonSerializer.Deserialize<ReadOnlySeries<int>>(json);

        Assert.NotNull(series);
        Assert.NotNull(readOnly);

        var rented = ArrayPool<int>.Shared.Rent(ReaderRentedCapacity);
        try
        {
            rented.AsSpan().Fill(-1);

            Assert.Equal([1, 2, 3], series.ToArray());
            Assert.Equal([1, 2, 3], readOnly.AsReadOnlySpan().ToArray());
            Assert.False(series.AsSpan().Overlaps(rented));
            Assert.False(readOnly.AsReadOnlySpan().Overlaps(rented));
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rented);
        }
    }

    [Fact]
    public void ASeriesReadFromJson_IsUnchanged_ByLaterReads()
    {
        // The second read rents from the same pool; it must not write into the first series.
        var first = JsonSerializer.Deserialize<Series<int>>("{\"vec\":{\"d\":\"int32\",\"v\":[1,2,3]}}");
        var second = JsonSerializer.Deserialize<Series<int>>("{\"vec\":{\"d\":\"int32\",\"v\":[7,8,9,10]}}");

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal([1, 2, 3], first.ToArray());
        Assert.False(first.AsSpan().Overlaps(second.AsSpan()));
    }

    // The capacity the reader rents when a payload gives no length: ArrayBuilder's default.
    private const int ReaderRentedCapacity = 1024;
}
