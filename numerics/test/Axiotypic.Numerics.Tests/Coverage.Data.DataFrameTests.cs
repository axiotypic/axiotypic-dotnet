// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Collections.Generic;

namespace Axiotypic.Numerics;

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
        _ = Assert.Throws<ArgumentNullException>(() => new DataFrame((ListCollection<Series>)null!));
        _ = Assert.Throws<ArgumentNullException>(() => new DataFrame(null!, "name"));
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

        _ = Assert.Throws<ArgumentNullException>(() => DataFrame.Create(a, null!));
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
    public void AFrameOverAReadOnlyCollection_ReportsReadOnly()
    {
        ICollection<Series> frame = new DataFrame(ListCollection<Series>.Empty);

        Assert.True(frame.IsReadOnly);
        Assert.Empty(frame);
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

public class CoverageDataReadOnlyDataFrameTests
{
    [Fact]
    public void Empty_HasNoColumnsRowsOrCells()
    {
        var frame = ReadOnlyDataFrame.Empty;

        Assert.Null(frame.Name);
        Assert.Empty(frame);
        Assert.Empty(frame.Rows);
        Assert.Equal(0, frame.FlattenedLength);
        Assert.Null(frame["anything"]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame[0]);
    }

    [Fact]
    public void Constructor_WithNullColumns_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new ReadOnlyDataFrame(null!));
        _ = Assert.Throws<ArgumentNullException>(() => new ReadOnlyDataFrame(null!, "name"));
    }

    [Fact]
    public void Constructor_WithColumnsOfDifferentLengths_ThrowsNumericsArgumentException()
    {
        var ex = Assert.Throws<NumericsArgumentException>(
            () => new ReadOnlyDataFrame([ReadOnlySeries.Create([1, 2]), ReadOnlySeries.Create([1.5])]));

        Assert.Equal("Each collection must have the same length.", ex.Message);
        _ = Assert.Throws<NumericsArgumentException>(
            () => ReadOnlyDataFrame.Create([ReadOnlySeries.Create([1, 2]), ReadOnlySeries.Create<int>([])]));
    }

    [Fact]
    public void Constructor_KeepsTheNameAndTheColumnOrder()
    {
        var a = ReadOnlySeries.Create([1, 2, 3], "a");
        var b = ReadOnlySeries.Create([1.5, 2.5, 3.5], "b");

        var frame = new ReadOnlyDataFrame([a, b], "frame");

        Assert.Equal("frame", frame.Name);
        Assert.Equal(2, frame.Count);
        Assert.Same(a, frame[0]);
        Assert.Same(b, frame[1]);
        Assert.Same(b, frame["b"]);
        Assert.Null(frame["B"]);
        Assert.Equal(6, frame.FlattenedLength);
        Assert.Equal(3, frame.Rows.Count);
    }

    [Fact]
    public void FlattenedLength_RejectsOverflowWhenColumnsShareStorage()
    {
        var column = new ReadOnlySeries<byte>(new byte[65536]);
        var frame = new ReadOnlyDataFrame([.. Enumerable.Repeat(column, 32768)]);
        _ = Assert.Throws<OverflowException>(() => frame.FlattenedLength);
    }

    [Fact]
    public void FlattenedLength_OfAFrameOfEmptyColumns_IsZero()
    {
        var frame = new ReadOnlyDataFrame([ReadOnlySeries.Create<int>([], "a"), ReadOnlySeries.Create<int>([], "b")]);

        Assert.Equal(2, frame.Count);
        Assert.Equal(0, frame.FlattenedLength);
        Assert.Empty(frame.Rows);
    }

    [Fact]
    public void Create_WithASpan_CopiesTheColumnList()
    {
        ReadOnlySeries[] columns = [ReadOnlySeries.Create([1, 2], "a"), ReadOnlySeries.Create([3, 4], "b")];

        var frame = ReadOnlyDataFrame.Create((ReadOnlySpan<ReadOnlySeries>)columns);
        columns[0] = ReadOnlySeries.Create([9, 9], "z");

        Assert.Null(frame.Name);
        Assert.Equal(["a", "b"], frame.Select(static column => column.Name));
    }

    [Fact]
    public void Create_WithColumns_SharesTheSeriesAndCopiesTheArray()
    {
        var a = ReadOnlySeries.Create([1, 2], "a");
        var b = ReadOnlySeries.Create([1.5, 2.5]);
        ReadOnlySeries[] columns = [a, b];

        var frame = ReadOnlyDataFrame.Create(columns);
        columns[0] = ReadOnlySeries.Create([9, 9], "z");

        Assert.Null(frame.Name);
        Assert.Equal([a, b], frame);
        Assert.Null(b.Name);
        Assert.Equal([a, b], ReadOnlyDataFrame.Create(a, b));
        Assert.Same(a, Assert.Single(ReadOnlyDataFrame.Create(a)));
        Assert.Empty(ReadOnlyDataFrame.Create());
    }

    [Fact]
    public void Create_WithColumns_RejectsANullColumnAndColumnsOfDifferentLengths()
    {
        var a = ReadOnlySeries.Create([1, 2], "a");

        _ = Assert.Throws<ArgumentNullException>(() => ReadOnlyDataFrame.Create(a, null!));
        _ = Assert.Throws<NumericsArgumentException>(
            () => ReadOnlyDataFrame.Create(a, ReadOnlySeries.Create([1, 2, 3])));
    }

    [Fact]
    public void Create_AcceptsEveryKindOfColumnList()
    {
        // An overload can make a call ambiguous, or choose another method for it, so this has one call of each form.
        var a = ReadOnlySeries.Create([1, 2], "a");
        var b = ReadOnlySeries.Create([1.5, 2.5], "b");
        ReadOnlySeries[] columns = [a, b];
        ReadOnlySeries<int>[] sameType = [a, a];
        List<ReadOnlySeries> list = [a, b];
        ReadOnlySeries[]? none = null;
        ReadOnlyDataFrame expression = [a, b];

        Assert.Equal([a, b], expression);
        Assert.Equal([a, b], ReadOnlyDataFrame.Create([a, b]));
        Assert.Equal([a, b], ReadOnlyDataFrame.Create([.. list]));
        Assert.Equal([a, b], ReadOnlyDataFrame.Create(list.ToArray()));
        Assert.Equal([a, b], ReadOnlyDataFrame.Create(columns: columns));
        Assert.Equal([a, b], ReadOnlyDataFrame.Create(columns.AsSpan()));
        Assert.Equal([a, a], ReadOnlyDataFrame.Create(sameType));
        Assert.Empty(ReadOnlyDataFrame.Create([]));
        Assert.Empty(ReadOnlyDataFrame.Create(none));
        Assert.Empty(ReadOnlyDataFrame.Create(null));
        Assert.Empty(ReadOnlyDataFrame.Create(default));
    }

    [Fact]
    public void Indexer_OutOfRange_ThrowsArgumentOutOfRangeException()
    {
        var frame = ReadOnlyDataFrame.Create([ReadOnlySeries.Create([1, 2], "a")]);

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame[-1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame[1]);
    }

    [Fact]
    public void NonGenericEnumerator_YieldsTheColumnsInOrder()
    {
        var a = ReadOnlySeries.Create([1, 2], "a");
        var b = ReadOnlySeries.Create([3, 4], "b");
        var frame = ReadOnlyDataFrame.Create([a, b]);

        var columns = CoverageDataEnumeration.NonGeneric<ReadOnlySeries>(frame);

        Assert.Equal(2, columns.Length);
        Assert.Same(a, columns[0]);
        Assert.Same(b, columns[1]);
    }

    [Fact]
    public void ReadOnlyInterface_ExposesTheSameColumns()
    {
        var a = ReadOnlySeries.Create([1, 2], "a");
        var b = ReadOnlySeries.Create([3.5, 4.5], "b");
        IReadOnlyDataFrame frame = new ReadOnlyDataFrame([a, b], "frame");

        Assert.Equal("frame", frame.Name);
        Assert.Equal(2, frame.Count);
        Assert.Same(a, frame[0]);
        Assert.Same(b, frame["b"]);
        Assert.Null(frame["missing"]);
        Assert.Equal([a, b], frame.GetReadOnlySeriesEnumerable());
        Assert.True(frame.TryGetSeries("a", out var found));
        Assert.Same(a, found);
        Assert.False(frame.TryGetSeries("missing", out var missing));
        Assert.Null(missing);
    }

    [Fact]
    public void GetRequiredNamedSeries_ValidatesItsArguments()
    {
        var a = ReadOnlySeries.Create([1, 2], "a");
        var frame = ReadOnlyDataFrame.Create([a]);

        Assert.Same(a, frame.GetRequiredNamedSeries("a"));

        var ex = Assert.Throws<KeyNotFoundException>(() => frame.GetRequiredNamedSeries("missing"));
        Assert.Contains("'missing'", ex.Message, StringComparison.Ordinal);

        _ = Assert.Throws<ArgumentNullException>(() => ((ReadOnlyDataFrame)null!).GetRequiredNamedSeries("a"));
        _ = Assert.Throws<ArgumentNullException>(() => frame.GetRequiredNamedSeries(null!));
        _ = Assert.Throws<ArgumentException>(() => frame.GetRequiredNamedSeries(" "));
        _ = Assert.Throws<ArgumentNullException>(() => ((ReadOnlyDataFrame)null!).GetRequiredNamedSeriesWithElementType<int>("a"));
        _ = Assert.Throws<ArgumentException>(() => frame.GetRequiredNamedSeriesWithElementType<int>(string.Empty));
    }

    [Fact]
    public void Resample_UsesTheNamedDateAndValueColumns()
    {
        DateTimeOffset[] dates =
        [
            new(2024, 3, 1, 8, 0, 0, TimeSpan.Zero),
            new(2024, 3, 1, 20, 0, 0, TimeSpan.Zero),
            new(2024, 3, 2, 8, 0, 0, TimeSpan.Zero),
        ];
        var frame = ReadOnlyDataFrame.Create(
        [
            ReadOnlySeries.Create(dates, "when"),
            ReadOnlySeries.Create([1.0, 2.0, 10.0], "amount"),
            ReadOnlySeries.Create(["a", "b", "c"], "label"),
        ]);

        var mean = frame.Resample<double>("when", "amount", ResamplingFrequency.Daily);
        var sum = frame.Resample<double>("when", "amount", ResamplingFrequency.Monthly, ResamplingMethod.Sum);

        DateTimeOffset[] days = [new(2024, 3, 1, 0, 0, 0, TimeSpan.Zero), new(2024, 3, 2, 0, 0, 0, TimeSpan.Zero)];
        Assert.Equal(days, mean.GetRequiredNamedSeriesWithElementType<DateTimeOffset>(Resampler.PeriodSeriesName).AsReadOnlySpan().ToArray());
        Assert.Equal([1.5, 10.0], mean.GetRequiredNamedSeriesWithElementType<double>(Resampler.ValueSeriesName).AsReadOnlySpan().ToArray());
        Assert.Equal([13.0], sum.GetRequiredNamedSeriesWithElementType<double>(Resampler.ValueSeriesName).AsReadOnlySpan().ToArray());
    }

    [Fact]
    public void Resample_RejectsANullFrameAMissingColumnAndAColumnOfAnotherType()
    {
        var frame = ReadOnlyDataFrame.Create(
        [
            ReadOnlySeries.Create([DateTimeOffset.UnixEpoch], "when"),
            ReadOnlySeries.Create([1.0], "amount"),
        ]);

        _ = Assert.Throws<ArgumentNullException>(
            () => ((ReadOnlyDataFrame)null!).Resample<double>("when", "amount", ResamplingFrequency.Daily));
        _ = Assert.Throws<KeyNotFoundException>(() => frame.Resample<double>("missing", "amount", ResamplingFrequency.Daily));
        _ = Assert.Throws<KeyNotFoundException>(() => frame.Resample<double>("when", "missing", ResamplingFrequency.Daily));
        _ = Assert.Throws<InvalidDataException>(() => frame.Resample<int>("when", "amount", ResamplingFrequency.Daily));
        _ = Assert.Throws<InvalidDataException>(() => frame.Resample<double>("amount", "amount", ResamplingFrequency.Daily));
    }
}

