// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// Checks first-match name lookup for mutable and read-only data frames.
/// </summary>
public class DataFrameNameIndexTests
{
    [Fact]
    public void SetSharedColumn_GivesEachFrameItsOwnName()
    {
        var column = Series.Wrap([1, 2, 3], "original");
        var first = DataFrame.Create(column);
        var second = new DataFrame();
        second.SetSharedColumn("other", column);
        first.SetSharedColumn("alias", column);
        column[1] = 7;

        Assert.Same(column, first["original"]);
        Assert.Equal("original", column.Name);
        Assert.Equal("other", second[0].Name);
        Assert.Equal(7, Assert.IsType<Series<int>>(second["other"])[1]);
        Assert.Equal(7, Assert.IsType<Series<int>>(first["alias"])[1]);
        Assert.Throws<ArgumentNullException>("name", () => first.SetSharedColumn(null!, column));
        Assert.Throws<ArgumentNullException>("column", () => first.SetSharedColumn<int>("alias", null!));
        Assert.Throws<NumericsArgumentException>(() => first.SetSharedColumn("alias", Series.Wrap([1])));
        Assert.Equal("alias", first[1].Name);
    }

    [Fact]
    public void Dimensions_FollowTheColumnsOnBothFrames()
    {
        var frame = new DataFrame();
        Check(0, 0);
        frame.SetSharedColumn("x", Series.Wrap([1]));
        Check(1, 1);
        frame.SetSharedColumn("x", Series.Wrap([1, 2, 3]));
        Check(3, 1);
        frame.Add(Series.Repeat("red", 3));
        Check(3, 2);
        frame.Clear();
        Check(0, 0);

        void Check(int rows, int columns)
        {
            var view = frame.AsReadOnly();
            Assert.Equal(rows, frame.RowCount);
            Assert.Equal(columns, frame.ColumnCount);
            Assert.Equal(frame.Rows.Count, frame.RowCount);
            Assert.Equal(frame.Count, frame.ColumnCount);
            Assert.Equal(rows, view.RowCount);
            Assert.Equal(columns, view.ColumnCount);
            Assert.Equal(view.Rows.Count, view.RowCount);
            Assert.Equal(view.Count, view.ColumnCount);
        }
    }

    [Fact]
    public void DataFrame_NamedColumnsNeedOnlyTheFrameAllocation()
    {
        ListCollection<Series> columns = [Series.Create([1], "a"), Series.Create([2], "b")];
        _ = new DataFrame(columns);
        var before = AllocationCounter.Start();
        var frame = new DataFrame(columns);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(frame);

        // The frame holds two references. Allow for the object header and alignment.
        Assert.InRange(allocated, 0, 4 * IntPtr.Size);
    }

    [Fact]
    public void DataFrame_LookupByName_ReturnsCorrectColumn()
    {
        var a = Series.Create([1, 2, 3], "a");
        var b = Series.Create([4, 5, 6], "b");
        var c = Series.Create([7, 8, 9], "c");

        var frame = new DataFrame { a, b, c };

        Assert.Same(a, frame["a"]);
        Assert.Same(b, frame["b"]);
        Assert.Same(c, frame["c"]);
    }

    [Fact]
    public void DataFrame_LookupByName_UnknownName_ReturnsNull()
    {
        var frame = new DataFrame
        {
            Series.Create([1, 2, 3], "a"),
        };

        Assert.Null(frame["missing"]);
    }

    [Fact]
    public void DataFrame_LookupByName_NullName_Throws()
    {
        var frame = new DataFrame();
        _ = Assert.Throws<ArgumentNullException>(() => frame[null!]);
    }

    [Fact]
    public void DataFrame_LookupAfterAdd_FindsNewColumn()
    {
        var frame = new DataFrame
        {
            Series.Create([1, 2, 3], "a"),
        };

        Assert.NotNull(frame["a"]);

        var b = Series.Create([4, 5, 6], "b");
        frame.Add(b);

        Assert.Same(b, frame["b"]);
    }

    [Fact]
    public void DataFrame_LookupAfterInsert_FindsNewColumn_AtCorrectIndex()
    {
        var a = Series.Create([1, 2, 3], "a");
        var c = Series.Create([7, 8, 9], "c");
        var frame = new DataFrame { a, c };

        Assert.NotNull(frame["a"]);

        var b = Series.Create([4, 5, 6], "b");
        frame.Insert(1, b);

        Assert.Same(a, frame["a"]);
        Assert.Same(b, frame["b"]);
        Assert.Same(c, frame["c"]);
        Assert.Equal(0, frame.IndexOf(a));
        Assert.Equal(1, frame.IndexOf(b));
        Assert.Equal(2, frame.IndexOf(c));
    }

