// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;

namespace Axiotypic.DataFrames;

public sealed class RowValueTests
{
    private static readonly DateTimeOffset s_midnight = new(2024, 5, 1, 0, 30, 0, TimeSpan.FromHours(1));

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    public void ATypedCellKeepsTheTicksAndKindOfADateTime(DateTimeKind kind)
    {
        var nine = new DateTime(2024, 5, 1, 9, 0, 0, kind);
        var frame = new DataFrame { Series.Create([DateTime.UnixEpoch, nine], "when") };
        var readOnly = frame.AsReadOnly();

        Check(frame.Rows[1].GetValue<DateTime>(0), kind);
        Check(readOnly.Rows[1].GetValue<DateTime>(0), kind);
        Check(frame.Column<DateTime>("when")[1], kind);
        Check(readOnly.Column<DateTime>("when")[1], kind);

        // The indexer still marks the same ticks as UTC.
        Check(frame.Rows[1][0].ToDateTime(), DateTimeKind.Utc);
        Check(readOnly.Rows[1][0].ToDateTime(), DateTimeKind.Utc);

        void Check(DateTime actual, DateTimeKind expectedKind)
        {
            Assert.Equal(nine.Ticks, actual.Ticks);
            Assert.Equal(expectedKind, actual.Kind);
        }
    }

    [Fact]
    public void ATypedCellKeepsTheOffsetAndDateOfADateTimeOffset()
    {
        var frame = new DataFrame { Series.Create([s_midnight], "arrived") };
        var readOnly = frame.AsReadOnly();

        Assert.True(frame.Rows[0].GetValue<DateTimeOffset>(0).EqualsExact(s_midnight));
        Assert.True(readOnly.Rows[0].GetValue<DateTimeOffset>(0).EqualsExact(s_midnight));
        Assert.True(frame.Column<DateTimeOffset>("arrived")[0].EqualsExact(s_midnight));

        // The indexer still keeps only the instant, which falls on the day before in UTC.
        var shifted = new DateTimeOffset(2024, 4, 30, 23, 30, 0, TimeSpan.Zero);
        Assert.True(frame.Rows[0][0].ToDateTimeOffset().EqualsExact(shifted));
        Assert.True(readOnly.Rows[0][0].ToDateTimeOffset().EqualsExact(shifted));
    }

    [Fact]
    public void ATypedCellOfAColumnThatAllowsNaIsPresentOrMissing()
    {
        var nine = new DateTime(2024, 5, 1, 9, 0, 0, DateTimeKind.Local);
        var frame = new DataFrame
        {
            Series.Create<NaValue<DateTime>>([nine, default], "opened"),
            Series.Create<NaValue<DateTimeOffset>>([s_midnight, default], "arrived"),
        };
        var readOnly = frame.AsReadOnly();

        foreach (var opened in (NaValue<DateTime>[])
            [frame.Rows[0].GetValue<NaValue<DateTime>>(0), readOnly.Rows[0].GetValue<NaValue<DateTime>>(0)])
        {
            Assert.Equal(nine.Ticks, opened.Value.Ticks);
            Assert.Equal(DateTimeKind.Local, opened.Value.Kind);
        }

        Assert.True(frame.Rows[0].GetValue<NaValue<DateTimeOffset>>(1).Value.EqualsExact(s_midnight));
        Assert.True(readOnly.Rows[0].GetValue<NaValue<DateTimeOffset>>(1).Value.EqualsExact(s_midnight));

        Assert.True(frame.Rows[1].GetValue<NaValue<DateTime>>(0).IsNa);
        Assert.True(readOnly.Rows[1].GetValue<NaValue<DateTime>>(0).IsNa);
        Assert.True(frame.Rows[1].GetValue<NaValue<DateTimeOffset>>(1).IsNa);
        Assert.True(readOnly.Rows[1].GetValue<NaValue<DateTimeOffset>>(1).IsNa);
    }