public class CoverageDataDataFrameRowTests
{
    private static readonly DateTime64 s_date = new(1_709_214_330_000L);

    [Fact]
    public void Row_ReadsEachCellWithItsColumnType()
    {
        var frame = BuildFrame();

        var row = frame.Rows[1];

        Assert.Equal(6, row.Count);
        Assert.Equal(SeriesValue.FromInt32(2), row[0]);
        Assert.Equal(SeriesValue.FromFloat64(2.5), row[1]);
        Assert.Equal(SeriesValue.FromString("b"), row[2]);
        Assert.Equal(SeriesValue.FromBoolean(false), row[3]);
        Assert.Equal(SeriesValue.FromNaInt32(NaInt<int>.Na), row[4]);
        Assert.Equal(SeriesValue.FromDateTime64(s_date), row[5]);
        Assert.Equal(["2", "2.5", "b", "False", "NA"], row.Take(5).Select(static cell => cell.ToString()));
    }

    [Fact]
    public void ReadOnlyRow_ReadsEachCellWithItsColumnType()
    {
        var frame = BuildFrame().AsReadOnly();

        var row = frame.Rows[2];

        Assert.Equal(6, row.Count);
        Assert.Equal(SeriesValue.FromInt32(3), row[0]);
        Assert.Equal(SeriesValue.FromFloat64(3.5), row[1]);
        Assert.Equal(SeriesValue.FromString("c"), row[2]);
        Assert.Equal(SeriesValue.FromBoolean(true), row[3]);
        Assert.Equal(SeriesValue.FromNaInt32(30), row[4]);
        Assert.Equal(SeriesValue.FromDateTime64(s_date), row[5]);
    }