    [Fact]
    public void DataFrame_LookupAfterRemove_NoLongerFindsColumn()
    {
        var a = Series.Create([1, 2, 3], "a");
        var b = Series.Create([4, 5, 6], "b");
        var frame = new DataFrame { a, b };

        Assert.NotNull(frame["a"]);
        Assert.True(frame.Remove(a));

        Assert.Null(frame["a"]);
        Assert.Same(b, frame["b"]);
    }

    [Fact]
    public void DataFrame_LookupAfterRemoveAt_NoLongerFindsColumn()
    {
        var a = Series.Create([1, 2, 3], "a");
        var b = Series.Create([4, 5, 6], "b");
        var frame = new DataFrame { a, b };

        Assert.NotNull(frame["a"]);
        frame.RemoveAt(0);

        Assert.Null(frame["a"]);
        Assert.Same(b, frame["b"]);
    }

    [Fact]
    public void DataFrame_LookupAfterClear_FindsNothing()
    {
        var frame = new DataFrame
        {
            Series.Create([1, 2, 3], "a"),
            Series.Create([4, 5, 6], "b"),
        };

        Assert.NotNull(frame["a"]);
        frame.Clear();

        Assert.Null(frame["a"]);
        Assert.Null(frame["b"]);
    }

    [Fact]
    public void DataFrame_LookupAfterIndexerSetByInt_FindsNewColumn()
    {
        var frame = new DataFrame
        {
            Series.Create([1, 2, 3], "a"),
            Series.Create([4, 5, 6], "b"),
        };

        Assert.NotNull(frame["a"]);

        var replacement = Series.Create([7, 8, 9], "renamed");
        frame[0] = replacement;

        Assert.Null(frame["a"]);
        Assert.Same(replacement, frame["renamed"]);
    }

    [Fact]
    public void DataFrame_LookupAfterIndexerSetByName_FindsReplacement()
    {
        var frame = new DataFrame
        {
            Series.Create([1, 2, 3], "a"),
            Series.Create([4, 5, 6], "b"),
        };

        var replacement = Series.Create([7, 8, 9]);
        frame["a"] = replacement;

        Assert.Same(replacement, frame["a"]);
        Assert.Equal("a", replacement.Name);
    }

    [Fact]
    public void DataFrame_DuplicateNames_FirstWins()
    {
        var first = Series.Create([1, 2, 3], "dup");
        var second = Series.Create([4, 5, 6], "dup");

        var frame = new DataFrame { first, second };

        Assert.Same(first, frame["dup"]);
    }

    [Fact]
    public void DataFrame_DuplicateNames_RemoveFirst_LookupFindsSecond()
    {
        var first = Series.Create([1, 2, 3], "dup");
        var second = Series.Create([4, 5, 6], "dup");

        var frame = new DataFrame { first, second };

        Assert.Same(first, frame["dup"]);

        Assert.True(frame.Remove(first));

        Assert.Same(second, frame["dup"]);
    }

    [Fact]
    public void DataFrame_EarlierColumnRenamedToMatch_LooksUpAndReplacesFirstMatch()
    {
        var first = Series.Create([1], "first");
        var second = Series.Create([2], "second");
        var frame = new DataFrame { first, second };
        Assert.Same(second, frame["second"]);

        first.Name = "second";
        Assert.Same(first, frame["second"]);

        var replacement = Series.Create([3]);
        frame["second"] = replacement;
        Assert.Same(replacement, frame[0]);
        Assert.Same(second, frame[1]);
    }

    [Fact]
    public void DataFrame_SharedColumnCollectionShrinks_LooksUpCurrentColumns()
    {
        var first = Series.Create([1], "first");
        var second = Series.Create([2], "second");
        ListCollection<Series> columns = [first, second];
        var frame = new DataFrame(columns);
        Assert.Same(second, frame["second"]);

        columns.RemoveAt(0);
        Assert.Same(second, frame["second"]);
        Assert.Null(frame["first"]);
    }

    [Fact]
    public void DataFrame_NameMutatedExternally_LookupByOldName_ReturnsNull()
    {
        var a = Series.Create([1, 2, 3], "a");
        var frame = new DataFrame { a };

        Assert.Same(a, frame["a"]);

        a.Name = "renamed";

        Assert.Null(frame["a"]);
    }

    [Fact]
    public void DataFrame_NameMutatedExternally_LookupByNewName_ReturnsColumn()
    {
        var a = Series.Create([1, 2, 3], "a");
        var frame = new DataFrame { a };

        Assert.Same(a, frame["a"]);

        a.Name = "renamed";

        Assert.Same(a, frame["renamed"]);
    }

