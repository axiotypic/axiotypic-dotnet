// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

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

public class CoverageDataReadOnlyCategorySetTests
{
    [Fact]
    public void DefaultConstructor_CreatesAnEmptySet()
    {
        var set = new ReadOnlyCategorySet<int>();

        Assert.True(set.IsEmpty);
        Assert.Empty(set);
        Assert.DoesNotContain(0, set);
    }

    [Fact]
    public void Empty_IsEmpty()
    {
        Assert.True(ReadOnlyCategorySet<string>.Empty.IsEmpty);
        Assert.Empty(ReadOnlyCategorySet<string>.Empty);
    }

    [Fact]
    public void EnumerableConstructor_CopiesAndDeduplicates()
    {
        var source = new List<int> { 1, 2, 2 };

        var set = new ReadOnlyCategorySet<int>(source);
        source.Add(3);

        Assert.Equal(2, set.Count);
        Assert.Contains(1, set);
        Assert.Contains(2, set);
        Assert.DoesNotContain(3, set);
    }

    [Fact]
    public void Create_WithNull_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => ReadOnlyCategorySet.Create((IReadOnlySet<int>)null!));
    }

    [Fact]
    public void Create_WithAReadOnlyCategorySet_ReturnsTheSameInstance()
    {
        ReadOnlyCategorySet<int> set = [1, 2];

        Assert.Same(set, ReadOnlyCategorySet.Create<int>(set));
    }

    [Fact]
    public void Create_WithAnEmptySet_ReturnsTheSharedEmptySet()
    {
        Assert.Same(ReadOnlyCategorySet<int>.Empty, ReadOnlyCategorySet.Create<int>(new HashSet<int>()));
        Assert.Same(ReadOnlyCategorySet<int>.Empty, ReadOnlyCategorySet.Create(ReadOnlySpan<int>.Empty));
    }

    [Fact]
    public void Create_WithANonEmptySet_SharesTheSet()
    {
        var inner = new HashSet<int> { 1, 2 };

        var set = ReadOnlyCategorySet.Create<int>(inner);
        _ = inner.Add(3);

        Assert.Equal(3, set.Count);
        Assert.Contains(3, set);
        Assert.False(set.IsEmpty);
    }

    [Fact]
    public void CreateFromASpan_CopiesAndDeduplicates()
    {
        int[] source = [1, 2, 2];

        var set = ReadOnlyCategorySet.Create((ReadOnlySpan<int>)source);
        source[0] = 9;

        Assert.Equal(2, set.Count);
        Assert.Contains(1, set);
        Assert.DoesNotContain(9, set);
    }

    [Fact]
    public void ToCategorySet_ReturnsAnIndependentMutableCopy()
    {
        ReadOnlyCategorySet<int> set = [1, 2];

        var mutable = set.ToCategorySet();
        Assert.True(mutable.Add(3));
        Assert.True(mutable.Remove(1));

        Assert.Equal([2, 3], mutable.Order().ToArray());
        Assert.Equal([1, 2], set.Order().ToArray());
    }
}
