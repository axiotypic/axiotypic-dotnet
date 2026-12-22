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
}
