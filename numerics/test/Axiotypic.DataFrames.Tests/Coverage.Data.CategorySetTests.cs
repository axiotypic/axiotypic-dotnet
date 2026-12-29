// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public class CoverageDataCategorySetTests
{
    [Fact]
    public void DefaultConstructor_CreatesAnEmptyWritableSet()
    {
        var set = new CategorySet<int>();

        Assert.True(set.IsEmpty);
        Assert.Empty(set);

        Assert.True(set.Add(1));
        Assert.False(set.Add(1));

        Assert.False(set.IsEmpty);
        Assert.Equal([1], set.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EnumerableConstructor_WithNull_NamesTheParameter(bool ordered)
    {
        _ = Assert.Throws<ArgumentNullException>("categories", () => new CategorySet<int>(null!, ordered));
    }

    [Fact]
    public void EnumerableConstructor_CopiesAndDeduplicates()
    {
        var source = new List<string> { "a", "b", "a" };

        var set = new CategorySet<string>(source);
        source.Add("c");

        Assert.Equal(2, set.Count);
        Assert.True(HasCategory(set, "a"));
        Assert.True(HasCategory(set, "b"));
        Assert.False(HasCategory(set, "c"));
    }

    [Fact]
    public void SetConstructor_WrapsTheSet()
    {
        var inner = new HashSet<int> { 1, 2 };

        var set = new CategorySet<int>(inner);
        _ = inner.Add(3);
        Assert.True(set.Add(4));

        Assert.Equal(4, set.Count);
        Assert.True(HasCategory(set, 3));
        Assert.Contains(4, inner);
    }

    [Fact]
    public void CreateFromASet_WrapsTheSet()
    {
        var inner = new SortedSet<int> { 2, 1 };

        var set = CategorySet.Create(inner);
        _ = inner.Add(3);

        Assert.Equal([1, 2, 3], set.ToArray());
    }

    [Fact]
    public void CreateFromASpan_CopiesAndDeduplicates()
    {
        int[] source = [1, 2, 2];

        var set = CategorySet.Create((ReadOnlySpan<int>)source);
        source[0] = 9;

        Assert.Equal(2, set.Count);
        Assert.True(HasCategory(set, 1));
        Assert.True(HasCategory(set, 2));
        Assert.False(HasCategory(set, 9));
    }

    [Fact]
    public void AsReadOnly_SharesTheSet()
    {
        CategorySet<int> set = [1, 2];

        var readOnly = set.AsReadOnly();
        Assert.True(set.Add(3));
        Assert.True(set.Remove(1));

        Assert.Equal(2, readOnly.Count);
        Assert.Contains(3, readOnly);
        Assert.DoesNotContain(1, readOnly);
    }

    [Fact]
    public void Series_ValidatesItsElementsAgainstTheCategoriesOnConstruction()
    {
        var ex = Assert.Throws<NumericsArgumentException>(() => Series.Create([1, 5], categories: [1, 2]));
        Assert.Equal("Value 5 is not in the set.", ex.Message);

        var series = Series.Create([1, 2, 1], categories: [1, 2]);
        Assert.True(series.IsCategorical);
        Assert.Equal([1, 2, 1], series.ToArray());
    }

    [Fact]
    public void Series_ValidatesAnAssignedElementAgainstTheCategories()
    {
        var series = Series.Create(["a", "b"], categories: ["a", "b", "c"]);

        series[0] = "c";
        var ex = Assert.Throws<NumericsArgumentException>(() => series[1] = "z");

        Assert.Equal("Value z is not in the set.", ex.Message);
        Assert.Equal(["c", "b"], series.ToArray());
    }

    [Fact]
    public void Series_ValidatesAgainstTheCategoriesAsTheyAreWhenTheElementIsAssigned()
    {
        CategorySet<int> categories = [1, 2];
        var series = Series.Create([1, 2], categories: categories);

        Assert.True(categories.Add(3));
        series[0] = 3;

        Assert.Equal([3, 2], series.ToArray());
    }

    // Calls the set's own Contains: Assert.Contains enumerates instead.
    private static bool HasCategory<T>(CategorySet<T> set, T item)
        where T : IEquatable<T>
    {
        return set.Contains(item);
    }
}
