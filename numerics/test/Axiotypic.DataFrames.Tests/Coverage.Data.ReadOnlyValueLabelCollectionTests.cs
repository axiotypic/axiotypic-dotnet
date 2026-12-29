// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;

namespace Axiotypic.DataFrames;

public class CoverageDataReadOnlyValueLabelCollectionTests
{
    private static ReadOnlyValueLabelCollection<int> Labels => [new(1, "one"), new(2, "two")];

    [Fact]
    public void Empty_IsEmptyAndFindsNothing()
    {
        var collection = ReadOnlyValueLabelCollection<int>.Empty;

        Assert.Empty(collection);
        Assert.False(collection.ContainsValue(1));
        Assert.False(collection.ContainsLabel("one"));
        Assert.False(Has(collection, new(1, "one")));

        Assert.False(collection.TryGetLabel(1, out var label));
        Assert.Equal(string.Empty, label);
        Assert.False(collection.TryGetValue("one", out var value));
        Assert.Equal(0, value);

        var ex = Assert.Throws<KeyNotFoundException>(() => collection[1]);
        Assert.Contains("1", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateFromAnEmptySpan_ReturnsTheSharedEmptyCollection()
    {
        ReadOnlyValueLabelCollection<int> collection = [];

        Assert.Same(ReadOnlyValueLabelCollection<int>.Empty, collection);
        Assert.Same(ReadOnlyValueLabelCollection<int>.Empty, ReadOnlyValueLabelCollection.Create(ReadOnlySpan<ValueLabel<int>>.Empty));
    }

    [Fact]
    public void CreateFromASpan_CopiesThePairsInOrder()
    {
        ValueLabel<int>[] source = [new(1, "one"), new(2, "two")];

        var collection = ReadOnlyValueLabelCollection.Create((ReadOnlySpan<ValueLabel<int>>)source);
        source[0] = new(9, "nine");

        Assert.Equal([new ValueLabel<int>(1, "one"), new ValueLabel<int>(2, "two")], collection.ToArray());
        Assert.False(collection.ContainsValue(9));
    }

    [Fact]
    public void CreateFromAnEnumerable_CopiesThePairs()
    {
        var source = new List<ValueLabel<int>> { new(1, "one"), new(2, "two") };

        var collection = ReadOnlyValueLabelCollection.Create<int>(source);
        source.Clear();

        Assert.Equal(2, collection.Count);
        Assert.Equal("two", collection[2]);
    }

    [Fact]
    public void CreateFromAReadOnlyCollection_KeepsThePairs()
    {
        ReadOnlyListCollection<ValueLabel<int>> source = [new(1, "one"), new(2, "two")];

        var collection = ReadOnlyValueLabelCollection.Create<int>(source);

        Assert.Equal(source.ToArray(), collection.ToArray());
        Assert.Equal("one", collection[1]);
    }

    [Fact]
    public void Constructor_RejectsNullSeedDuplicateValuesDuplicateLabelsAndNullLabels()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new ReadOnlyValueLabelCollection<int>(null!));
        _ = Assert.Throws<ArgumentNullException>(() => ReadOnlyValueLabelCollection.Create<int>((IEnumerable<ValueLabel<int>>)null!));

        var duplicateValue = Assert.Throws<ArgumentException>(
            () => new ReadOnlyValueLabelCollection<int>(new List<ValueLabel<int>> { new(1, "one"), new(1, "uno") }));
        Assert.Contains("Duplicate value '1'", duplicateValue.Message, StringComparison.Ordinal);

        var duplicateLabel = Assert.Throws<ArgumentException>(
            () => new ReadOnlyValueLabelCollection<int>(new List<ValueLabel<int>> { new(1, "same"), new(2, "same") }));
        Assert.Contains("Duplicate label 'same'", duplicateLabel.Message, StringComparison.Ordinal);

        _ = Assert.Throws<ArgumentNullException>(
            () => new ReadOnlyValueLabelCollection<int>(new List<ValueLabel<int>> { new(1, null!) }));
    }

    [Fact]
    public void Lookups_HitAndMiss()
    {
        var collection = Labels;

        Assert.Equal(2, collection.Count);
        Assert.Equal("one", collection[1]);
        _ = Assert.Throws<KeyNotFoundException>(() => collection[3]);

        Assert.True(collection.ContainsValue(2));
        Assert.False(collection.ContainsValue(3));
        Assert.True(collection.ContainsLabel("two"));
        Assert.False(collection.ContainsLabel("TWO"));

        Assert.True(collection.TryGetLabel(2, out var label));
        Assert.Equal("two", label);
        Assert.False(collection.TryGetLabel(3, out var missingLabel));
        Assert.Equal(string.Empty, missingLabel);

        Assert.True(collection.TryGetValue("one", out var value));
        Assert.Equal(1, value);
        Assert.False(collection.TryGetValue("three", out var missingValue));
        Assert.Equal(0, missingValue);
    }

    [Fact]
    public void Lookups_RejectANullLabel()
    {
        var collection = Labels;

        _ = Assert.Throws<ArgumentNullException>(() => collection.ContainsLabel(null!));
        _ = Assert.Throws<ArgumentNullException>(() => collection.TryGetValue(null!, out _));
        _ = Assert.Throws<ArgumentNullException>(() => ReadOnlyValueLabelCollection<int>.Empty.ContainsLabel(null!));
        _ = Assert.Throws<ArgumentNullException>(() => ReadOnlyValueLabelCollection<int>.Empty.TryGetValue(null!, out _));
    }

    [Fact]
    public void Contains_NeedsBothValueAndLabelToMatch()
    {
        var collection = Labels;

        Assert.True(Has(collection, new(2, "two")));
        Assert.False(Has(collection, new(2, "one")));
        Assert.False(Has(collection, new(3, "two")));
    }

    [Fact]
    public void Enumerators_YieldThePairsInOrder()
    {
        var collection = Labels;

        var items = CoverageDataEnumeration.NonGeneric<ValueLabel<int>>(collection);

        Assert.Equal([new ValueLabel<int>(1, "one"), new ValueLabel<int>(2, "two")], collection.ToArray());
        Assert.Equal([new ValueLabel<int>(1, "one"), new ValueLabel<int>(2, "two")], items);
    }

    [Fact]
    public void ToValueLabelCollection_ReturnsAnIndependentMutableCopy()
    {
        var collection = Labels;

        var mutable = collection.ToValueLabelCollection();
        mutable.Add(3, "three");
        Assert.True(mutable.Remove((1, "one")));

        Assert.Equal([new ValueLabel<int>(2, "two"), new ValueLabel<int>(3, "three")], mutable.ToArray());
        Assert.Equal([new ValueLabel<int>(1, "one"), new ValueLabel<int>(2, "two")], collection.ToArray());
    }

    // Calls the collection's own Contains: Assert.Contains enumerates instead.
    private static bool Has(ReadOnlyValueLabelCollection<int> collection, ValueLabel<int> item)
    {
        return collection.Contains(item);
    }
}