    [Fact]
    public void DataFrame_NameClearedExternally_LookupByOldNameReturnsNull()
    {
        var a = Series.Create([1, 2, 3], "a");
        var frame = new DataFrame { a };

        a.Name = null;

        Assert.Null(frame["a"]);
    }

    [Fact]
    public void DataFrame_LookupBeforeAndAfterMutation_AreConsistent()
    {
        // End-to-end smoke test: a sequence of mutations interleaved with lookups.
        var frame = new DataFrame();
        var a = Series.Create([1, 2, 3], "a");
        var b = Series.Create([4, 5, 6], "b");
        var c = Series.Create([7, 8, 9], "c");

        frame.Add(a);
        Assert.Same(a, frame["a"]);

        frame.Add(b);
        Assert.Same(b, frame["b"]);

        frame.Insert(1, c);
        Assert.Same(a, frame["a"]);
        Assert.Same(b, frame["b"]);
        Assert.Same(c, frame["c"]);

        _ = frame.Remove(a);
        Assert.Null(frame["a"]);
        Assert.Same(b, frame["b"]);
        Assert.Same(c, frame["c"]);
    }

    [Fact]
    public void DataFrame_AddUnnamedColumn_SkipsManyTakenNumbers()
    {
        // One wide frame and many narrow ones have the same number of columns. Scanning the columns for each candidate name
        // would take quadratic time, and so much longer for the wide frame.
        const int Frames = 40;
        const int Count = 100;
        var wide = Create(Frames * Count);
        var narrow = Enumerable.Range(0, Frames).Select(_ => Create(Count)).ToArray();
        TimeRatio.AssertAtMost(5, () => AddAndRemove(wide), () => Array.ForEach(narrow, AddAndRemove));

        wide.Insert(0, Series.Create([3]));
        Assert.Equal("0", wide[0].Name);

        // The names are the numbers from the position of the next column, so that column finds all of them taken.
        static DataFrame Create(int count) => [.. Enumerable.Range(count, count).Select(i => Series.Create([1], $"{i}"))];

        static void AddAndRemove(DataFrame frame)
        {
            var count = frame.Count;
            for (var i = 0; i < 100; i++)
            {
                frame.Add(Series.Create([2]));
                Assert.Equal($"{2 * count}", frame[^1].Name);
                frame.RemoveAt(count);
            }
        }
    }

    [Fact]
    public void ReadOnlyDataFrame_LookupByName_ReturnsCorrectColumn()
    {
        ReadOnlyDataFrame frame =
        [
            Series.Create([1, 2, 3], "a").AsReadOnly(),
            Series.Create([4, 5, 6], "b").AsReadOnly(),
            Series.Create([7, 8, 9], "c").AsReadOnly(),
        ];

        Assert.Equal("a", frame["a"]?.Name);
        Assert.Equal("b", frame["b"]?.Name);
        Assert.Equal("c", frame["c"]?.Name);
    }

    [Fact]
    public void ReadOnlyDataFrame_LookupByName_UnknownName_ReturnsNull()
    {
        ReadOnlyDataFrame frame =
        [
            Series.Create([1, 2, 3], "a").AsReadOnly(),
        ];

        Assert.Null(frame["missing"]);
    }

    [Fact]
    public void ReadOnlyDataFrame_LookupByName_NullName_Throws()
    {
        ReadOnlyDataFrame frame =
        [
            Series.Create([1, 2, 3], "a").AsReadOnly(),
        ];

        _ = Assert.Throws<ArgumentNullException>(() => frame[null!]);
    }

    [Fact]
    public void ReadOnlyDataFrame_LookupByName_EmptyFrame_ReturnsNull()
    {
        var frame = ReadOnlyDataFrame.Empty;
        Assert.Null(frame["anything"]);
    }

    [Fact]
    public void ReadOnlyDataFrame_DuplicateNames_FirstWins()
    {
        ReadOnlyDataFrame frame =
        [
            Series.Create([1, 2, 3], "dup").AsReadOnly(),
            Series.Create([4, 5, 6], "dup").AsReadOnly(),
        ];

        Assert.Same(frame[0], frame["dup"]);
    }

    [Fact]
    public void ReadOnlyDataFrame_FromMutableFrame_NameLookupsAgree()
    {
        var mutable = new DataFrame
        {
            Series.Create([1, 2, 3], "a"),
            Series.Create([4, 5, 6], "b"),
        };

        var ro = mutable.AsReadOnly();

        Assert.Equal(mutable["a"]!.Name, ro["a"]?.Name);
        Assert.Equal(mutable["b"]!.Name, ro["b"]?.Name);
        Assert.Null(ro["c"]);
    }
}
