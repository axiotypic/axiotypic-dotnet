// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;

namespace Axiotypic.DataFrames;

public class CoverageDataDataFrameCollectionTests
{
    [Fact]
    public void DefaultConstructor_CreatesAnEmptyUnnamedWritableSet()
    {
        var set = new DataFrameCollection();

        Assert.Null(set.Name);
        Assert.Empty(set);
        Assert.False(set.IsReadOnly);
        Assert.Empty(set.AsReadOnly());
    }

    [Fact]
    public void Constructor_RejectsNullAndANullFrame()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new DataFrameCollection((ListCollection<DataFrame>)null!));
        _ = Assert.Throws<ArgumentNullException>(
            "dataFrames", () => new DataFrameCollection([new DataFrame("a"), null!], "set"));
    }

    [Fact]
    public void Constructor_WrapsTheCollection()
    {
        var first = new DataFrame("first");
        ListCollection<DataFrame> frames = [first];

        var set = new DataFrameCollection(frames, "set");
        frames.Add(new DataFrame("second"));

        Assert.Equal("set", set.Name);
        Assert.Equal(2, set.Count);
        Assert.Same(first, set[0]);
        Assert.Equal("second", set[1].Name);
    }

    [Fact]
    public void ASetOverAnEmptyCollection_CanChange()
    {
        var set = new DataFrameCollection(new ListCollection<DataFrame>());

        Assert.False(set.IsReadOnly);
        set.Add(new DataFrame("first"));
        Assert.Equal("first", Assert.Single(set).Name);
    }

    [Fact]
    public void Indexer_Set_ReplacesTheFrameAndRejectsNull()
    {
        var first = new DataFrame("first");
        var replacement = new DataFrame("replacement");
        var set = new DataFrameCollection { first };

        set[0] = replacement;

        Assert.Same(replacement, set[0]);
        _ = Assert.Throws<ArgumentNullException>(() => set[0] = null!);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => set[1] = first);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => set[1]);
        Assert.Same(replacement, Assert.Single(set));
    }

    [Fact]
    public void Add_AndInsert_RejectNull()
    {
        var set = new DataFrameCollection("set");

        _ = Assert.Throws<ArgumentNullException>(() => set.Add(null!));
        _ = Assert.Throws<ArgumentNullException>(() => set.Insert(0, null!));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => set.Insert(1, new DataFrame()));

        Assert.Empty(set);
    }

    [Fact]
    public void Contains_IndexOf_Remove_AndRemoveAt_UseTheFrameInstances()
    {
        var first = new DataFrame("first");
        var second = new DataFrame("second");
        var absent = new DataFrame("first");
        var set = new DataFrameCollection { first, second };

        var hasSecond = set.Contains(second);
        var hasAbsent = set.Contains(absent);
        Assert.True(hasSecond);
        Assert.False(hasAbsent);
        Assert.Equal(-1, set.IndexOf(absent));
        Assert.False(set.Remove(absent));

        set.RemoveAt(0);

        Assert.Same(second, Assert.Single(set));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => set.RemoveAt(1));
    }

    [Fact]
    public void NonGenericEnumerator_YieldsTheFramesInOrder()
    {
        var first = new DataFrame("first");
        var second = new DataFrame("second");
        var set = new DataFrameCollection { first, second };

        var frames = CoverageDataEnumeration.NonGeneric<DataFrame>(set);

        Assert.Equal(2, frames.Length);
        Assert.Same(first, frames[0]);
        Assert.Same(second, frames[1]);
    }

    [Fact]
    public void AsReadOnly_TakesASnapshotOfTheFrameList()
    {
        var set = new DataFrameCollection("set") { new DataFrame("first") { Series.Create([1, 2], "values") } };

        var readOnly = set.AsReadOnly();
        set.Add(new DataFrame("second"));

        Assert.Equal("set", readOnly.Name);
        var frame = Assert.Single(readOnly);
        Assert.Equal("first", frame.Name);
        Assert.Equal([1, 2], Assert.IsType<ReadOnlySeries<int>>(frame["values"]).AsReadOnlySpan().ToArray());
    }
}
