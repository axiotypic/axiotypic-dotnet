// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class ExplicitSeriesOwnershipTests
{
    [Fact]
    public void ArrayFactoriesRejectNullAndAcceptCollectionExpressions()
    {
        int[]? missing = null;
        Assert.Throws<ArgumentNullException>("values", () => Series.Wrap(missing!));
        Assert.Throws<ArgumentNullException>("values", () => Series.Copy(missing!));
        Assert.Equal([1, 2], Series.Copy([1, 2]).ToArray());
        Assert.Equal("x", Series.Wrap([1, 2], name: "x").Name);
    }

    [Fact]
    public void WrapSharesValuesAndMetadataWhileCopyOwnsAllThree()
    {
        int[] values = [1, 2];
        CategorySet<int> categories = [1, 2];
        ValueLabelCollection<int> labels = new() { { 1, "one" } };
        var wrapped = Series.Wrap(values, "x", categories, labels);
        var copied = Series.Copy(values, "x", categories, labels);
        var window = Series.Wrap(values.AsMemory(1));
        var snapshot = Series.Copy(values.AsSpan(1));

        window[0] = 1;
        Assert.Equal(1, wrapped[1]);
        Assert.Equal(2, copied[1]);
        Assert.Equal(2, snapshot[0]);
        copied[0] = 2;
        Assert.Equal(1, values[0]);

        labels.Add(2, "two");
        Assert.Equal("two", wrapped.ValueLabels[2]);
        Assert.Equal("one", copied.ValueLabels[1]);
        Assert.False(copied.ValueLabels.ContainsValue(2));

        _ = categories.Add(3);
        wrapped[0] = 3;
        Assert.Throws<NumericsArgumentException>(() => copied[0] = 3);
    }

    [Fact]
    public void CopySliceIsIndependentAndMetadataCopiesStillShareElements()
    {
        var source = Series.Wrap([1, 2, 1], "x", categories: [1, 2]);
        source.ValueLabels.Add(1, "one");
        var view = source.AsReadOnly();
        var copy = source.CopySlice(1, 2);
        var metadata = source.SliceWithCopiedMetadata(1, 2);
        var legacy = source.Slice(1, 2, copy: true);
        var readOnlyCopy = view.CopySlice(1, 2);
        var readOnlyMetadata = view.SliceWithCopiedMetadata(1, 2);

        source[1] = 1;
        Assert.Equal("x", copy.Name);
        Assert.Equal(2, copy[0]);
        Assert.Equal(2, readOnlyCopy[0]);
        Assert.Equal(1, metadata[0]);
        Assert.Equal(1, legacy[0]);
        Assert.Equal(1, readOnlyMetadata[0]);
        copy[1] = 2;
        Assert.Equal(1, source[2]);

        source.ValueLabels.Add(2, "two");
        _ = source.Categories.Add(3);
        foreach (var slice in new[] { copy, metadata, legacy })
        {
            Assert.Equal("one", slice.ValueLabels[1]);
            Assert.False(slice.ValueLabels.ContainsValue(2));
            Assert.DoesNotContain(3, slice.Categories.AsEnumerable());
        }

        Assert.DoesNotContain(3, readOnlyCopy.Categories);
        Assert.DoesNotContain(3, readOnlyMetadata.Categories);
        Assert.NotSame(view.ValueLabels, readOnlyCopy.ValueLabels);
        Assert.NotSame(view.ValueLabels, readOnlyMetadata.ValueLabels);
    }

    [Fact]
    public void RepeatFillsStringSlotsWithoutNamingTheSeries()
    {
        var colors = Series.Repeat("red", 2);
        Assert.Null(colors.Name);
        Assert.Equal(["red", "red"], colors.ToArray());
        Assert.Empty(Series.Repeat("red", 0));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => Series.Repeat("red", -1));
    }
}
