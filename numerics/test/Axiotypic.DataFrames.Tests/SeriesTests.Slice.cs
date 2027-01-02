// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public partial class SeriesTests
{
    [Fact]
    public void Slice_Preserves_Name()
    {
        var series = new Series<int>([1, 2, 3, 4, 5]) { Name = "x" };
        var slice = series.Slice(1, 3);
        Assert.Equal("x", slice.Name);
    }

    [Fact]
    public void Slice_Preserves_Categories_ByReference()
    {
        var categories = new CategorySet<int>([1, 2, 3]);
        var series = new Series<int>([1, 2, 3, 2, 1], name: "x", categories: categories);

        var slice = series.Slice(1, 3);

        Assert.True(slice.IsCategorical);
        Assert.Same(categories, slice.Categories);
    }

    [Fact]
    public void Slice_Preserves_ValueLabels_ByReference()
    {
        var labels = new ValueLabelCollection<int>
        {
            { 1, "one" },
            { 2, "two" }
        };
        var series = new Series<int>([1, 2, 1, 2, 1], name: "x", valueLabels: labels);

        var slice = series.Slice(1, 3);

        Assert.True(slice.HasValueLabels);
        Assert.Same(labels, slice.ValueLabels);
    }

    [Fact]
    public void Slice_SingleArg_Preserves_Categories_ByReference()
    {
        var categories = new CategorySet<int>([1, 2, 3]);
        var series = new Series<int>([1, 2, 3], name: "x", categories: categories);

        var slice = series.Slice(1);

        Assert.Same(categories, slice.Categories);
    }

    [Fact]
    public void SliceWithCopiedMetadata_Copies_Categories()
    {
        var categories = new CategorySet<int>([1, 2, 3]);
        var series = new Series<int>([1, 2, 3, 2, 1], name: "x", categories: categories);

        var slice = series.SliceWithCopiedMetadata(1, 3);

        Assert.True(slice.IsCategorical);
        Assert.NotSame(categories, slice.Categories);
        // Contents match at the moment of copy.
        Assert.True(slice.Categories.SetEquals(categories));
    }

    [Fact]
    public void SliceWithCopiedMetadata_Copies_ValueLabels()
    {
        var labels = new ValueLabelCollection<int>
        {
            { 1, "one" }
        };
        var series = new Series<int>([1, 1, 1], name: "x", valueLabels: labels);

        var slice = series.SliceWithCopiedMetadata(0, 2);

        Assert.True(slice.HasValueLabels);
        Assert.NotSame(labels, slice.ValueLabels);
        Assert.Equal("one", slice.ValueLabels[1]);
    }

    [Fact]
    public void SliceWithCopiedMetadata_ParentCategoryMutation_DoesNotAffectSlice()
    {
        var categories = new CategorySet<int>([1, 2, 3]);
        var series = new Series<int>([1, 2, 3], name: "x", categories: categories);

        var slice = series.SliceWithCopiedMetadata(0, 2);
        _ = categories.Add(99); // mutate the parent's set

        Assert.DoesNotContain(99, (ISet<int>)slice.Categories);
        Assert.Contains(99, (ISet<int>)series.Categories);
    }

    [Fact]
    public void Slice_ParentCategoryMutation_IsVisible()
    {
        var categories = new CategorySet<int>([1, 2, 3]);
        var series = new Series<int>([1, 2, 3], name: "x", categories: categories);

        var slice = series.Slice(0, 2);
        _ = categories.Add(99);

        Assert.Contains(99, (ISet<int>)slice.Categories);
        Assert.Same(categories, slice.Categories);
    }

    [Fact]
    public void Slice_DoesNotRevalidate_AgainstExternallyMutatedCategorySet()
    {
        // The public constructor checks the elements against the categories. Slice does
        // not, so a change to the category set after construction cannot make it throw.
        var categories = new CategorySet<int>([1, 2, 3]);
        var series = new Series<int>([1, 2, 3], name: "x", categories: categories);

        // Remove a category that is still present in the series.
        _ = categories.Remove(2);
        // The slice's elements include 2, which is no longer in the set.
        var slice = series.Slice(0, 3);

        Assert.Equal(3, slice.Length);
        // The slice still references the same (mutated) CategorySet.
        Assert.Same(categories, slice.Categories);
    }

    [Fact]
    public void Slice_SharesOnlyTheMetadataThatTheSourceHasWhenItIsMade()
    {
        var series = new Series<int>([1, 2, 3]);
        var slice = series.Slice(0, 2);

        series.Categories.Add(1);
        series.ValueLabels.Add(1, "one");

        Assert.True(series.IsCategorical);
        Assert.False(slice.IsCategorical);
        Assert.False(slice.HasValueLabels);
    }

    [Fact]
    public void ViewsOfACategoricalSeries_CheckItsElementsAgain()
    {
        var categories = new CategorySet<int>([1, 2, 3]);
        var series = new Series<int>([1, 2, 3], name: "x", categories: categories);
        var readOnly = series.AsReadOnly();

        _ = categories.Remove(2);

        _ = Assert.Throws<NumericsArgumentException>(() => series.AsReadOnly());
        _ = Assert.Throws<NumericsArgumentException>(() => (ReadOnlySeries<int>)series);
        _ = Assert.Throws<NumericsArgumentException>(() => series.WithName("y"));
        _ = Assert.Throws<NumericsArgumentException>(() => series.WithValueLabels(null));
        _ = Assert.Throws<NumericsArgumentException>(() => readOnly.WithName("y"));
        _ = Assert.Throws<NumericsArgumentException>(() => readOnly.WithValueLabels(null));
    }

    [Fact]
    public void SliceWithCopiedMetadata_NoCategories_SliceRemainsNonCategorical()
    {
        var series = new Series<int>([1, 2, 3]) { Name = "x" };

        var slice = series.SliceWithCopiedMetadata(0, 2);

        Assert.False(slice.IsCategorical);
    }

    [Fact]
    public void ReadOnlySlice_Preserves_Categories_ByReference()
    {
        var categories = new CategorySet<int>([1, 2, 3]);
        var roCategories = categories.AsReadOnly();
        var series = new ReadOnlySeries<int>([1, 2, 3, 2, 1], name: "x", categories: roCategories);

        var slice = series.Slice(1, 3);

        Assert.True(slice.IsCategorical);
        Assert.Same(roCategories, slice.Categories);
    }

    [Fact]
    public void ReadOnlySliceWithCopiedMetadata_Copies_Categories()
    {
        var roCategories = new CategorySet<int>([1, 2, 3]).AsReadOnly();
        var series = new ReadOnlySeries<int>([1, 2, 3, 2, 1], name: "x", categories: roCategories);

        var slice = series.SliceWithCopiedMetadata(1, 3);

        Assert.True(slice.IsCategorical);
        Assert.NotSame(roCategories, slice.Categories);
    }

    [Fact]
    public void ReadOnlySlice_Preserves_ValueLabels_ByReference()
    {
        var labels = new ValueLabelCollection<int>
        {
            { 1, "one" },
            { 2, "two" },
            { 3, "three" }
        };
        var roLabels = labels.AsReadOnly();
        var series = new ReadOnlySeries<int>([1, 2, 3, 2, 1], name: "x", valueLabels: roLabels);

        var slice = series.Slice(1, 3);

        Assert.Same(roLabels, slice.ValueLabels);
    }

    [Fact]
    public void ReadOnlySliceWithCopiedMetadata_Copies_ValueLabels_AndPreservesContents()
    {
        var labels = new ValueLabelCollection<int>
        {
            { 1, "one" },
            { 2, "two" },
            { 3, "three" }
        };
        var roLabels = labels.AsReadOnly();
        var series = new ReadOnlySeries<int>([1, 2, 3, 2, 1], name: "x", valueLabels: roLabels);

        var slice = series.SliceWithCopiedMetadata(1, 3);

        Assert.NotSame(roLabels, slice.ValueLabels);
        Assert.Equal(roLabels.Count, slice.ValueLabels.Count);
        Assert.Equal("one", slice.ValueLabels[1]);
        Assert.Equal("two", slice.ValueLabels[2]);
        Assert.Equal("three", slice.ValueLabels[3]);
    }
}
