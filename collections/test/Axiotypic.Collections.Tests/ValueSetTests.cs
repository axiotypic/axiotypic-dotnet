// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public class ValueSetTests
{
    private static readonly int[] s_seedItems = [1, 2, 3];
    private static readonly int[] s_seedItemsWithDuplicates = [1, 2, 3, 2, 1];

    [Fact]
    public void AddStoresItemInBackingSet()
    {
        var set = new ValueSet<int>();

        var added = set.Add(42);

        Assert.True(added);
        _ = Assert.Single(set);
        Assert.Contains(42, (IReadOnlySet<int>)set);
    }

    [Fact]
    public void AddReturnsFalseForDuplicate()
    {
        var set = new ValueSet<int>();
        _ = set.Add(1);

        var addedAgain = set.Add(1);

        Assert.False(addedAgain);
        _ = Assert.Single(set);
    }

    [Fact]
    public void EnumerableConstructorCopiesItems()
    {
        var set = new ValueSet<int>(s_seedItemsWithDuplicates);

        Assert.Equal(3, set.Count);
        Assert.Contains(1, (IReadOnlySet<int>)set);
        Assert.Contains(2, (IReadOnlySet<int>)set);
        Assert.Contains(3, (IReadOnlySet<int>)set);
    }

    [Fact]
    public void EnumerableConstructorFromValueSetCopiesBackingSet()
    {
        var source = new ValueSet<int>(s_seedItems);

        var copy = new ValueSet<int>(source);
        _ = copy.Add(99);

        Assert.Equal(3, source.Count);
        Assert.DoesNotContain(99, (IReadOnlySet<int>)source);
        Assert.Equal(4, copy.Count);
        Assert.Contains(1, (IReadOnlySet<int>)copy);
        Assert.Contains(2, (IReadOnlySet<int>)copy);
        Assert.Contains(3, (IReadOnlySet<int>)copy);
        Assert.Contains(99, (IReadOnlySet<int>)copy);
    }

    [Fact]
    public void EnumerableConstructor_Null_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new ValueSet<int>((IEnumerable<int>)null!));
    }

    [Fact]
    public void StaticCreate_FromEmptySpan_ReturnsANewSetEachTime()
    {
        var set = ValueSet.Create<int>([]);
        Assert.Empty(set);

        _ = set.Add(1);
        Assert.Empty(ValueSet.Create<int>([]));
    }

    [Fact]
    public void StaticCreate_FromSpan_PopulatesDistinct()
    {
        var set = ValueSet.Create([1, 2, 2, 3]);
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void CollectionExpression_BuildsValueSet()
    {
        ValueSet<int> set = [1, 2, 3];
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void Remove_RemovesItem()
    {
        var set = new ValueSet<int>([1, 2, 3]);
        Assert.True(set.Remove(2));
        Assert.False(set.Remove(99));
        Assert.Equal(2, set.Count);
    }

    [Fact]
    public void Clear_EmptiesSet()
    {
        var set = new ValueSet<int>([1, 2, 3]);
        set.Clear();
        Assert.Empty(set);
    }

    [Fact]
    public void Contains_FindsItem()
    {
        var set = new ValueSet<int>([1, 2, 3]);
        Assert.Contains(1, (IReadOnlySet<int>)set);
        Assert.DoesNotContain(99, (IReadOnlySet<int>)set);
    }

    [Fact]
    public void CopyTo_CopiesAllItems()
    {
        var set = new ValueSet<int>([1, 2, 3]);
        var array = new int[3];
        set.CopyTo(array, 0);
        Assert.Equal(3, array.Distinct().Count());
    }

    [Fact]
    public void GetEnumerator_NonGeneric_IteratesItems()
    {
        var set = new ValueSet<int>([1, 2, 3]);
        var count = 0;
        foreach (var _ in (System.Collections.IEnumerable)set)
        {
            count++;
        }

        Assert.Equal(3, count);
    }

    [Fact]
    public void ICollectionAdd_DuplicateIsNoOp()
    {
        var set = new ValueSet<int>([1]);
        ((ICollection<int>)set).Add(1);
        _ = Assert.Single(set);
    }

    [Fact]
    public void IsReadOnly_ReturnsFalse()
    {
        ValueSet<int> set = [];
        Assert.False(set.IsReadOnly);
        Assert.False(((ICollection<int>)set).IsReadOnly);
    }

    [Fact]
    public void SetOperations_DelegateToInnerHashSet()
    {
        var a = new ValueSet<int>([1, 2, 3]);
        var b = new[] { 1, 2, 3, 4 };
        var c = new[] { 1, 2 };
        var same = new[] { 1, 2, 3 };
        var disjoint = new[] { 9, 10 };

        Assert.True(a.IsProperSubsetOf(b));
        Assert.True(a.IsProperSupersetOf(c));
        Assert.True(a.IsSubsetOf(same));
        Assert.True(a.IsSupersetOf(same));
        Assert.True(a.Overlaps(b));
        Assert.False(a.Overlaps(disjoint));
        Assert.True(a.SetEquals(same));
    }

    [Fact]
    public void ExceptWith_RemovesMatchingItems()
    {
        var set = new ValueSet<int>([1, 2, 3]);
        set.ExceptWith([2, 3]);
        Assert.Equal([1], set);
    }

    [Fact]
    public void IntersectWith_KeepsCommonItems()
    {
        var set = new ValueSet<int>([1, 2, 3]);
        set.IntersectWith([2, 3, 4]);
        Assert.Equal(2, set.Count);
        Assert.Contains(2, (IReadOnlySet<int>)set);
    }

    [Fact]
    public void SymmetricExceptWith_KeepsUniqueItems()
    {
        var set = new ValueSet<int>([1, 2, 3]);
        set.SymmetricExceptWith([3, 4]);
        Assert.Equal(3, set.Count);
        Assert.Contains(1, (IReadOnlySet<int>)set);
        Assert.Contains(2, (IReadOnlySet<int>)set);
        Assert.Contains(4, (IReadOnlySet<int>)set);
    }

    [Fact]
    public void UnionWith_AddsNewItems()
    {
        var set = new ValueSet<int>([1, 2]);
        set.UnionWith([2, 3]);
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void Equality_SameContent_AreEqual()
    {
        var a = new ValueSet<int>([1, 2, 3]);
        var b = new ValueSet<int>([3, 2, 1]);
        Assert.True(a.Equals(b));
        Assert.True(a.Equals((object)b));
    }

    [Fact]
    public void ToString_ListsTheItems()
    {
        Assert.Equal("[]", new ValueSet<int>().ToString());
        Assert.Equal("[\"a\"]", new ValueSet<string>(["a"]).ToString());
    }

    [Fact]
    public void EqualSets_CanBeUsedInterchangeablyAsDictionaryKeys()
    {
        ValueSet<int> first = [1, 2, 3];
        ValueSet<int> reordered = [3, 2, 1];
        var dictionary = new Dictionary<ValueSet<int>, string> { [first] = "value" };

        Assert.Equal(first.GetHashCode(), reordered.GetHashCode());
        Assert.Equal("value", dictionary[reordered]);
    }

    [Fact]
    public void EqualCaseInsensitiveSets_HaveEqualHashes()
    {
        var first = new StringValueSet(["first", "second"], StringComparer.OrdinalIgnoreCase);
        var second = new StringValueSet(["SECOND", "FIRST"], StringComparer.OrdinalIgnoreCase);
        var dictionary = new Dictionary<ValueSet<string>, string> { [first] = "value" };

        Assert.True(first.Equals(second));
        Assert.True(second.Equals(first));
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.Equal("value", dictionary[second]);
    }

    [Fact]
    public void AlignedIntegerQuartets_HaveWellDistributedHashes()
    {
        const int sampleCount = 256;
        var hashes = new HashSet<int>();

        for (var sample = 0; sample < sampleCount; sample++)
        {
            var start = sample * 4;
            ValueSet<int> set = [start, start + 1, start + 2, start + 3];
            _ = hashes.Add(set.GetHashCode());
        }

        Assert.True(hashes.Count >= sampleCount * 0.95,
            $"Only {hashes.Count} distinct hashes for {sampleCount} different sets.");
    }

    [Fact]
    public void PairsOfItemsWithEqualHashes_DoNotAllHaveTheSameHash()
    {
        const int sampleCount = 256;
        var hashes = new HashSet<int>();

        for (long item = 0; item < sampleCount; item++)
        {
            // A long and its complement are different numbers with the same hash code.
            Assert.Equal(item.GetHashCode(), (~item).GetHashCode());
            ValueSet<long> set = [item, ~item];
            _ = hashes.Add(set.GetHashCode());
        }

        Assert.True(hashes.Count >= sampleCount * 0.95,
            $"Only {hashes.Count} distinct hashes for {sampleCount} different sets.");
    }

    [Theory]
    [InlineData("value")]
    [InlineData("VALUE")]
    public void SetsWithDifferentComparers_AreNotEqual(string otherValue)
    {
        var first = new StringValueSet(["value"], StringComparer.OrdinalIgnoreCase);
        var second = new StringValueSet([otherValue], StringComparer.Ordinal);

        Assert.False(first.Equals(second));
        Assert.False(second.Equals(first));
    }

    private sealed class StringValueSet(IEnumerable<string> values, IEqualityComparer<string> comparer)
        : ValueSet<string>(new HashSet<string>(values, comparer), CollectionOwnership.Transfer);

    [Fact]
    public void Copies_KeepTheComparerOnlyFromTheSameType()
    {
        var source = new HashSet<string>(["value"], StringComparer.OrdinalIgnoreCase);

        Assert.False(new ValueSet<string>(source).SetEquals(["VALUE"]));
        Assert.True(new ValueSet<string>(new StringValueSet(source, source.Comparer)).SetEquals(["VALUE"]));
    }

    [Fact]
    public void BackingStoreCtor_TakesOverTheSetOrCopiesItWithItsComparer()
    {
        var items = new HashSet<string>(["a"], StringComparer.OrdinalIgnoreCase);
        var owner = new BackedStringSet(items, CollectionOwnership.Transfer);
        var copy = new BackedStringSet(items, CollectionOwnership.Copy);
        Assert.True(owner.Equals(copy));

        _ = items.Add("b");

        Assert.True(owner.SetEquals(["A", "B"]));
        Assert.True(copy.SetEquals(["A"]));

        _ = copy.Add("c");
        Assert.DoesNotContain("c", items);
        _ = owner.Add("d");
        Assert.Contains("d", items);
    }

    [Theory]
    [InlineData(CollectionOwnership.Copy)]
    [InlineData(CollectionOwnership.Transfer)]
    public void BackingStoreCtor_RequiresAStore(CollectionOwnership ownership)
    {
        _ = Assert.Throws<ArgumentNullException>("set", () => new BackedStringSet(null!, ownership));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void BackingStoreCtor_RefusesAnUndefinedOwnership(int value)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("ownership", () => new BackedStringSet([], (CollectionOwnership)value));
    }

    private sealed class BackedStringSet(HashSet<string> set, CollectionOwnership ownership)
        : ValueSet<string>(set, ownership);

    [Fact]
    public void Equality_DifferentContent_AreNotEqual()
    {
        var a = new ValueSet<int>([1, 2, 3]);
        var b = new ValueSet<int>([4, 5]);
        Assert.False(a.Equals(b));
    }

    [Fact]
    public void Equality_DifferentType_ReturnsFalse()
    {
        Assert.False(new ValueSet<int>([1]).Equals("not-a-set"));
    }

    [Fact]
    public void Equality_NullOther_ReturnsFalse()
    {
        Assert.False(new ValueSet<int>([1]).Equals(null));
    }
}
