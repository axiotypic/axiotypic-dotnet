// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>
/// Checks iteration order, struct enumerators and allocations for rows and cells.
/// </summary>
public class DataFrameRowEnumeratorTests
{
    private static DataFrame BuildSampleFrame()
    {
        return new DataFrame
        {
            Series.Create([1, 2, 3], "ints"),
            Series.Create([1.5, 2.5, 3.5], "doubles"),
            Series.Create(["a", "b", "c"], "strings"),
        };
    }

    [Fact]
    public void RowCollection_Foreach_VisitsEveryRow_InOrder()
    {
        var frame = BuildSampleFrame();

        var visited = 0;
        foreach (var row in frame.Rows)
        {
            Assert.Equal((SeriesValue)(visited + 1), row[0]);
            visited++;
        }

        Assert.Equal(3, visited);
    }

    [Fact]
    public void RowCollection_GetEnumerator_ReturnsStructEnumerator()
    {
        var frame = BuildSampleFrame();
        var enumerator = frame.Rows.GetEnumerator();

        _ = Assert.IsType<DataFrameRowCollection.Enumerator>(enumerator);
    }

    [Fact]
    public void RowCollection_GetEnumerator_OnEmptyFrame_ProducesNoRows()
    {
        var frame = new DataFrame();
        var rows = frame.Rows;

        var enumerator = rows.GetEnumerator();
        Assert.False(enumerator.MoveNext());
    }

    [Fact]
    public void RowCollection_LinqInterop_StillWorks()
    {
        var frame = BuildSampleFrame();
        var asList = frame.Rows.ToList();
        Assert.Equal([1, 2, 3], asList.Select(row => row[0].ToInt32()));
    }

    [Fact]
    public void RowCollection_Enumerator_ResetThrowsNotSupported()
    {
        var frame = BuildSampleFrame();
        using var enumerator = ((IEnumerable<DataFrameRow>)frame.Rows).GetEnumerator();

        Assert.True(enumerator.MoveNext());
        _ = Assert.Throws<NotSupportedException>(enumerator.Reset);
    }

    [Fact]
    public void RowCollection_Enumerator_MoveNextAfterEnd_KeepsReturningFalse()
    {
        var frame = BuildSampleFrame();
        var enumerator = frame.Rows.GetEnumerator();

        for (var i = 0; i < frame.Rows.Count; i++)
        {
            Assert.True(enumerator.MoveNext());
        }

        Assert.False(enumerator.MoveNext());
        Assert.False(enumerator.MoveNext());
    }

    [Fact]
    public void RowCollection_Enumerator_CurrentBeforeMoveNext_Throws()
    {
        var frame = BuildSampleFrame();
        var enumerator = frame.Rows.GetEnumerator();

        _ = Assert.Throws<InvalidOperationException>(() => enumerator.Current);
    }

    [Fact]
    public void RowCollection_Enumerator_CurrentAfterEnd_Throws()
    {
        var frame = BuildSampleFrame();
        var enumerator = frame.Rows.GetEnumerator();

        while (enumerator.MoveNext())
        {
            // exhaust
        }

        _ = Assert.Throws<InvalidOperationException>(() => enumerator.Current);
    }

    [Fact]
    public void DataFrameRow_Foreach_VisitsEveryCell_InColumnOrder()
    {
        var frame = BuildSampleFrame();
        var row = frame.Rows[1];

        var seen = new List<SeriesValue>();
        foreach (var cell in row)
        {
            seen.Add(cell);
        }

        Assert.Equal(3, seen.Count);
        Assert.Equal(row[0], seen[0]);
        Assert.Equal(row[1], seen[1]);
        Assert.Equal(row[2], seen[2]);
    }

    [Fact]
    public void DataFrameRow_GetEnumerator_ReturnsStructEnumerator()
    {
        var frame = BuildSampleFrame();
        var enumerator = frame.Rows[0].GetEnumerator();

        _ = Assert.IsType<DataFrameRow.Enumerator>(enumerator);
    }

    [Fact]
    public void DataFrameRow_Enumerator_CurrentBeforeMoveNext_Throws()
    {
        var frame = BuildSampleFrame();
        var enumerator = frame.Rows[0].GetEnumerator();
        _ = Assert.Throws<InvalidOperationException>(() => enumerator.Current);
    }

    [Fact]
    public void DataFrameRow_Enumerator_CurrentAfterEnd_Throws()
    {
        var frame = BuildSampleFrame();
        var enumerator = frame.Rows[0].GetEnumerator();

        while (enumerator.MoveNext())
        {
            // exhaust
        }

        _ = Assert.Throws<InvalidOperationException>(() => enumerator.Current);
    }

    [Fact]
    public void ReadOnlyRowCollection_Foreach_VisitsEveryRow_InOrder()
    {
        var frame = BuildSampleFrame().AsReadOnly();

        var visited = 0;
        foreach (var row in frame.Rows)
        {
            Assert.Equal((SeriesValue)(visited + 1), row[0]);
            visited++;
        }

        Assert.Equal(3, visited);
    }

    [Fact]
    public void ReadOnlyRowCollection_GetEnumerator_ReturnsStructEnumerator()
    {
        var frame = BuildSampleFrame().AsReadOnly();
        var enumerator = frame.Rows.GetEnumerator();

        _ = Assert.IsType<ReadOnlyDataFrameRowCollection.Enumerator>(enumerator);
    }

    [Fact]
    public void ReadOnlyRowCollection_Enumerator_CurrentBeforeMoveNext_Throws()
    {
        var frame = BuildSampleFrame().AsReadOnly();
        var enumerator = frame.Rows.GetEnumerator();
        _ = Assert.Throws<InvalidOperationException>(() => enumerator.Current);
    }

    [Fact]
    public void ReadOnlyRow_GetEnumerator_ReturnsStructEnumerator()
    {
        var frame = BuildSampleFrame().AsReadOnly();
        var enumerator = frame.Rows[0].GetEnumerator();

        _ = Assert.IsType<ReadOnlyDataFrameRow.Enumerator>(enumerator);
    }

    [Fact]
    public void ReadOnlyRow_Enumerator_CurrentBeforeMoveNext_Throws()
    {
        var frame = BuildSampleFrame().AsReadOnly();
        var enumerator = frame.Rows[0].GetEnumerator();
        _ = Assert.Throws<InvalidOperationException>(() => enumerator.Current);
    }

    [Fact]
    public void ReadOnlyRow_Foreach_VisitsEveryCell_InColumnOrder()
    {
        var frame = BuildSampleFrame().AsReadOnly();
        var row = frame.Rows[2];

        var seen = new List<SeriesValue>();
        foreach (var cell in row)
        {
            seen.Add(cell);
        }

        Assert.Equal(3, seen.Count);
        Assert.Equal(row[0], seen[0]);
        Assert.Equal(row[1], seen[1]);
        Assert.Equal(row[2], seen[2]);
    }

    [Fact]
    public void RowCollection_Foreach_DoesNotAllocateOnHeap()
    {
        var frame = BuildSampleFrame();
        _ = CountCells(frame); // The first call can allocate.

        var before = AllocationCounter.Start();
        var cells = CountCells(frame);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(100 * frame.Rows.Count * frame.Count, cells);
        Assert.Equal(0, allocated);

        static int CountCells(DataFrame frame)
        {
            var cells = 0;
            for (var trial = 0; trial < 100; trial++)
            {
                foreach (var row in frame.Rows)
                {
                    cells += row.Count;
                }
            }

            return cells;
        }
    }
}