    [Fact]
    public void ATypedCellRefusesEveryTypeButTheColumnsOwn()
    {
        var frame = new DataFrame
        {
            Series.Create([s_midnight], "arrived"),
            Series.Create<NaValue<DateTime>>([default], "opened"),
            Series.Create([1], "count"),
        };

        Check<DateTime>(0);
        Check<NaValue<DateTimeOffset>>(0);
        Check<DateTime>(1);
        Check<long>(2);
        // A series cannot hold a Guid.
        Check<Guid>(2);

        void Check<T>(int column) where T : IEquatable<T>
        {
            // Assert.Throws needs this exact type, so an ArgumentOutOfRangeException would fail.
            var mutable = Assert.Throws<ArgumentException>("columnIndex", () => frame.Rows[0].GetValue<T>(column));
            var readOnly = Assert.Throws<ArgumentException>(
                "columnIndex", () => frame.AsReadOnly().Rows[0].GetValue<T>(column));
            Assert.Contains($"'{frame[column].Name}' has element type {frame[column].ItemType}", mutable.Message, StringComparison.Ordinal);
            Assert.Equal(mutable.Message, readOnly.Message);
        }
    }

    [Fact]
    public void ATypedCellRefusesAColumnThatTheRowDoesNotHave()
    {
        var frame = new DataFrame { Series.Create([1, 2], "count") };

        foreach (var column in (int[])[-1, 1, int.MaxValue])
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>("columnIndex", () => frame.Rows[0].GetValue<int>(column));
            _ = Assert.Throws<ArgumentOutOfRangeException>("columnIndex", () => frame.AsReadOnly().Rows[0].GetValue<int>(column));
        }

        _ = Assert.Throws<ArgumentOutOfRangeException>("columnIndex", () => default(DataFrameRow).GetValue<int>(0));
        _ = Assert.Throws<ArgumentOutOfRangeException>("columnIndex", () => default(ReadOnlyDataFrameRow).GetValue<int>(0));
    }

    [Fact]
    public void ARowReadsTheColumnsThatTheFrameHoldsNow()
    {
        var frame = new DataFrame { Series.Create([1, 2, 3], "count") };
        var readOnlyRow = frame.AsReadOnly().Rows[2];
        var row = frame.Rows[2];

        frame[0] = Series.Create([4, 5, 6], "count");
        Assert.Equal(6, row.GetValue<int>(0));

        frame[0] = Series.Create(["a", "b", "c"], "count");
        _ = Assert.Throws<ArgumentException>("columnIndex", () => row.GetValue<int>(0));
        Assert.Equal("c", row.GetValue<string>(0));

        // Only the rows that the shorter column lacks stop working.
        var first = frame.Rows[0];
        frame[0] = Series.Create([7, 8], "count");
        Assert.Equal(7, first.GetValue<int>(0));
        _ = Assert.Throws<IndexOutOfRangeException>(() => row.GetValue<int>(0));
        _ = Assert.Throws<IndexOutOfRangeException>(() => row[0]);

        frame.Clear();
        _ = Assert.Throws<ArgumentOutOfRangeException>("columnIndex", () => row.GetValue<int>(0));

        // The read-only frame kept the column that it was made with.
        Assert.Equal(3, readOnlyRow.GetValue<int>(0));
    }

    [Fact]
    public void ATypedCellChecksOnlyItsOwnColumnWhenACallerSharesTheList()
    {
        ListCollection<Series> columns = [Series.Create([1, 2, 3], "id"), Series.Create([1.0, 2.0, 3.0], "hours")];
        var row = DataFrame.Create(columns).Rows[2];

        columns[0] = Series.Create([4, 5], "id");
        _ = Assert.Throws<IndexOutOfRangeException>(() => row.GetValue<int>(0));
        Assert.Equal(3.0, row.GetValue<double>(1));

        columns[0] = null!;
        var exception = Assert.Throws<ArgumentNullException>("columnIndex", () => row.GetValue<int>(0));
        Assert.StartsWith("Column 0 is null.", exception.Message, StringComparison.Ordinal);
        Assert.Equal(3.0, row.GetValue<double>(1));
    }

    [Fact]
    public void ATypedCellOfTextCanBeNull()
    {
        var frame = DataFrame.Create(new Series<string>(1));

        Assert.Null(frame.Rows[0].GetValue<string>(0));
        Assert.Null(frame.AsReadOnly().Rows[0].GetValue<string>(0));
    }

    [Fact]
    public void ReadingATypedDecimalAllocatesNothing()
    {
        var frame = new DataFrame { Series.Create([1.5m, 2.50m], "fee") };
        var row = frame.Rows[1];
        var readOnlyRow = frame.AsReadOnly().Rows[1];
        _ = row.GetValue<decimal>(0) + readOnlyRow.GetValue<decimal>(0);

        var before = AllocationCounter.Start();
        var total = row.GetValue<decimal>(0) + readOnlyRow.GetValue<decimal>(0);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(5m, total);
    }
}
