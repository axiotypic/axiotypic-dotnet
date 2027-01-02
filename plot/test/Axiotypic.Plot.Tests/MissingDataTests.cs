// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class MissingDataTests
{
    private static readonly Range<int> _ten = new(0, 10);

    // Rows 0, 3 and 5 are missing. Row 4 is alone between two gaps.
    private static readonly bool[] _present = [false, true, true, false, true, false, true, true];

    [Fact]
    public void EveryKindOfMissingValueInEveryNumberTypeBreaksTheLineInTheSamePlace()
    {
        var check = new Func<bool>(Check<int>).Method.GetGenericMethodDefinition();
        var withoutOwnValue = NumberReader.Types.Where(type => !(bool)check.MakeGenericMethod(type).Invoke(null, null)!);

        // The other types have a NaN or an NA.
        Type[] expected =
        [
            typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong),
            typeof(nint), typeof(nuint), typeof(Int128), typeof(UInt128), typeof(BigInteger), typeof(decimal),
        ];
        Assert.Equal(expected.ToHashSet(), withoutOwnValue.ToHashSet());

        // The flags hide a value of 9, which would change the limits and the line if anything read it. Returns whether the type
        // has a value of its own that means missing.
        static bool Check<T>()
            where T : struct, INumber<T>
        {
            T[] values = [.. Enumerable.Range(0, 8).Select(row => T.CreateChecked(_present[row] ? row : 9))];
            AssertGaps(Column.Copy(values, _present));
            AssertGaps(Column.Copy(values.AsSpan(), _present));
            T?[] nullable = [.. values.Select((value, row) => _present[row] ? value : (T?)null)];
            AssertGaps(Column.FromNullable(nullable));
            AssertGaps(Column.FromNullable<T>(nullable.AsSpan()));

            if (!T.IsNaN(FindNaN<T>()))
            {
                return false;
            }

            AssertGaps(Column.Copy([.. values.Select((value, row) => _present[row] ? value : FindNaN<T>())]));
            return true;
        }

        static T FindNaN<T>()
            where T : struct, INumber<T>
        {
            // The NA types have it as a static property, and the floating-point types as a field or a property.
            return (T)(typeof(T).GetProperty("Na")?.GetValue(null)
                ?? typeof(T).GetProperty("NaN")?.GetValue(null)
                ?? typeof(T).GetField("NaN")?.GetValue(null)
                ?? T.Zero);
        }
    }

    [Fact]
    public void AMissingValueInEitherColumnTakesOutTheRow()
    {
        var x = Column.FromNullable<int>([null, 1, 2, 3, 4]);
        var y = Column.Copy([0.0, 1, double.NaN, 3, 4], [true, true, true, false, true]);

        Assert.Equal([new RowRun(1, 1), new RowRun(4, 1)], Prepare(Plots.Points(x, y)).Panels[0].Layers[0].Runs);
    }

    [Fact]
    public void AValueThatIsMissingInItselfStaysMissingWithATrueFlag()
    {
        var column = Column.Copy([double.NaN, 1, 2], [true, true, false]);

        Assert.Equal([false, true, false], Enumerable.Range(0, 3).Select(column.IsValid));
        Assert.Equal([false, true], Enumerable.Range(0, 2).Select(Column.FromNullable<float>([float.NaN, 1]).IsValid));
        Assert.Equal([false, true], Enumerable.Range(0, 2).Select(Column.Copy(["a", "b"], [false, true]).IsValid));
    }

    [Fact]
    public void AFlagNeedsAValueAndAValueNeedsAFlag()
    {
        bool[] one = [true];
        bool[] none = [];
        int[] two = [1, 2];

        var error = Assert.Throws<ArgumentException>("present", () => Column.Copy([1, 2, 3], [true, true]));
        Assert.StartsWith(
            "Give one flag for each value. The number of values is 3, and the number of flags is 2.",
            error.Message,
            StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("present", () => Column.Copy([1], [true, true]));
        Assert.Throws<ArgumentException>("present", () => Column.Copy([1], none));
        Assert.Throws<ArgumentException>("present", () => Column.Copy(Array.Empty<int>(), one));
        Assert.Throws<ArgumentException>("present", () => Column.Copy(two.AsSpan(), one.AsSpan()));
        Assert.Throws<ArgumentNullException>("present", () => Column.Copy([1], (bool[])null!));
        Assert.Throws<ArgumentNullException>("values", () => Column.Copy((int[])null!, one));
        Assert.Throws<ArgumentNullException>("values", () => Column.FromNullable((int?[])null!));
        Assert.Empty(Column.Copy(Array.Empty<int>(), none).Values);
        Assert.Empty(Column.FromNullable(Array.Empty<int?>()).Values);
    }

    [Fact]
    public void FlagsWorkWithAnArrayOfAMoreDerivedType()
    {
        object[] values = new string[] { "a", "b" };

        Assert.Equal(Column.Copy<object>(["a", "b"], [true, false]), Column.Copy(values, [true, false]));
    }

    [Fact]
    public void ABoxedMissingValueIsMissing()
    {
        object[] missing =
        [
            double.NaN, float.NaN, Half.NaN, BFloat16.NaN, NFloat.NaN, Decimal32.NaN, Decimal64.NaN, Decimal128.NaN,
            NaInt<long>.Na, NaFloat<double>.Na, NaValue<string>.Na, NaValue<Guid>.Na,
        ];
        var column = Column.Copy<object>([.. missing, 1.0, "a", (NaInt<long>)2]);

        Assert.Equal(Enumerable.Range(0, 15).Select(row => row >= missing.Length), Enumerable.Range(0, 15).Select(column.IsValid));
        Assert.Equal(
            [1, 1, 1],
            Figure.Single(Panel.Create(Mark.Counts(column, MissingObservationHandling.Omit))).Prepare(TestContext.Current.CancellationToken).GetTable("layer-1").Values<int>("count"));
        Assert.False(Figure.Single(Panel.Create(Mark.Counts(column))).TryPrepare(out _, out var faults));
        Assert.Equal(Enumerable.Range(0, missing.Length), faults.Select(fault => fault.Row!.Value));
    }

    [Fact]
    public void InfiniteCategoryKeysAreErrorsEvenInAnObjectColumn()
    {
        object[] infinities =
        [
            double.PositiveInfinity, float.NegativeInfinity, Half.PositiveInfinity, BFloat16.NegativeInfinity,
            NFloat.PositiveInfinity, Decimal32.NegativeInfinity, Decimal64.PositiveInfinity, Decimal128.NegativeInfinity,
            (NaFloat<double>)double.NegativeInfinity, (NaFloat<Decimal32>)Decimal32.PositiveInfinity,
        ];
        Assert.All(infinities, infinity =>
        {
            var counts = Mark.Counts(Column.Copy<object>(["a", double.NaN, infinity]), MissingObservationHandling.Omit);
            Assert.False(Figure.Single(Panel.Create(counts)).TryPrepare(out _, out var faults));
            var fault = Assert.Single(faults);
            Assert.Equal((PlotDiagnosticCode.InvalidData, "x", 2), (fault.Code, fault.Channel, fault.Row));
        });

        var masked = Column.Copy<object>(["a", double.NegativeInfinity], [true, false]);
        var table = Prepare(Panel.Create(Mark.Counts(masked, MissingObservationHandling.Omit))).GetTable("layer-1");
        Assert.Equal([1], table.Values<int>("count"));
        Assert.Equal([1], table.OmittedRows);
    }

    [Fact]
    public void OmissionDoesNotHideAnInfiniteCategoryBesideAMissingObservation()
    {
        var categories = Column.Copy([(Decimal64)1, Decimal64.NegativeInfinity]);
        var sample = Column.Copy([1, double.NaN]);
        var panel = Plots.BoxPlot(categories, sample, MissingObservationHandling.Omit);
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
        var fault = Assert.Single(faults);
        Assert.Equal((PlotDiagnosticCode.InvalidData, "x", 1), (fault.Code, fault.Channel, fault.Row));
    }

    [Fact]
    public void ChangingTheArraysAfterwardsHasNoEffect()
    {
        int[] values = [1, 2, 3];
        bool[] present = [true, false, true];
        int?[] nullable = [1, null, 3];
        var masked = Column.Copy(values, present);
        var fromNullable = Column.FromNullable(nullable);

        values.AsSpan().Fill(9);
        present.AsSpan().Fill(true);
        nullable.AsSpan().Fill(9);

        Assert.Equal(Column.Copy([1, 0, 3], [true, false, true]), masked);
        Assert.Equal(masked, fromNullable);
    }

    [Fact]
    public void ANullInAnArrayOfTextIsMissingAndEmptyTextIsPresent()
    {
        string?[] groups = ["A", null, "", "B", null];
        var expected = Column.Copy(["A", "unused", "", "B", "unused"], [true, false, true, true, false]);
        Column<string>[] columns =
        [
            Column.FromNullable(groups),
            Column.FromNullable<string>(groups),
            Column.FromNullable(groups.AsSpan()),
            Column.FromNullable<string>(groups.AsSpan()),
            Column.FromNullable((ReadOnlySpan<string?>)groups),
            Column.FromNullable(["A", null, "", "B", null]),
            Column.FromNullable<string>(["A", null, "", "B", null]),
            FromGeneric(groups),
        ];

        // A column copies its source.
        groups.AsSpan().Fill("changed");

        Assert.All(columns, column =>
        {
            Assert.Equal(expected, column);
            Assert.Equal([true, false, true, true, false], Enumerable.Range(0, 5).Select(column.IsValid));
        });
        string[] withoutNull = ["A", "B"];
        Assert.Equal(Column.Copy(withoutNull), Column.FromNullable(withoutNull));
        Assert.Empty(Column.FromNullable(Array.Empty<string?>()).Values);
        Assert.Empty(Column.FromNullable<string>([]).Values);
        Assert.Throws<ArgumentNullException>("values", () => Column.FromNullable((string?[])null!));
        Assert.Throws<ArgumentNullException>("values", () => Column.FromNullable<string>(null!));

        static Column<T> FromGeneric<T>(T?[] values)
            where T : class => Column.FromNullable(values);
    }

    [Fact]
    public void AnArrayOfObjectsCanHaveAMoreDerivedTypeAndBoxedMissingValues()
    {
        object?[] derived = new string?[] { "a", null };

        Assert.Equal(Column.Copy<object>(["a", "unused"], [true, false]), Column.FromNullable(derived));
        Assert.Equal(
            [false, false, true],
            Enumerable.Range(0, 3).Select(Column.FromNullable<object>([null, double.NaN, 1.0]).IsValid));
    }

    [Fact]
    public void CountsRejectOrOmitANullCategory()
    {
        var groups = Column.FromNullable(["B", null, "A", "B", null]);

        Assert.False(Figure.Single(Panel.Create(Mark.Counts(groups))).TryPrepare(out _, out var faults));
        Assert.Equal(
            [(PlotDiagnosticCode.InvalidData, 1), (PlotDiagnosticCode.InvalidData, 4)],
            faults.Select(fault => (fault.Code, fault.Row!.Value)));

        var table = Prepare(Panel.Create(Mark.Counts(groups, MissingObservationHandling.Omit))).GetTable("layer-1");
        Assert.Equal([2, 1], table.Values<int>("count"));
        Assert.Equal([1, 4], table.OmittedRows);
    }

    [Fact]
    public void EveryCallWithNullableNumbersStillMakesAColumnOfNumbers()
    {
        int?[] values = [1, null];
        Func<int?[], Column<int>> method = Column.FromNullable;
        Column<int>[] columns =
        [
            Column.FromNullable(values),
            Column.FromNullable<int>(values),
            Column.FromNullable(values.AsSpan()),
            Column.FromNullable<int>(values.AsSpan()),
            Column.FromNullable((ReadOnlySpan<int?>)values),
            Column.FromNullable([1, (int?)null]),
            Column.FromNullable<int>([1, null]),
            Column.FromNullable<int>(stackalloc int?[] { 1, null }),
            method(values),
            .. new[] { values }.Select(Column.FromNullable),
        ];

        Assert.All(columns, column => Assert.Equal(Column.Copy([1, 0], [true, false]), column));
        Assert.Empty(Column.FromNullable<int>([]).Values);
        Assert.Throws<ArgumentNullException>("values", () => Column.FromNullable<int>(null!));
    }

    [Fact]
    public void AMissingRowOfAnyKindIsEqualToAnother()
    {
        double[] values = [1, double.NaN, 3];

        Assert.Equal(Column.Copy(values), Column.FromNullable<double>([1, null, 3]));
        Assert.Equal(Column.Copy(values), Column.Copy([1.0, 2, 3], [true, false, true]));
        Assert.Equal(Column.Copy(values).GetHashCode(), Column.Copy([1.0, 2, 3], [true, false, true]).GetHashCode());
        Assert.NotEqual(Column.Copy([1.0, 2, 3]), Column.Copy([1.0, 2, 3], [true, false, true]));
        Assert.Equal(Column.Copy([1.0, 2, 3]), Column.Copy([1.0, 2, 3], [true, true, true]));
    }

    [Fact]
    public void AnInfiniteValueIsAnErrorUntilTheCallerMarksItAsMissing()
    {
        int[] x = [0, 1, 2, 3];
        double[] y = [0, 1, double.PositiveInfinity, 3];

        Assert.False(Figure.Single(Plots.Line(x, y)).TryPrepare(out _, out var diagnostics));
        var fault = Assert.Single(diagnostics);
        Assert.Equal((PlotDiagnosticCode.InvalidData, "y", 2), (fault.Code, fault.Channel, fault.Row));

        // A flag of true changes nothing.
        Assert.False(Figure.Single(Panel.Create(Mark.Line(Column.Copy(x), Column.FromNullable<double>([0, 1, y[2], 3]))))
            .TryPrepare(out _, out _));

        var marked = Mark.Line(Column.Copy(x), Column.Copy(y, Array.ConvertAll(y, double.IsFinite)));
        Assert.Equal([new RowRun(0, 2), new RowRun(3, 1)], Prepare(Panel.Create(marked)).Panels[0].Layers[0].Runs);
    }

    [Fact]
    public void AFigureIsEmptyWhenNoRowIsComplete()
    {
        var allMissing = Mark.Line(Column.Copy([1, 2]), Column.FromNullable<double>([null, null]));
        var never = Mark.Points(Column.FromNullable<int>([1, null]), Column.FromNullable<int>([null, 1]));
        Panel[] empty =
        [
            Panel.Create(),
            Plots.Points(Array.Empty<int>(), Array.Empty<double>()),
            Panel.Create(allMissing),
            Panel.Create(never, allMissing),
        ];

        Assert.All(empty, panel =>
        {
            var prepared = Prepare(panel);
            Assert.True(prepared.IsEmpty);
            Assert.Null(prepared.Panels[0].X.Domain);
            Assert.Null(prepared.Panels[0].Y.Domain);

            // Limits of the caller's own are kept, and they are not data.
            var limited = Prepare(panel.WithX(Axis.Linear(_ten)).WithY(Axis.Linear(_ten)));
            Assert.True(limited.IsEmpty);
            Assert.Equal("10", $"{limited.Panels[0].X.Domain!.End}");
        });

        // These rows are data, although the page shows none of them.
        var outside = Prepare(Plots.Points([50], [50]).WithX(Axis.Linear(_ten)).WithY(Axis.Linear(_ten)));
        Assert.False(outside.IsEmpty);
        Assert.Empty(Draw(outside).Points);
        Assert.False(Prepare(Panel.Create(allMissing, Mark.Points(Column.Copy([1]), Column.Copy([1])))).IsEmpty);
    }

    [Fact]
    public void AnEmptyFigureKeepsTheNamesOfItsColumns()
    {
        var dose = Column.FromSeries(new Series<double>([double.NaN]).WithName("dose"));

        Assert.Equal("dose", Prepare(Plots.Points(dose, Column.Copy([1]))).Panels[0].X.Title);
    }

    // The present rows are 1 and 2, then 4, then 6 and 7. The value of each is its own row, so it is drawn at (row, row).
    private static void AssertGaps<T>(Column<T> values)
        where T : notnull
    {
        Assert.Equal(_present, Enumerable.Range(0, 8).Select(values.IsValid));
        var rows = Column.Copy(Enumerable.Range(0, 8).ToArray());
        foreach (var isVertical in new[] { true, false })
        {
            var panel = isVertical ? Plots.Points(rows, values) : Panel.Create(Mark.Points(values, rows));
            var line = isVertical ? Mark.Line(rows, values) : Mark.Line(values, rows);
            var prepared = Prepare(panel.Add(line));

            // The rows keep their places in the source.
            RowRun[] runs = [new(1, 2), new(4, 1), new(6, 2)];
            Assert.All(prepared.Panels[0].Layers, layer => Assert.Equal(runs, layer.Runs));
            Assert.All(prepared.Panels[0].Layers, layer => Assert.IsType<RowSource>(layer.Source));

            // The missing rows have no part in the limits, on either axis.
            Assert.All([prepared.Panels[0].X, prepared.Panels[0].Y], scale =>
                Assert.Equal(("0.7", "7.3"), ($"{scale.Domain!.Start}", $"{scale.Domain.End}")));

            var fixedLimits = Prepare(panel.Add(line).WithX(Axis.Linear(_ten)).WithY(Axis.Linear(_ten)));
            var file = Draw(fixedLimits);
            Assert.Equal([1, 2, 4, 6, 7], file.Points.Select(ToRow));
            Assert.Equal([[1, 2], [4, 4], [6, 7]], file.Lines.Select(part => part.Select(ToRow)));
        }
    }

    private static PreparedFigure Prepare(Panel panel)
    {
        return Figure.Single(panel).Prepare();
    }

    private static SvgFile Draw(PreparedFigure figure)
    {
        // Beside and below the plot area are the margin, the labels, a gap and a tick. Two digits of 6 make the widest label.
        var layout = FigureLayout.Create(figure, new(1043, 1040), new FixedTextMeasurer(), out var faults);
        Assert.Empty(faults);
        Assert.Equal(new RectD(29, 13, 1000, 1000), layout!.Panels[0].PlotArea);
        return SvgFile.Read(layout.Picture);
    }

    // The plot area starts at (29, 13). It is 1000 units wide and high and shows 0 to 10, so a row is 100 units from the next.
    private static double ToRow(PointD point)
    {
        var (x, y) = (Math.Round((point.X - 29) / 100, 4), Math.Round((1013 - point.Y) / 100, 4));
        Assert.Equal(x, y);
        return x;
    }
}
