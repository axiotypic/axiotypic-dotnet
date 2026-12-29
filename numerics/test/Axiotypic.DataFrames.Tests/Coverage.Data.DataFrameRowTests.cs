// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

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
