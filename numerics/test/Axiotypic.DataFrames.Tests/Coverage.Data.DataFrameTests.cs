// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Collections.Generic;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public class CoverageDataDataFrameTests
{
    [Fact]
    public void DefaultConstructor_CreatesAnEmptyUnnamedWritableFrame()
    {
        var frame = new DataFrame();

        Assert.Null(frame.Name);
        Assert.Empty(frame);
        Assert.Empty(frame.Rows);
        Assert.Null(frame["anything"]);
        Assert.False(((ICollection<Series>)frame).IsReadOnly);
        Assert.Empty(frame.AsReadOnly());
    }

    [Fact]
    public void Name_CanBeSetAndCleared()
    {
        var frame = new DataFrame("first");
        Assert.Equal("first", frame.Name);

        frame.Name = "second";
        Assert.Equal("second", frame.Name);

        frame.Name = null;
        Assert.Null(frame.Name);
    }

    [Fact]
    public void Constructor_WithNullColumns_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>("columns", () => new DataFrame((ListCollection<Series>)null!));
        _ = Assert.Throws<ArgumentNullException>("columns", () => new DataFrame(null!, "name"));
        _ = Assert.Throws<ArgumentNullException>("columns", () => new DataFrame([null!]));
        _ = Assert.Throws<ArgumentNullException>(() => DataFrame.Create((ListCollection<Series>)null!));
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(3, 2)]
    [InlineData(0, 1)]
    public void Constructor_WithColumnsOfDifferentLengths_ThrowsNumericsArgumentException(int first, int second)
    {
        var ex = Assert.Throws<NumericsArgumentException>(
            () => new DataFrame([Series.Create(new int[first]), Series.Create(new int[second])]));

        Assert.Equal("Each collection must have the same length.", ex.Message);
    }

    [Fact]
    public void Constructor_NamesUnnamedColumnsByPositionSkippingNamesInUse()
    {
        var frame = new DataFrame(
        [
            Series.Create([1]),
            Series.Create([2], "2"),
            Series.Create([3]),
            Series.Create([4]),
        ]);

        Assert.Equal(["0", "2", "3", "4"], frame.Select(static column => column.Name));
    }

    [Fact]
    public void Create_WithACollection_WrapsItAndKeepsTheName()
    {
        ListCollection<Series> columns = [Series.Create([1, 2], "a")];

        var unnamed = DataFrame.Create(columns);
        var named = DataFrame.Create(columns, "frame");

        Assert.Null(unnamed.Name);
        Assert.Equal("frame", named.Name);
        Assert.Same(columns[0], unnamed[0]);
        Assert.Same(columns[0], named["a"]);
    }

    [Fact]
    public void Create_WithASpan_CopiesTheColumnList()
    {
        Series[] columns = [Series.Create([1, 2], "a"), Series.Create([3, 4], "b")];

        var frame = DataFrame.Create((ReadOnlySpan<Series>)columns);
        columns[0] = Series.Create([9, 9], "z");

        Assert.Equal(["a", "b"], frame.Select(static column => column.Name));
        Assert.Null(frame["z"]);
    }

    [Fact]
    public void Create_WithColumns_SharesTheSeriesAndCopiesTheArray()
    {
        var a = Series.Create([1, 2], "a");
        var b = Series.Create([1.5, 2.5]);
        Series[] columns = [a, b];

        var frame = DataFrame.Create(columns);
        columns[0] = Series.Create([9, 9], "z");

        Assert.Null(frame.Name);
        Assert.Equal([a, b], frame);
        Assert.Equal("1", b.Name);
        Assert.Equal([a, b], DataFrame.Create(a, b));
        Assert.Same(a, Assert.Single(DataFrame.Create(a)));
        Assert.Empty(DataFrame.Create());
    }

    [Fact]
    public void Create_WithColumns_RejectsANullColumnAndColumnsOfDifferentLengths()
    {
        var a = Series.Create([1, 2], "a");

        _ = Assert.Throws<ArgumentNullException>("columns", () => DataFrame.Create(a, null!));
        _ = Assert.Throws<NumericsArgumentException>(() => DataFrame.Create(a, Series.Create([1, 2, 3])));
    }

    [Fact]
    public void Create_AcceptsEveryKindOfColumnList()
    {
        // An overload can make a call ambiguous, or choose another method for it, so this has one call of each form.
        var a = Series.Create([1, 2], "a");
        var b = Series.Create([1.5, 2.5], "b");
        Series[] columns = [a, b];
        Series<int>[] sameType = [a, a];
        List<Series> list = [a, b];
        Series[]? none = null;
        DataFrame expression = [a, b];

        Assert.Equal([a, b], expression);
        Assert.Equal([a, b], DataFrame.Create([a, b]));
        Assert.Equal([a, b], DataFrame.Create([.. list]));
        Assert.Equal([a, b], DataFrame.Create(list.ToArray()));
        Assert.Equal([a, b], DataFrame.Create(columns: columns));
        Assert.Equal([a, b], DataFrame.Create(columns.AsSpan()));
        Assert.Equal([a, a], DataFrame.Create(sameType));
        Assert.Equal("named", DataFrame.Create([a, b], "named").Name);
        Assert.Equal([a, b], DataFrame.Create(new() { a, b }, null));
        Assert.Equal([a, b], DataFrame.Create(new(list), default));
        Assert.Empty(DataFrame.Create([]));
        Assert.Empty(DataFrame.Create(none));
    }

    [Fact]
    public void Add_RejectsNullAndAColumnOfADifferentLength()
    {
        var frame = new DataFrame { Series.Create([1, 2], "a") };

        _ = Assert.Throws<ArgumentNullException>(() => frame.Add(null!));
        var ex = Assert.Throws<NumericsArgumentException>(() => frame.Add(Series.Create([1, 2, 3], "b")));

        Assert.Equal("Column length 3 does not match the data frame's column length of 2.", ex.Message);
        _ = Assert.Single(frame);
        Assert.Null(frame["b"]);
    }

    [Fact]
    public void Add_KeepsAnExistingNameAndNamesAnUnnamedColumnByPosition()
    {
        var named = Series.Create([1, 2], "named");
        var unnamed = Series.Create([3, 4]);

        var frame = new DataFrame { named, unnamed };

        Assert.Equal("named", named.Name);
        Assert.Equal("1", unnamed.Name);
        Assert.Same(unnamed, frame["1"]);
    }

    [Fact]
    public void Insert_RejectsNullAnIndexOutOfRangeAndAColumnOfADifferentLength()
    {
        var frame = new DataFrame { Series.Create([1, 2], "a") };

        _ = Assert.Throws<ArgumentNullException>(() => frame.Insert(0, null!));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame.Insert(-1, Series.Create([1, 2])));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame.Insert(2, Series.Create([1, 2])));
        _ = Assert.Throws<NumericsArgumentException>(() => frame.Insert(0, Series.Create([1])));

        _ = Assert.Single(frame);
    }

    [Fact]
    public void Insert_PlacesTheColumnAtTheIndex()
    {
        var a = Series.Create([1, 2], "a");
        var b = Series.Create([3, 4], "b");
        var c = Series.Create([5, 6], "c");
        var frame = new DataFrame { a, c };

        frame.Insert(1, b);
        frame.Insert(3, Series.Create([7, 8], "d"));

        Assert.Equal(["a", "b", "c", "d"], frame.Select(static column => column.Name));
        Assert.Equal(1, frame.IndexOf(b));
        Assert.Same(b, frame["b"]);
    }

    [Fact]
    public void Insert_NamesAnUnnamedColumnWithTheFirstFreeNumberFromItsPosition()
    {
        for (var trial = 0; trial < 200; trial++)
        {
            var draws = GeneratedSamples.CreateChoices(trial, 90, 30);
            var frame = new DataFrame();
            var names = new List<string?>();

            for (var i = 0; i < 30; i++)
            {
                var index = draws[i] % (names.Count + 1);
                var given = draws[30 + i] % 3 == 0 ? $"{draws[60 + i]}" : null;
                var expected = given;

                for (var number = index; expected is null; number++)
                {
                    expected = names.Contains($"{number}") ? null : $"{number}";
                }

                frame.Insert(index, Series.Create([1], given));
                names.Insert(index, expected);

                Assert.Equal(names, frame.Select(static column => column.Name));
            }

            // A column without a name takes no number.
            frame[0].Name = null;
            names[0] = null;
            var free = Enumerable.Range(0, 100).First(number => !names.Contains($"{number}"));
            frame.Insert(0, Series.Create([1]));
            Assert.Equal($"{free}", frame[0].Name);
        }
    }

    [Fact]
    public void IndexerByPosition_Get_OutOfRange_ThrowsArgumentOutOfRangeException()
    {
        var frame = new DataFrame { Series.Create([1, 2], "a") };

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame[-1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame[1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new DataFrame()[0]);
    }

    [Fact]
    public void IndexerByPosition_Set_RejectsNullAndAColumnOfADifferentLength()
    {
        var a = Series.Create([1, 2], "a");
        var b = Series.Create([3, 4], "b");
        var frame = new DataFrame { a, b };

        _ = Assert.Throws<ArgumentNullException>(() => frame[0] = null!);
        _ = Assert.Throws<NumericsArgumentException>(() => frame[0] = Series.Create([1, 2, 3]));
        _ = Assert.Throws<NumericsArgumentException>(() => frame[1] = Series.Create([1, 2, 3]));

        Assert.Same(a, frame[0]);
        Assert.Same(b, frame[1]);
    }

    [Fact]
    public void IndexerByPosition_Set_KeepsAnExistingNameAndNamesAnUnnamedColumn()
    {
        var frame = new DataFrame { Series.Create([1, 2], "a"), Series.Create([3, 4], "b") };
        var named = Series.Create([5, 6], "named");
        var unnamed = Series.Create([7, 8]);

        frame[0] = named;
        frame[1] = unnamed;

        Assert.Equal("named", named.Name);
        Assert.Equal("1", unnamed.Name);
        Assert.Same(named, frame["named"]);
        Assert.Null(frame["a"]);
        Assert.Null(frame["b"]);
    }

    [Fact]
    public void IndexerByName_Set_RejectsANullColumn()
    {
        var frame = new DataFrame { Series.Create([1, 2], "a") };

        _ = Assert.Throws<ArgumentNullException>(() => frame["a"] = null!);
        _ = Assert.Throws<ArgumentNullException>(() => frame["new"] = null!);

        _ = Assert.Single(frame);
    }

    [Fact]
    public void IndexerByName_Set_ReplacesAnyColumnOfTheFrameInPlace()
    {
        var frame = new DataFrame { Series.Create([1, 2], "a"), Series.Create([3, 4], "b"), Series.Create([5, 6], "c") };
        var replacement = Series.Create([7, 8]);

        frame["b"] = replacement;

        Assert.Equal(["a", "b", "c"], frame.Select(static column => column.Name));
        Assert.Same(replacement, frame[1]);
        _ = Assert.Throws<NumericsArgumentException>(() => frame["c"] = Series.Create([1]));
        _ = Assert.Throws<NumericsArgumentException>(() => frame["a"] = Series.Create([1]));
    }

    [Fact]
    public void DuplicateColumnNames_AreAllowed_AndNameLookupsUseTheFirstColumn()
    {
        var first = Series.Create([1, 2], "same");
        var second = Series.Create([3, 4], "same");
        var frame = new DataFrame { first, second };
        var replacement = Series.Create([5, 6]);

        Assert.Same(first, frame["same"]);

        frame["same"] = replacement;

        Assert.Equal(2, frame.Count);
        Assert.Same(replacement, frame[0]);
        Assert.Same(second, frame[1]);
        Assert.Same(replacement, frame["same"]);
        Assert.Equal("same", replacement.Name);
    }

    [Theory]
    [InlineData("b")]
    [InlineData("new")]
    public void IndexerByName_Set_RejectsAColumnThatTheFrameHoldsUnderAnotherName(string name)
    {
        var a = Series.Create([1, 2], "a");
        var frame = new DataFrame { a, Series.Create([3, 4], "b") };

        _ = Assert.Throws<NumericsArgumentException>(() => frame[name] = a);

        Assert.Equal(["a", "b"], frame.Select(static column => column.Name));
        Assert.Same(a, frame["a"]);

        frame[name] = a.WithName(name);

        Assert.Equal([1, 2], ((Series<int>)frame["a"]!).ToArray());
        Assert.Equal([1, 2], ((Series<int>)frame[name]!).ToArray());
    }

    [Fact]
    public void IndexerByName_Set_AcceptsAColumnUnderItsOwnName_AndOneThatOnlyEqualsAColumn()
    {
        var a = Series.Create([1, 2], "a");
        var frame = new DataFrame { a };

        frame["a"] = a;
        Assert.Same(a, Assert.Single(frame));

        frame["b"] = Series.Create([1, 2], "a");
        Assert.Equal(["a", "b"], frame.Select(static column => column.Name));
    }

    [Fact]
    public void Lookups_ByNameAreCaseSensitive()
    {
        var frame = new DataFrame { Series.Create([1, 2], "Value") };

        Assert.NotNull(frame["Value"]);
        Assert.Null(frame["value"]);
        Assert.Null(frame[string.Empty]);
    }

    [Fact]
    public void Remove_OfAColumnThatIsNotInTheFrame_ReturnsFalseAndKeepsTheFrame()
    {
        var a = Series.Create([1, 2], "a");
        var frame = new DataFrame { a };

        Assert.False(frame.Remove(Series.Create([9, 9], "other")));

        Assert.Same(a, frame["a"]);
        Assert.True(frame.Remove(a));
        Assert.Empty(frame);
    }

    [Fact]
    public void RemoveAt_OutOfRange_ThrowsArgumentOutOfRangeException()
    {
        var frame = new DataFrame { Series.Create([1, 2], "a") };

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame.RemoveAt(1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame.RemoveAt(-1));
        _ = Assert.Single(frame);
    }

    [Fact]
    public void Contains_IndexOf_AndCopyTo_UseTheColumnInstances()
    {
        var a = Series.Create([1, 2], "a");
        var b = Series.Create([3, 4], "b");
        var absent = Series.Create([5, 6], "absent");
        var frame = new DataFrame { a, b };

        var hasB = frame.Contains(b);
        var hasAbsent = frame.Contains(absent);
        Assert.True(hasB);
        Assert.False(hasAbsent);
        Assert.Equal(1, frame.IndexOf(b));
        Assert.Equal(-1, frame.IndexOf(absent));

        var copy = new Series[3];
        frame.CopyTo(copy, 1);
        Assert.Null(copy[0]);
        Assert.Same(a, copy[1]);
        Assert.Same(b, copy[2]);
    }

    [Fact]
    public void Clear_RemovesEveryColumn_AndANewColumnMayHaveAnyLength()
    {
        var frame = new DataFrame("frame") { Series.Create([1, 2], "a") };

        frame.Clear();
        frame.Add(Series.Create([1, 2, 3], "longer"));

        Assert.Equal("frame", frame.Name);
        _ = Assert.Single(frame);
        Assert.Equal(3, frame.Rows.Count);
        Assert.Null(frame["a"]);
    }

    [Fact]
    public void NonGenericEnumerator_YieldsTheColumnsInOrder()
    {
        var a = Series.Create([1, 2], "a");
        var b = Series.Create([3, 4], "b");
        var frame = new DataFrame { a, b };

        var columns = CoverageDataEnumeration.NonGeneric<Series>(frame);

        Assert.Equal(2, columns.Length);
        Assert.Same(a, columns[0]);
        Assert.Same(b, columns[1]);
    }

    [Fact]
    public void ReadOnlyInterface_ExposesTheSameColumns()
    {
        var a = Series.Create([1, 2], "a");
        var b = Series.Create([3.5, 4.5], "b");
        IReadOnlyDataFrame frame = new DataFrame("frame") { a, b };

        Assert.Equal("frame", frame.Name);
        Assert.Equal(2, frame.Count);
        Assert.Same(a, frame[0]);
        Assert.Same(b, frame["b"]);
        Assert.Null(frame["missing"]);
        Assert.Equal([a, b], frame.GetReadOnlySeriesEnumerable());
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame[2]);
    }

    [Fact]
    public void AFrameOverAnEmptyCollection_CanChange()
    {
        ICollection<Series> frame = new DataFrame(new ListCollection<Series>());

        Assert.False(frame.IsReadOnly);
        frame.Add(Series.Create([1, 2], "a"));
        Assert.Equal("a", Assert.Single(frame).Name);
    }

    [Fact]
    public void AsReadOnly_RejectsAColumnWhoseCategoryWasRemoved()
    {
        CategorySet<string> categories = ["a", "b"];
        var frame = new DataFrame { Series.Create(["a", "b"], "column", categories) };
        _ = categories.Remove("b");

        _ = Assert.Throws<NumericsArgumentException>(() => frame.AsReadOnly());
        _ = Assert.Throws<NumericsArgumentException>(() => new DataFrameCollection([frame]).AsReadOnly());
    }

    [Fact]
    public void AsReadOnly_SharesTheColumnData_ButNotTheColumnList()
    {
        var values = Series.Create([1, 2], "values");
        var frame = new DataFrame("frame") { values };

        var readOnly = frame.AsReadOnly();
        values[0] = 42;
        frame.Add(Series.Create([3, 4], "later"));

        _ = Assert.Single(readOnly);
        Assert.Equal(42, Assert.IsType<ReadOnlySeries<int>>(readOnly["values"])[0]);
        Assert.Null(readOnly["later"]);
    }
}

internal static class CoverageDataEnumeration
{
    // Enumerates through the non-generic IEnumerable. Enumerable.Cast would use the generic enumerator instead.
    public static T[] NonGeneric<T>(IEnumerable source)
    {
        var items = new List<T>();

        foreach (var item in source)
        {
            items.Add(Assert.IsAssignableFrom<T>(item));
        }

        return [.. items];
    }
}