    [Fact]
    public void Row_ColumnIndexOutOfRange_ThrowsArgumentOutOfRangeException()
    {
        var frame = BuildFrame();

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame.Rows[0][-1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame.Rows[0][6]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame.AsReadOnly().Rows[0][-1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame.AsReadOnly().Rows[0][6]);
    }

    [Fact]
    public void Rows_IndexOutOfRange_ThrowsArgumentOutOfRangeException()
    {
        var frame = BuildFrame();

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame.Rows[-1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame.Rows[3]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new DataFrame().Rows[0]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ReadOnlyDataFrame.Empty.Rows[0]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => default(DataFrameRowCollection)[0]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => default(ReadOnlyDataFrameRowCollection)[0]);
    }

    [Fact]
    public void Row_IsALiveViewOfTheFrame()
    {
        var values = Series.Create([1, 2, 3], "values");
        var frame = new DataFrame { values };
        var row = frame.Rows[0];

        values[0] = 42;
        frame.Add(Series.Create([4.5, 5.5, 6.5], "more"));

        Assert.Equal(2, row.Count);
        Assert.Equal(SeriesValue.FromInt32(42), row[0]);
        Assert.Equal(SeriesValue.FromFloat64(4.5), row[1]);
    }

    [Fact]
    public void RowsAndRowCollections_AreEqualWhenTheyViewTheSameFrameAndRow()
    {
        var frame = BuildFrame();
        var readOnly = frame.AsReadOnly();

        // Rows and row collections are views: they are equal when they view the same frame and row.
        Assert.True(frame.Rows.Equals(frame.Rows));
        Assert.True(frame.Rows[1].Equals(frame.Rows[1]));
        Assert.False(frame.Rows[1].Equals(frame.Rows[2]));
        Assert.False(frame.Rows.Equals(BuildFrame().Rows));
        Assert.False(frame.Rows[1].Equals(BuildFrame().Rows[1]));
        Assert.Equal(frame.Rows[1].GetHashCode(), frame.Rows[1].GetHashCode());

        Assert.True(readOnly.Rows.Equals(readOnly.Rows));
        Assert.True(readOnly.Rows[1].Equals(readOnly.Rows[1]));
        Assert.False(readOnly.Rows[1].Equals(readOnly.Rows[2]));
        Assert.False(readOnly.Rows.Equals(frame.AsReadOnly().Rows));
    }

    [Fact]
    public void Row_NonGenericEnumeration_YieldsTheCellsInColumnOrder()
    {
        var frame = BuildFrame();

        var cells = CoverageDataEnumeration.NonGeneric<SeriesValue>(frame.Rows[0]);
        var readOnlyCells = CoverageDataEnumeration.NonGeneric<SeriesValue>(frame.AsReadOnly().Rows[0]);

        SeriesValue[] expected = [1, 1.5, "a", true, SeriesValue.FromNaInt32(10), s_date];
        Assert.Equal(expected, cells);
        Assert.Equal(expected, readOnlyCells);
    }

    [Fact]
    public void Rows_NonGenericEnumeration_YieldsTheRowsInOrder()
    {
        var frame = BuildFrame();
        var readOnly = frame.AsReadOnly();

        var rows = CoverageDataEnumeration.NonGeneric<DataFrameRow>(frame.Rows);
        var readOnlyRows = CoverageDataEnumeration.NonGeneric<ReadOnlyDataFrameRow>(readOnly.Rows);

        Assert.Equal([frame.Rows[0], frame.Rows[1], frame.Rows[2]], rows);
        Assert.Equal([readOnly.Rows[0], readOnly.Rows[1], readOnly.Rows[2]], readOnlyRows);
    }

    [Fact]
    public void RowEnumerators_NonGenericCurrent_ReturnsTheCell_AndResetIsNotSupported()
    {
        var frame = BuildFrame();

        AssertFirstThenReset(((IEnumerable)frame.Rows[0]).GetEnumerator(), SeriesValue.FromInt32(1));
        AssertFirstThenReset(((IEnumerable)frame.AsReadOnly().Rows[0]).GetEnumerator(), SeriesValue.FromInt32(1));
    }

    [Fact]
    public void RowCollectionEnumerators_NonGenericCurrent_ReturnsTheRow_AndResetIsNotSupported()
    {
        var frame = BuildFrame();
        var readOnly = frame.AsReadOnly();

        AssertFirstThenReset(((IEnumerable)frame.Rows).GetEnumerator(), frame.Rows[0]);
        AssertFirstThenReset(((IEnumerable)readOnly.Rows).GetEnumerator(), readOnly.Rows[0]);
    }

    [Fact]
    public void RowEnumerators_PastTheEnd_ReportTheMisuse()
    {
        var readOnly = BuildFrame().AsReadOnly();

        var cells = readOnly.Rows[0].GetEnumerator();
        while (cells.MoveNext())
        {
            // Run to the end.
        }

        var rows = readOnly.Rows.GetEnumerator();
        while (rows.MoveNext())
        {
            // Run to the end.
        }

        Assert.False(cells.MoveNext());
        Assert.False(rows.MoveNext());
        var cellsEx = Assert.Throws<InvalidOperationException>(() => cells.Current);
        var rowsEx = Assert.Throws<InvalidOperationException>(() => rows.Current);
        Assert.Equal("Enumeration has not started or has already finished.", cellsEx.Message);
        Assert.Equal("Enumeration has not started or has already finished.", rowsEx.Message);
    }

    private static void AssertFirstThenReset<T>(IEnumerator enumerator, T expectedFirst)
    {
        using var disposable = enumerator as IDisposable;

        Assert.True(enumerator.MoveNext());
        Assert.Equal(expectedFirst, Assert.IsType<T>(enumerator.Current));
        _ = Assert.Throws<NotSupportedException>(enumerator.Reset);
    }

    private static DataFrame BuildFrame()
    {
        return new DataFrame("frame")
        {
            Series.Create([1, 2, 3], "int"),
            Series.Create([1.5, 2.5, 3.5], "double"),
            Series.Create(["a", "b", "c"], "string"),
            Series.Create([true, false, true], "bool"),
            Series.Create<NaInt<int>>([10, NaInt<int>.Na, 30], "na-int"),
            Series.Create([s_date, s_date, s_date], "date"),
        };
    }
}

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
        _ = Assert.Throws<ArgumentNullException>(() => new DataFrameCollection([new DataFrame("a"), null!], "set"));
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
    public void ASetOverAReadOnlyCollection_ReportsReadOnly()
    {
        var set = new DataFrameCollection(ListCollection<DataFrame>.Empty);

        Assert.True(set.IsReadOnly);
        Assert.Empty(set);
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

public class CoverageDataReadOnlyDataFrameCollectionTests
{
    [Fact]
    public void Constructor_RejectsNullFrames()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new ReadOnlyDataFrameCollection([null!]));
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
