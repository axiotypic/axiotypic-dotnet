// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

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
    public void AValueSetIsSharedUnlessTheCallSaysWhetherTheCategoriesAreOrdered()
    {
        Axiotypic.Collections.Generic.ValueSet<int> source = [1];

        var view = new ReadOnlyCategorySet<int>(source);
        var copy = new ReadOnlyCategorySet<int>(source, ordered: false);
        _ = source.Add(2);

        Assert.Equal(2, view.Count);
        Assert.Equal([1], copy);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Constructor_WithNull_NamesTheParameter(bool ordered)
    {
        _ = Assert.Throws<ArgumentNullException>("categories", () => new ReadOnlyCategorySet<int>(null!, ordered));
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
