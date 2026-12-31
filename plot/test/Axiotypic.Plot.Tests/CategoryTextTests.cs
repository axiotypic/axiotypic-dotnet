// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class CategoryTextTests
{
    /// <summary>Lists equal values that .NET writes in different ways, with the text that all of them get.</summary>
    public static TheoryData<string, object[]> EqualValues => new()
    {
        { "1", [1m, 1.0m, 1.00m] },
        { "-1.5", [-1.5m, -1.50m] },
        { "100", [100m, 100.0m] },
        { "0", [0m, 0.00m, -0.0m] },
        { "0.0000001", [0.0000001m, 0.00000010m] },
        { "0.0000000000000000000000000001", [0.0000000000000000000000000001m] },
        { "79228162514264337593543950335", [decimal.MaxValue] },
        { "0", [0.0, -0.0] },
        { "0", [0f, -0f] },
        { "0", [Half.Zero, Half.NegativeZero] },
        { "0", [(BFloat16)0f, (BFloat16)(-0f)] },
        { "0", [new NFloat(0.0), new NFloat(-0.0)] },
        { "0", [new NaFloat<double>(0.0), new NaFloat<double>(-0.0)] },
        { "0", [new NaFloat<float>(0f), new NaFloat<float>(-0f)] },
        { "1000", [Parse<Decimal32>("1000"), Parse<Decimal32>("1E3"), Parse<Decimal32>("1.0E3")] },
        { "1000", [Parse<Decimal64>("1000"), Parse<Decimal64>("1E3"), Parse<Decimal64>("1000.0")] },
        { "0", [Parse<Decimal64>("0"), Parse<Decimal64>("-0"), Parse<Decimal64>("0.00"), Parse<Decimal64>("0E5")] },
        { "-0.025", [Parse<Decimal128>("-0.025"), Parse<Decimal128>("-2.50E-2")] },
        { "1.5E+300", [Parse<Decimal64>("1.5E300"), Parse<Decimal64>("1.50E300")] },
        { "2E-50", [Parse<Decimal64>("2E-50"), Parse<Decimal64>("2.0E-50")] },
        { "1000", [new NaFloat<Decimal64>(Parse<Decimal64>("1000")), new NaFloat<Decimal64>(Parse<Decimal64>("1E3"))] },
        { "<0; 0>", [new Complex(0.0, 0.0), new Complex(-0.0, 0.0), new Complex(0.0, -0.0)] },
    };

    [Theory]
    [MemberData(nameof(EqualValues))]
    public void EqualNumbersHaveOneText(string expected, object[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var value in values)
        {
            Assert.Equal(values[0], value);
            Assert.Equal(expected, Column.Copy([value]).Label(value));
        }
    }

    [Theory]
    [InlineData(1e300, "1E+300")]
    [InlineData(-2.5, "-2.5")]
    [InlineData(1e-7, "1E-07")]
    [InlineData(100.0, "100")]
    public void OtherNumbersKeepTheirText(double value, string expected) => Assert.Equal(expected, Column.Copy([value]).Label(value));

    [Fact]
    public void ValuesThatAreNoNumbersKeepTheirText()
    {
        Assert.Equal("1.00", Column.Copy(["1.00"]).Label("1.00"));
        Assert.Equal("-0", Column.Copy(["-0"]).Label("-0"));
        Assert.Equal("1.10", Column.Copy([new Version(1, 10)]).Label(new(1, 10)));
        Assert.Equal("Infinity", Column.Copy([Parse<Decimal64>("1")]).Label(Decimal64.PositiveInfinity));
    }

    [Fact]
    public void EqualFiguresAgreeWhateverDigitsTheirDecimalsKeep()
    {
        CheckEqual(Points(1.0m, 1.0m), Points(1.0m, 1.00m), Points(1.00m, 1.0m), Points(1m, 1.000m));

        static Figure Points(decimal first, decimal second) => Figure.Single(
            Plots.Points([first], [1]).Add(Mark.Points(Column.Copy([second]), Column.Copy([2]))).WithX(Axis.Category()));
    }

    [Fact]
    public void EqualFiguresAgreeWhateverSignTheirZerosHave()
    {
        CheckEqual(Bars(0.0, 0.0), Bars(-0.0, 0.0), Bars(0.0, -0.0), Bars(-0.0, -0.0));

        static Figure Bars(double first, double second) => Figure.Single(
            Panel.Create(Mark.Bars([first, 2], [1, 2]), Mark.Bars([second, 2], [3, 4])).WithBarLayout(BarLayout.Grouped));
    }

    [Fact]
    public void EqualFiguresAgreeOnASharedAxis()
    {
        CheckEqual(Grid(1.0m, 1.0m), Grid(1.0m, 1.00m), Grid(1m, 1.0m));

        static Figure Grid(decimal first, decimal second) => Figure.Grid(
            1, 2, Plots.Bars([first, 2], [1, 2]), Plots.Bars([second, 2], [3, 4])).WithSharedX();
    }

    [Fact]
    public void ADeclaredCategoryKeepsItsTextBesideAnInferredOne()
    {
        // The declared 1.0 counts in either order, in one panel and on a shared axis.
        var declared = Mark.Points(Declare([1.0m, 2.50m]), Column.Copy([1, 2]));
        foreach (var other in new[] { 1m, 1.0m, 1.00m })
        {
            var inferred = Mark.Points(Column.Copy([other, 2.5m]), Column.Copy([3, 4]));
            foreach (var (first, second) in new[] { (declared, inferred), (inferred, declared) })
            {
                Assert.Equal(["1.0", "2.50"], Categories(Figure.Single(Panel.Create(first, second).WithX(Axis.Category())))[0]);
                var grid = Figure.Grid(1, 2, Panel.Create(first).WithX(Axis.Category()), Panel.Create(second).WithX(Axis.Category())).WithSharedX();
                Assert.All(Categories(grid), texts => Assert.Equal(["1.0", "2.50"], texts));
            }
        }
    }

    [Fact]
    public void DeclaredCategoriesThatReadDifferentlyStillDiffer()
    {
        var (first, second) = (Declare([1.0m, 2m]), Declare([1.00m, 2m]));
        Assert.NotEqual(first, second);
        var inferred = Column.Copy([1m, 2m]);
        foreach (var columns in new[] { new[] { first, second }, [inferred, first, second], [first, inferred, second], [second, first, inferred] })
        {
            var panel = Panel.Create([.. columns.Select(column => Mark.Points(column, Column.Copy([1, 2])))]).WithX(Axis.Category());
            Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
            Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(faults).Code);
        }

        // A comparer can declare both zeros as categories of their own. They keep their signs.
        var zeros = ReadOnlySeries.Create([0.0, -0.0]).WithCategories(
            ReadOnlyCategorySet.Create(new HashSet<double>([0.0, -0.0], new SignedComparer()), new SignedComparer()));
        Assert.Equal(["0", "-0"], Categories(Figure.Single(Plots.Counts(zeros)))[0]);
    }

    [Fact]
    public void ALabelOfTheCallerMustStillMatch()
    {
        var labeled = new Series<decimal>([1.0m, 2m]).WithValueLabels([new(1.0m, "Low"), new(2m, "High")]);
        var named = Mark.Points(Column.FromSeries(labeled), Column.Copy([1, 2]));
        Assert.Equal(["Low", "High"], Categories(Figure.Single(Panel.Create(named).WithX(Axis.Category())))[0]);

        var panel = Panel.Create(named, Mark.Points(Column.Copy([1.0m, 2m]), Column.Copy([1, 2]))).WithX(Axis.Category());
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(faults).Code);
    }

    [Fact]
    public void TablesKeepTheOriginalValuesAndShowTheTextOfTheAxis()
    {
        var bars = Panel.Create(Mark.Bars([1.00m, 2.0m], [1, 2]).WithKey("bars")).WithBarLayout(BarLayout.Grouped);
        var table = Figure.Single(bars).Prepare().GetTable("bars");
        Assert.Equal(["1.00", "2.0"], table.Values<decimal>("category").Select(value => value.ToString(CultureInfo.InvariantCulture)));
        Assert.Equal(("1", "2"), (table.Columns[0].Display(0), table.Columns[0].Display(1)));

        // A declared category reads the same in the table and on the axis, also when the table has fewer rows.
        var declared = Panel.Create(Mark.Bars(Declare([1.00m, 2.0m]), Column.Copy([1.0, double.NaN])).WithKey("bars")).WithBarLayout(BarLayout.Grouped);
        Assert.Equal("1.00", Figure.Single(declared).Prepare().GetTable("bars").Columns[0].Display(0));
        Assert.Equal(["1.00", "2.0"], Categories(Figure.Single(declared))[0]);
    }

    private static T Parse<T>(string text)
        where T : IParsable<T> => T.Parse(text, CultureInfo.InvariantCulture);

    private static Column<decimal> Declare(decimal[] values) =>
        Column.FromSeries(ReadOnlySeries.Create(values).WithCategories(ReadOnlyCategorySet.Create(values)));

    private static string[][] Categories(Figure figure) => [.. figure.Prepare().Panels.Select(panel => panel.X.Categories.ToArray())];

    /// <summary>Checks that equal figures have equal hashes and give the same categories, summary and page.</summary>
    private static void CheckEqual(params Figure[] figures)
    {
        var first = figures[0];
        Assert.True(first.TryPrepare(out var expected, out _));
        foreach (var figure in figures)
        {
            Assert.Equal(first, figure);
            Assert.Equal(first.GetHashCode(), figure.GetHashCode());
            Assert.True(figure.TryPrepare(out var prepared, out var faults), string.Join(' ', faults.Select(fault => fault.Message)));
            Assert.Equal(expected.Summary, prepared.Summary);
            Assert.Equal(Categories(first), Categories(figure));
            Assert.Equal(Write(first), Write(figure));
        }

        static byte[] Write(Figure figure)
        {
            using var stream = new MemoryStream();
            figure.Layout(TestContext.Current.CancellationToken).WriteSvg(stream);
            return stream.ToArray();
        }
    }

    private sealed class SignedComparer : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => BitConverter.DoubleToInt64Bits(x) == BitConverter.DoubleToInt64Bits(y);

        public int GetHashCode(double obj) => BitConverter.DoubleToInt64Bits(obj).GetHashCode();
    }
}
