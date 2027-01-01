// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.Plot.Tests;

public class RecordTests
{
    public static TheoryData<string> Factories => ["Plots.Points", "Plots.Line", "Mark.Points", "Mark.Line"];

    [Fact]
    public void AFittedLineFromRecordsIsAddedToTheirPoints()
    {
        (DateTimeOffset Time, decimal Observed, double Fitted)[] rows =
        [
            (new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero), 10, 9.5), (new(2026, 12, 22, 0, 0, 0, TimeSpan.Zero), 12, 11.5),
        ];

        var observed = Plots.Points(rows, r => r.Time, r => r.Observed);
        var fitted = Mark.Line(rows, r => r.Time, r => r.Fitted);

        var times = Column.Copy([rows[0].Time, rows[1].Time]);
        Assert.Equal(
            Panel.Create(Mark.Points(times, Column.Copy([10m, 12m])), Mark.Line(times, Column.Copy([9.5, 11.5]))),
            observed.Add(fitted));
    }

    [Theory]
    [MemberData(nameof(Factories))]
    public void TheRecordsAreReadInOnePass(string factory)
    {
        var rows = new OnePass<int>([3, 1, 2]);
        List<string> calls = [];

        var layer = Create(factory, rows, row => Select("x", row), row => Select("y", row));

        // Both selectors finish with a record before either sees the next one.
        Assert.Equal(["x3", "y3", "x1", "y1", "x2", "y2"], calls);
        Assert.Equal((1, 1), (rows.Passes, rows.Disposals));
        AssertValues(layer, [3, 1, 2], [3, 1, 2]);

        int Select(string name, int row)
        {
            calls.Add($"{name}{row}");
            return row;
        }
    }

    [Theory]
    [MemberData(nameof(Factories))]
    public void AnExceptionFromASelectorOrTheSequenceReachesTheCaller(string factory)
    {
        var error = new InvalidOperationException("The second record is wrong.");
        foreach (var source in new[] { "x", "y", "rows" })
        {
            var rows = new OnePass<int>([1, 2, 3], index => Throw("rows", index + 1));
            var (readX, readY) = (0, 0);

            var thrown = Assert.Throws<InvalidOperationException>(() => Create(
                factory,
                rows,
                row =>
                {
                    readX++;
                    return Throw("x", row);
                },
                row =>
                {
                    readY++;
                    return Throw("y", row);
                }));

            Assert.Same(error, thrown);
            Assert.Equal((source == "rows" ? 1 : 2, source == "y" ? 2 : 1), (readX, readY));
            Assert.Equal((1, 1), (rows.Passes, rows.Disposals));

            int Throw(string name, int row)
            {
                return name == source && row == 2 ? throw error : row;
            }
        }
    }

    [Theory]
    [MemberData(nameof(Factories))]
    public void AFailedDisposalDoesNotHideTheFirstException(string factory)
    {
        var (first, disposal) = (new FormatException("The record is wrong."), new IOException("The file did not close."));
        foreach (var source in new[] { "x", "y", "rows", "none" })
        {
            var rows = new OnePass<int>([1], _ => Throw("rows"), () => throw disposal);

            var thrown = Record.Exception(() => Create(factory, rows, _ => Throw("x"), _ => Throw("y")));

            Assert.Same(source == "none" ? disposal : first, thrown);
            Assert.Equal(1, rows.Disposals);

            int Throw(string name)
            {
                return name == source ? throw first : 1;
            }
        }
    }

    [Theory]
    [MemberData(nameof(Factories))]
    public void TheRecordsKeepTheirOrderAndRepeatedPositions(string factory)
    {
        (int X, decimal Y)[] rows = [(5, 2.5m), (1, 1), (5, 1), (1, 1), (3, 2.5m)];

        var layer = Create(factory, rows, row => row.X, row => row.Y);

        AssertValues(layer, [5, 1, 5, 1, 3], [2.5m, 1, 1, 1, 2.5m]);
        Assert.Equal([new RowRun(0, 5)], Prepare(layer).Runs);
    }

    [Theory]
    [MemberData(nameof(Factories))]
    public void AMissingPositionLeavesAGapAtItsOwnRow(string factory)
    {
        (double X, float Y)[] rows = [(0, 1), (1, 2), (double.NaN, 90), (3, 4), (90, float.NaN), (5, 6), (6, 7)];

        var layer = Create(factory, rows, row => row.X, row => row.Y);

        AssertValues(layer, [.. rows.Select(row => row.X)], [.. rows.Select(row => row.Y)]);
        Assert.Equal([new RowRun(0, 2), new RowRun(3, 1), new RowRun(5, 2)], Prepare(layer).Runs);
    }

    [Theory]
    [MemberData(nameof(Factories))]
    public void AnEmptySequenceIsAccepted(string factory)
    {
        AssertValues<int, string>(Create(factory, Enumerable.Empty<int>(), row => row, row => $"{row}"), [], []);
    }

    [Theory]
    [MemberData(nameof(Factories))]
    public void AMissingArgumentIsRejectedBeforeTheRecordsAreRead(string factory)
    {
        var rows = new OnePass<int>([1]);

        Assert.Throws<ArgumentNullException>("rows", () => Create<int, int, int>(factory, null!, row => row, row => row));
        Assert.Throws<ArgumentNullException>("x", () => Create<int, int, int>(factory, rows, null!, row => row));
        Assert.Throws<ArgumentNullException>("y", () => Create<int, int, int>(factory, rows, row => row, null!));
        Assert.Equal(0, rows.Passes);
    }

    [Fact]
    public void TheMethodsForColumnsStillConvertToDelegates()
    {
        var column = Column.Copy([1, 2]);
        Func<Column<int>, Column<int>, Layer> points = Mark.Points;
        Func<Column<int>, Column<int>, Layer> line = Mark.Line;

        Assert.Equal(Panel.Create(Mark.Points(column, column)), Panel.Create(points(column, column)));
        Assert.Equal(Panel.Create(Mark.Line(column, column)), Panel.Create(line(column, column)));
    }

    private static Layer Create<T, TX, TY>(string factory, IEnumerable<T> rows, Func<T, TX> x, Func<T, TY> y)
        where TX : notnull
        where TY : notnull
    {
        var layer = factory switch
        {
            "Plots.Points" => Plots.Points(rows, x, y).Layers[0],
            "Plots.Line" => Plots.Line(rows, x, y).Layers[0],
            "Mark.Points" => Mark.Points(rows, x, y),
            _ => Mark.Line(rows, x, y),
        };
        var kind = factory.EndsWith("Points", StringComparison.Ordinal) ? MarkKind.Points : MarkKind.Line;
        Assert.Equal(kind, Assert.IsType<PairData<TX, TY>>(layer.Data).Kind);
        return layer;
    }

    private static void AssertValues<TX, TY>(Layer layer, TX[] x, TY[] y)
        where TX : notnull
        where TY : notnull
    {
        var data = Assert.IsType<PairData<TX, TY>>(layer.Data);
        Assert.Equal(x, data.X.Values);
        Assert.Equal(y, data.Y.Values);
    }

    private static PreparedLayer Prepare(Layer layer)
    {
        return Figure.Single(Panel.Create(layer)).Prepare().Panels[0].Layers[0];
    }

    /// <summary>A sequence that can be read only once, like a stream.</summary>
    private sealed class OnePass<T>(T[] values, Action<int>? beforeRead = null, Action? onDispose = null) : IEnumerable<T>
    {
        private T[] Values { get; } = values;

        public int Passes { get; private set; }

        public int Disposals { get; private set; }

        public IEnumerator<T> GetEnumerator()
        {
            return ++Passes == 1 ? new Enumerator(this) : throw new InvalidOperationException("The sequence was read twice.");
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        private void Read(int index)
        {
            beforeRead?.Invoke(index);
        }

        private void Close()
        {
            Disposals++;
            onDispose?.Invoke();
        }

        // An iterator method would also run its cleanup when a read fails or ends, before anything calls Dispose.
        private sealed class Enumerator(OnePass<T> source) : IEnumerator<T>
        {
            private readonly T[] _values = source.Values;
            private int _index = -1;

            public T Current => _values[_index];

            object? IEnumerator.Current => Current;

            public bool MoveNext()
            {
                if (++_index == _values.Length)
                {
                    return false;
                }

                source.Read(_index);
                return true;
            }

            public void Reset()
            {
                throw new NotSupportedException();
            }

            public void Dispose()
            {
                source.Close();
            }
        }
    }
}
