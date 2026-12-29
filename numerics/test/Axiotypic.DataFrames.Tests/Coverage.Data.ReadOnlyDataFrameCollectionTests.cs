// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public class CoverageDataReadOnlyDataFrameCollectionTests
{
    [Fact]
    public void Constructor_RejectsNullFrames()
    {
        _ = Assert.Throws<ArgumentNullException>("dataFrames", () => new ReadOnlyDataFrameCollection([null!]));
    }

    [Fact]
    public void Empty_HasNoFramesAndNoName()
    {
        Assert.Empty(ReadOnlyDataFrameCollection.Empty);
        Assert.Null(ReadOnlyDataFrameCollection.Empty.Name);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ReadOnlyDataFrameCollection.Empty[0]);
    }

    [Fact]
    public void Constructor_WithNull_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new ReadOnlyDataFrameCollection(null!));
        _ = Assert.Throws<ArgumentNullException>(() => new ReadOnlyDataFrameCollection(null!, "set"));
    }

    [Fact]
    public void Constructor_KeepsTheNameAndTheFrameOrder()
    {
        var first = ReadOnlyDataFrame.Create([ReadOnlySeries.Create([1, 2], "a")]);
        var second = ReadOnlyDataFrame.Empty;

        var set = new ReadOnlyDataFrameCollection([first, second], "set");

        Assert.Equal("set", set.Name);
        Assert.Equal(2, set.Count);
        Assert.Same(first, set[0]);
        Assert.Same(second, set[1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => set[2]);
    }

    [Fact]
    public void Create_WithASpan_CopiesTheFrameList()
    {
        var first = ReadOnlyDataFrame.Create([ReadOnlySeries.Create([1, 2], "a")]);
        ReadOnlyDataFrame[] frames = [first, ReadOnlyDataFrame.Empty];

        var set = ReadOnlyDataFrameCollection.Create((ReadOnlySpan<ReadOnlyDataFrame>)frames);
        frames[0] = ReadOnlyDataFrame.Empty;

        Assert.Null(set.Name);
        Assert.Equal(2, set.Count);
        Assert.Same(first, set[0]);
    }

    [Fact]
    public void CollectionExpression_CreatesASetOfTheFrames()
    {
        var first = ReadOnlyDataFrame.Create([ReadOnlySeries.Create([1, 2], "a")]);

        ReadOnlyDataFrameCollection set = [first];

        Assert.Same(first, Assert.Single(set));
    }

    [Fact]
    public void NonGenericEnumerator_YieldsTheFramesInOrder()
    {
        var first = ReadOnlyDataFrame.Create([ReadOnlySeries.Create([1, 2], "a")]);
        ReadOnlyDataFrameCollection set = [first, ReadOnlyDataFrame.Empty];

        var frames = CoverageDataEnumeration.NonGeneric<ReadOnlyDataFrame>(set);

        Assert.Equal(2, frames.Length);
        Assert.Same(first, frames[0]);
        Assert.Same(ReadOnlyDataFrame.Empty, frames[1]);
    }
}
