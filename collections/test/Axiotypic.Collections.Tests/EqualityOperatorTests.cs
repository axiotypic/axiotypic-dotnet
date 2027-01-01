// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public class EqualityOperatorTests
{
    private static T? None<T>() where T : class => null;

    [Fact]
    public void ReadOnlyValueCollectionComparesItemsInOrder()
    {
        ReadOnlyValueCollection<int> left = [1, 2];
        ReadOnlyValueCollection<int> equal = [1, 2];
        ReadOnlyValueCollection<int> different = [2, 1];
        Assert.True(left == equal);
        Assert.False(left != equal);
        Assert.False(left == different);
        Assert.True(left != different);
        Assert.False(left == None<ReadOnlyValueCollection<int>>());
        Assert.False(None<ReadOnlyValueCollection<int>>() == left);
        Assert.True(None<ReadOnlyValueCollection<int>>() == None<ReadOnlyValueCollection<int>>());
    }

    [Fact]
    public void ReadOnlyKeyedValueCollectionComparesItemsInOrder()
    {
        ReadOnlyKeyedValueCollection<string, int> left = new TestReadOnlyKeyedValueCollection([1, 2]);
        ReadOnlyKeyedValueCollection<string, int> equal = new TestReadOnlyKeyedValueCollection([1, 2]);
        ReadOnlyKeyedValueCollection<string, int> different = new TestReadOnlyKeyedValueCollection([2, 1]);
        Assert.True(left == equal);
        Assert.False(left != equal);
        Assert.False(left == different);
        Assert.True(left != different);
        Assert.False(left == None<ReadOnlyKeyedValueCollection<string, int>>());
        Assert.False(None<ReadOnlyKeyedValueCollection<string, int>>() == left);
        Assert.True(None<ReadOnlyKeyedValueCollection<string, int>>() == None<ReadOnlyKeyedValueCollection<string, int>>());
    }

    [Fact]
    public void ValueSetComparesItemsInAnyOrder()
    {
        ValueSet<int> left = [1, 2];
        ValueSet<int> equal = [2, 1];
        ValueSet<int> different = [1, 3];
        Assert.True(left == equal);
        Assert.False(left != equal);
        Assert.False(left == different);
        Assert.True(left != different);
        Assert.False(left == None<ValueSet<int>>());
        Assert.False(None<ValueSet<int>>() == left);
        Assert.True(None<ValueSet<int>>() == None<ValueSet<int>>());
    }

    [Fact]
    public void ReadOnlyValueSetComparesItemsInAnyOrder()
    {
        ReadOnlyValueSet<int> left = [1, 2];
        ReadOnlyValueSet<int> equal = [2, 1];
        ReadOnlyValueSet<int> different = [1, 3];
        Assert.True(left == equal);
        Assert.False(left != equal);
        Assert.False(left == different);
        Assert.True(left != different);
        Assert.False(left == None<ReadOnlyValueSet<int>>());
        Assert.False(None<ReadOnlyValueSet<int>>() == left);
        Assert.True(None<ReadOnlyValueSet<int>>() == None<ReadOnlyValueSet<int>>());
    }

    [Fact]
    public void DictionariesCompareWithNull()
    {
        var dictionary = new ValueDictionary<int, int>();
        Assert.False(dictionary == None<ValueDictionary<int, int>>());
        Assert.False(None<ValueDictionary<int, int>>() == dictionary);
        Assert.True(None<ValueDictionary<int, int>>() == None<ValueDictionary<int, int>>());

        Assert.False(ReadOnlyValueDictionary<int, int>.Empty == None<ReadOnlyValueDictionary<int, int>>());
        Assert.False(None<ReadOnlyValueDictionary<int, int>>() == ReadOnlyValueDictionary<int, int>.Empty);
        Assert.True(None<ReadOnlyValueDictionary<int, int>>() == None<ReadOnlyValueDictionary<int, int>>());

        Assert.False(ReadOnlySortedValueDictionary<int, int>.Empty == None<ReadOnlySortedValueDictionary<int, int>>());
        Assert.False(None<ReadOnlySortedValueDictionary<int, int>>() == ReadOnlySortedValueDictionary<int, int>.Empty);
        Assert.True(None<ReadOnlySortedValueDictionary<int, int>>() == None<ReadOnlySortedValueDictionary<int, int>>());
    }

    [Fact]
    public void DictionariesUseAnOverriddenEquals()
    {
        ReadOnlyValueDictionary<string, int> left = new CaseInsensitive([new("a", 1)]);
        ReadOnlyValueDictionary<string, int> right = new CaseInsensitive([new("A", 1)]);
        Assert.True(left.Equals(right));
        Assert.True(left == right);
        Assert.False(left != right);

        ReadOnlySortedValueDictionary<string, int> sortedLeft = new SortedCaseInsensitive([new("a", 1)]);
        ReadOnlySortedValueDictionary<string, int> sortedRight = new SortedCaseInsensitive([new("A", 1)]);
        Assert.True(sortedLeft.Equals(sortedRight));
        Assert.True(sortedLeft == sortedRight);
        Assert.False(sortedLeft != sortedRight);
    }

    private sealed class CaseInsensitive(IEnumerable<KeyValuePair<string, int>> entries)
        : ReadOnlyValueDictionary<string, int>(entries, StringComparer.OrdinalIgnoreCase)
    {
        public override bool Equals(ReadOnlyValueDictionary<string, int>? other)
            => other is not null && Keys.SequenceEqual(other.Keys, StringComparer.OrdinalIgnoreCase) && Values.SequenceEqual(other.Values);

        public override bool Equals(object? obj) => Equals(obj as ReadOnlyValueDictionary<string, int>);

        public override int GetHashCode() => Count;
    }

    private sealed class SortedCaseInsensitive(IEnumerable<KeyValuePair<string, int>> entries)
        : ReadOnlySortedValueDictionary<string, int>(entries, StringComparer.OrdinalIgnoreCase)
    {
        public override bool Equals(ReadOnlySortedValueDictionary<string, int>? other)
            => other is not null && Keys.SequenceEqual(other.Keys, StringComparer.OrdinalIgnoreCase) && Values.SequenceEqual(other.Values);

        public override bool Equals(object? obj) => Equals(obj as ReadOnlySortedValueDictionary<string, int>);

        public override int GetHashCode() => Count;
    }
}
