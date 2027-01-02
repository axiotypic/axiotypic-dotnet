// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames.Serialization;

namespace Axiotypic.DataFrames;

public sealed class ReadOnlySeriesTests
{
    [Fact]
    public void ToSeries_ShouldReturnEquivalentMutableCopy()
    {
        // Arrange
        const string seriesName = "Test Series";

        var original = ReadOnlySeries.Create([1, 2, 3], seriesName,
            new ReadOnlyCategorySet<int>([1, 2, 3], ordered: false),
            new ReadOnlyValueLabelCollection<int>([
                new ValueLabel<int>(1, "One"),
                new ValueLabel<int>(2, "Two"),
                new ValueLabel<int>(3, "Three")
            ]));

        // Act
        var copied = original.ToSeries();

        // Assert
        Assert.NotSame(original, copied);
        Assert.Equal(original.Name, copied.Name);
        Assert.Equal(original.Length, copied.Length);
        Assert.True(original.AsReadOnlySpan().SequenceEqual(copied.AsReadOnlySpan()));
        Assert.Equal(original.Categories, copied.Categories);
        Assert.Equal(original.ValueLabels, copied.ValueLabels);
    }

    [Fact]
    public void EqualityOperator_HandlesNullOperands()
    {
        var nullSeriesValues = new ReadOnlySeries<int>?[2];
        var nullSeries = nullSeriesValues[0];
        ReadOnlySeries<int>? series = [1, 2, 3];
        ReadOnlySeries<int>? same = [1, 2, 3];
        ReadOnlySeries<int>? different = [1, 2, 4];

        Assert.True(nullSeriesValues[0] == nullSeriesValues[1]);
        Assert.False(nullSeriesValues[0] != nullSeriesValues[1]);
        Assert.False(series == nullSeries);
        Assert.True(series != nullSeries);
        Assert.False(nullSeries == series);
        Assert.True(nullSeries != series);
        Assert.True(series == same);
        Assert.False(series == different);
    }

    [Fact]
    public void JsonRoundtrip_Reflected()
    {
        JsonRoundtrip(DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void JsonRoundtrip_SourceGen()
    {
        JsonRoundtrip(DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void Equality_WithASeries_TreatsNullAsNullAndNotAsAnEmptySeries()
    {
        Assert.False(ReadOnlySeries<int>.Empty.Equals((Series<int>?)null));
        AssertOperators(false, ReadOnlySeries<int>.Empty, null);
        AssertOperators(false, null, Series.Create<int>([]));
        AssertOperators(true, ReadOnlySeries<int>.Empty, Series.Create<int>([]));
        AssertOperators(true, null, null);

        static void AssertOperators(bool expected, ReadOnlySeries<int>? view, Series<int>? series)
        {
            Assert.Equal(expected, view == series);
            Assert.Equal(expected, series == view);
            Assert.Equal(!expected, view != series);
            Assert.Equal(!expected, series != view);
        }
    }

    [Fact]
    public void Equality_WithASeries_ComparesNamesAndElementsWhateverTheCategoriesAre()
    {
        var categories = CategorySet.Create([1, 2, 3]);
        var series = Series.Create([1, 2, 3], "x", categories);
        var view = ReadOnlySeries.Create([1, 2, 3], "x");
        _ = categories.Remove(3);

        Assert.True(series.Equals(view));
        Assert.True(view.Equals(series));
        Assert.True(view.Equals((object)series));
        Assert.True(view == series);
        Assert.True(series == view);
        Assert.False(view != series);
        Assert.False(view == Series.Create([1, 2, 3], "y"));
        Assert.True(Series.Create([1, 2, 4], "x") != view);
    }

    private static void JsonRoundtrip(JsonSerializerOptions options)
    {
        // Arrange
        var series = ReadOnlySeries.Create([1, 2, 3], "Test Series",
            new ReadOnlyCategorySet<int>([1, 2, 3], ordered: false),
            new ReadOnlyValueLabelCollection<int>([
                new ValueLabel<int>(1, "One"),
                new ValueLabel<int>(2, "Two"),
                new ValueLabel<int>(3, "Three")
            ]));

        // Act
        var json = JsonSerializer.Serialize(series, options);
        var deserialized = JsonSerializer.Deserialize<ReadOnlySeries>(json, options);

        // Assert
        Assert.NotNull(deserialized);
        var actual = Assert.IsType<ReadOnlySeries<int>>(deserialized);
        Assert.Equal(series.Name, actual.Name);
        Assert.Equal(series.Length, actual.Length);
        Assert.True(series.AsReadOnlySpan().SequenceEqual(actual.AsReadOnlySpan()));
        Assert.Equal(series.Categories, actual.Categories);
        Assert.Equal(series.ValueLabels, actual.ValueLabels);
    }
}
