// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class CategoryLabelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EqualFiguresWithEqualNumbersPrepareAlike()
    {
        Check([1.0m, 2.50m, 0m], [1.00m, 2.5m, new decimal(0, 0, 0, true, 2)], "1", "2.5", "0");
        Check([0.0, 1.5], [-0.0, 1.5], "0", "1.5");
        Check([0f], [-0f], "0");
        Check([Half.Zero], [Half.NegativeZero], "0");
        Check([(BFloat16)0f], [(BFloat16)(-0f)], "0");
        Check([(NFloat)0.0], [(NFloat)(-0.0)], "0");
        Check([(NaFloat<double>)0.0], [(NaFloat<double>)(-0.0)], "0");
        Check([(NaFloat<float>)0f], [(NaFloat<float>)(-0f)], "0");
        Check([Parse<Decimal32>("1.0"), Parse<Decimal32>("0")], [Parse<Decimal32>("1.00"), Parse<Decimal32>("-0.0")], "1", "0");
        Check([Parse<Decimal64>("100")], [Parse<Decimal64>("1E2")], "100");
        Check([Parse<Decimal128>("100")], [Parse<Decimal128>("1.0E2")], "100");
        Check([(NaFloat<Decimal64>)Parse<Decimal64>("1.0")], [(NaFloat<Decimal64>)Parse<Decimal64>("1.00")], "1");

        // An object column compares the numbers in the same way.
        Check<object>([1.0m, "1.0"], [1.00m, "1.0"], "1", "1.0");

        static void Check<T>(T[] values, T[] others, params string[] labels)
            where T : notnull
        {
            var (first, second) = (Column.Copy(values), Column.Copy(others));
            Assert.True(first.Equals(second));
            Assert.Equal(first.GetHashCode(), second.GetHashCode());
            Assert.NotEqual(first.Values.Select(Text), second.Values.Select(Text));

            // Put each column beside the first one, in both orders, on one axis and on a shared one.
            foreach (var arrange in new Func<Column<T>, Column<T>, Figure>[] { Overlay, Share })
            {
                Figure[] figures = [arrange(first, first), arrange(first, second), arrange(second, first), arrange(second, second)];
                Assert.Single(figures.Distinct());
                Assert.All(figures, figure => Assert.All(
                    figure.Prepare().Panels, panel => Assert.Equal(labels, panel.X.Categories)));
            }

            // The tables show the same text too.
            Assert.Equal(labels, TableLabels(Mark.Bars(first, Heights(first))));
            Assert.Equal(labels, TableLabels(Mark.Bars(second, Heights(second))));
            Assert.Equal(labels, TableLabels(Mark.Counts(second)));
        }

        static T Parse<T>(string text)
            where T : INumberBase<T> => T.Parse(text, CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData("1.00", "1")]
    [InlineData("-12.50", "-12.5")]
    [InlineData("100", "100")]
    [InlineData("0.0001", "0.0001")]
    [InlineData("0.000", "0")]
    [InlineData("0.0000000000000000000000000010", "0.000000000000000000000000001")]
    [InlineData("79228162514264337593543950335", "79228162514264337593543950335")]
    [InlineData("7.9228162514264337593543950335", "7.9228162514264337593543950335")]
    public void AnInferredDecimalHasNoTrailingZeros(string number, string expected)
    {
        Assert.Equal(expected, CategoryText.Infer(decimal.Parse(number, CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("1000000", "1000000")]
    [InlineData("10E5", "1000000")]
    [InlineData("0E5", "0")]
    [InlineData("-0.00", "0")]
    [InlineData("-123.450", "-123.45")]
    [InlineData("1.0E-9", "1E-09")]
    [InlineData("10E89", "1E+90")]
    [InlineData("9.999999", "9.999999")]
    public void AnInferredIeeeDecimalHasOneTextForEveryExponent(string number, string expected)
    {
        Assert.Equal(expected, CategoryText.Infer(Decimal32.Parse(number, CultureInfo.InvariantCulture)));
        Assert.Equal(expected, CategoryText.Infer(Decimal64.Parse(number, CultureInfo.InvariantCulture)));
        Assert.Equal(expected, CategoryText.Infer(Decimal128.Parse(number, CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void InferredTextYieldsToTheDeclaredTextOfAnEqualNumber()
    {
        var declared = Declare([2.50m, 1.0m], [1.00m, 2.50m]);
        foreach (var inferred in new[] { Column.Copy([1.00m, 2.50m]), Column.Copy([1m, 2.5m]) })
        {
            foreach (var figure in new[] { Overlay(declared, inferred), Overlay(inferred, declared), Share(declared, inferred), Share(inferred, declared) })
            {
                Assert.All(figure.Prepare(Token).Panels, panel => Assert.Equal(["1.00", "2.50"], panel.X.Categories));
            }
        }
    }

    [Fact]
    public void DeclaredTextAndOrderMustStillAgree()
    {
        var exact = new TotalOrderIeee754Comparer<double>();
        CheckConflict(Declare([], [1.0m]), Declare([], [1.00m]));
        CheckConflict(Declare([], [1m, 2m]), Column.Copy([2m, 1m]));
        CheckConflict(Column.FromSeries(new Series<decimal>([1m, 2m]).WithCategories(CategorySet.CreateOrdered(1m, 2m))), Column.Copy([1m, 2m]));

        // Each zero matches the inferred one, but not the other.
        var (positive, negative) = (Declare([], [0.0], exact), Declare([], [-0.0], exact));
        CheckConflict(positive, negative);
        CheckConflict(Column.Copy([0.0]), positive, negative);
        CheckConflict(positive, Column.Copy([0.0]), negative);

        // With both, there are two categories, and the inferred zeros are only one.
        var both = Declare([-0.0, 0.0], [0.0, -0.0], exact);
        Assert.Equal(["0", "-0"], Overlay(both, both).Prepare(Token).Panels[0].X.Categories);
        CheckConflict(both, Column.Copy([0.0, -0.0]));
    }

    [Fact]
    public void ValueLabelsMustStillAgree()
    {
        var one = Label(1.0m, "One");
        AssertLabels("One", Overlay(one, Label(1.00m, "One")));
        AssertLabels("One", Share(Label(1.00m, "One"), one));
        CheckConflict(one, Label(1.00m, "Single"));
        CheckConflict(one, Column.Copy([1.0m]));

        // A label can keep the trailing zeros.
        AssertLabels("1.00", Overlay(Label(1m, "1.00"), Label(1.00m, "1.00")));

        static Column<decimal> Label(decimal value, string label) =>
            Column.FromSeries(new Series<decimal>([value]).WithValueLabels([new(1m, label)]));

        static void AssertLabels(string label, Figure figure) =>
            Assert.All(figure.Prepare().Panels, panel => Assert.Equal([label], panel.X.Categories));
    }

    [Fact]
    public void TablesKeepTheOriginalNumbers()
    {
        var values = Column.Copy([1.00m, 2.50m, 1.0m]);
        Assert.Equal(["1.00", "2.50"], Numbers(Mark.Counts(values)));
        Assert.Equal(["1.00", "2.50"], Numbers(Mark.BoxPlot(values, Heights(values))));
        Assert.Equal(["1", "2.5"], TableLabels(Mark.BoxPlot(values, Heights(values))));
        Assert.Equal(["1.00", "2.50"], Numbers(Mark.Bars(Column.Copy([1.00m, 2.50m]), Column.Copy([3, 4]))));

        var zero = Table(Mark.Bars(Column.Copy([-0.0]), Column.Copy([3]))).Values<double>("category");
        Assert.True(double.IsNegative(Assert.Single(zero)));

        static IEnumerable<string> Numbers(Layer layer) => Table(layer).Values<decimal>("category").Select(Text);
    }

    [Fact]
    public void ATableShowsTheDeclaredTextOfARow()
    {
        // These columns are equal, because the set does not tell the spellings apart.
        var (first, second) = (Declare([1.0m, 2m], [2m, 1.0m]), Declare([1.00m, 2m], [2m, 1.0m]));
        Assert.True(first.Equals(second));
        Assert.Equal(["1.0", "2"], TableLabels(Mark.Bars(first, Column.Copy([3, 4]))));
        Assert.Equal(["1.0", "2"], TableLabels(Mark.Bars(second, Column.Copy([3, 4]))));

        // The text also stays when the table leaves a row out, or has a row for each category.
        Assert.Equal(["1.0"], TableLabels(Mark.Bars(second, Column.Copy([3, double.NaN]))));
        Assert.Equal(["2", "1.0"], TableLabels(Mark.Counts(second)));
        Assert.Equal(["2", "1.0"], TableLabels(Mark.BoxPlot(second, Column.Copy([3, 4]))));

        // This set does tell them apart.
        var zeros = Declare([-0.0, 0.0], [0.0, -0.0], new TotalOrderIeee754Comparer<double>());
        Assert.Equal(["-0", "0"], TableLabels(Mark.Bars(zeros, Column.Copy([3, 4]))));
    }

    [Fact]
    public void TheLargestIeeeDecimalsHaveNoTrailingZerosEither()
    {
        Assert.Equal("1E+96", CategoryText.Infer(Decimal32.Parse("1E96", CultureInfo.InvariantCulture)));
        Assert.Equal("-1.5E+96", CategoryText.Infer(Decimal32.Parse("-1.5E96", CultureInfo.InvariantCulture)));
        Assert.Equal("1E+384", CategoryText.Infer(Decimal64.Parse("1E384", CultureInfo.InvariantCulture)));
        Assert.Equal("1E+6144", CategoryText.Infer(Decimal128.Parse("1E6144", CultureInfo.InvariantCulture)));
        Assert.Equal("9.999999E+96", CategoryText.Infer(Decimal32.MaxValue));
        Assert.Equal("1E-101", CategoryText.Infer(Decimal32.Epsilon));
    }

    [Fact]
    public void DeclaredTextCannotRepeatAValueLabel()
    {
        // The labels of the first are 1 and 1.00, and those of the second are 1.00 and 1.00.
        var inferred = Column.FromSeries(new Series<decimal>([1m, 2m]).WithValueLabels([new(2m, "1.00")]));
        var declared = Column.FromSeries(
            new Series<decimal>([1m, 2m]).WithCategories(CategorySet.Create([1.00m, 2m])).WithValueLabels([new(2m, "1.00")]));
        Assert.Equal(["1", "1.00"], Overlay(inferred, inferred).Prepare(Token).Panels[0].X.Categories);
        foreach (var figure in new[]
        {
            Overlay(inferred, declared), Overlay(declared, inferred), Overlay(declared, declared),
            Share(inferred, declared), Share(declared, inferred),
        })
        {
            Assert.False(figure.TryPrepare(out _, out var faults));
            Assert.Equal((PlotDiagnosticCode.InvalidData, "x"), (Assert.Single(faults).Code, faults[0].Channel));
        }
    }

    [Theory]
    [InlineData("1")]
    [InlineData("1.00")]
    public void AValueLabelStillCountsAfterAnotherLayerOrPanel(string label)
    {
        // The label 1 conflicts with the declared 1.00, and the label 1.00 with the inferred 1. The other pairs agree.
        var (declared, inferred) = (Declare([1m], [1.00m]), Column.Copy([1m]));
        var labeled = Column.FromSeries(new Series<decimal>([1m]).WithValueLabels([new(1m, label)]));
        CheckConflict(declared, inferred, labeled);
        CheckConflict(inferred, labeled, declared);
        CheckConflict(labeled, declared, inferred);

        // The message names the two panels that conflict, and not the one that agrees with both.
        Column<decimal>[] columns = label == "1" ? [inferred, labeled, declared] : [declared, labeled, inferred];
        Assert.False(Share(columns).TryPrepare(out _, out var faults));
        Assert.StartsWith("Panels 'panel-2' and 'panel-3' ", Assert.Single(faults).Message, StringComparison.Ordinal);
    }

    private static Column<T> Declare<T>(T[] values, T[] categories, IEqualityComparer<T>? comparer = null)
        where T : IEquatable<T>
    {
        comparer ??= EqualityComparer<T>.Default;
        var set = ReadOnlyCategorySet.Create(new HashSet<T>(categories, comparer), comparer);
        return Column.FromSeries(new ReadOnlySeries<T>(values, categories: set));
    }

    private static Column<int> Heights<T>(Column<T> values)
        where T : notnull => Column.Copy(Enumerable.Range(1, values.Values.Length).ToArray());

    private static Figure Overlay<T>(params Column<T>[] columns)
        where T : notnull =>
        Figure.Single(Panel.Create([.. columns.Select(column => Mark.Points(column, Heights(column)))]).WithX(Axis.Category()));

    private static Figure Overlay<T>(Column<T> first, Column<T> second)
        where T : notnull => Overlay([first, second]);

    private static Figure Share<T>(params Column<T>[] columns)
        where T : notnull =>
        Figure.Grid(1, columns.Length, [.. columns.Select(column => Plots.Points(column, Heights(column)).WithX(Axis.Category()))]).WithSharedX();

    private static Figure Share<T>(Column<T> first, Column<T> second)
        where T : notnull => Share([first, second]);

    private static void CheckConflict<T>(params Column<T>[] columns)
        where T : notnull
    {
        foreach (var order in new[] { columns, [.. columns.Reverse()] })
        {
            foreach (var figure in new[] { Overlay(order), Share(order) })
            {
                Assert.False(figure.TryPrepare(out _, out var faults));
                var fault = Assert.Single(faults);
                Assert.Equal((PlotDiagnosticCode.AxisTypeMismatch, "x"), (fault.Code, fault.Channel));
            }
        }
    }

    private static PreparedTable Table(Layer layer) => Figure.Single(Panel.Create(layer).WithBarLayout(BarLayout.Grouped)).Prepare().GetTable("layer-1");

    private static IEnumerable<object> TableLabels(Layer layer)
    {
        var column = Table(layer).Columns[0];
        return Enumerable.Range(0, column.Length).Select(column.Display);
    }

    private static string Text<T>(T value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
}
