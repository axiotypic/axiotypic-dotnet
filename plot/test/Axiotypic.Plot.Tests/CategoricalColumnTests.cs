// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class CategoricalColumnTests
{
    private static readonly string[] _stages = ["Started", "Processing", "Completed"];

    [Fact]
    public void AColumnEqualsTheSeriesWithAnOrderedSet()
    {
        string[] values = ["Completed", "Started", "Completed"];
        var series = Column.FromSeries(new Series<string>(values).WithCategories(CategorySet.CreateOrdered<string>(_stages)));
        var column = Column.Categorical(values, _stages);

        Assert.Equal(series, column);
        Assert.Equal(series.GetHashCode(), column.GetHashCode());
        Assert.Equal(Prepare(Plots.Counts(series)).GetTable("layer-1").SourceRows, Counts(column).SourceRows);
        Assert.NotEqual(series, Column.Copy(values));
        Assert.NotEqual(series, Column.Categorical(values, ["Completed", "Processing", "Started"]));
        Assert.Null(column.Name);
        Assert.Null(column.ValueLabels);
    }

    [Fact]
    public void ACountKeepsTheOrderAndTheUnusedCategory()
    {
        var table = Counts(Column.Categorical(["Completed", "Started", "Completed"], _stages));

        Assert.Equal(_stages, table.Values<string>("category"));
        Assert.Equal([1, 0, 2], table.Values<int>("count"));
        Assert.Equal([[1], [], [0, 2]], table.SourceRows.Select(rows => rows.ToArray()));
    }

    [Fact]
    public void ArraysSpansAndCollectionExpressionsNeedNoTypeArguments()
    {
        string[] values = ["b", "a"];
        string[] categories = ["a", "b", "c"];
        string?[] gaps = ["b", null];
        var column = Column.Categorical(values, categories);

        Assert.Equal(column, Column.Categorical(["b", "a"], ["a", "b", "c"]));
        Assert.Equal(column, Column.Categorical(values, ["a", "b", "c"]));
        Assert.Equal(column, Column.Categorical(["b", "a"], categories));
        Assert.Equal(column, Column.Categorical(categories: categories, values: values));
        Assert.Equal(column, Column.Categorical<string>(values.AsSpan(), categories.AsSpan()));
        Assert.Equal(Column.Categorical(gaps, categories), Column.Categorical(["b", null], categories));
        Assert.Equal([7, 3], Column.Categorical([7, 3], [7, 5, 3]).Values);
    }

    [Fact]
    public void ChangingTheSourcesAfterwardsHasNoEffect()
    {
        string[] values = ["Completed", "Started"];
        string[] categories = [.. _stages];
        var column = Column.Categorical(values, categories);
        var fromSpans = Column.Categorical<string>(values.AsSpan(), categories.AsSpan());

        Array.Fill(values, "Processing");
        Array.Reverse(categories);
        categories[1] = "Canceled";

        Assert.Equal(Column.Categorical(["Completed", "Started"], _stages), column);
        Assert.Equal(column, fromSpans);
        Assert.Equal([1, 0, 1], Counts(column).Values<int>("count"));
    }

    [Fact]
    public void LayersWithDifferentSubsetsSharePositions()
    {
        // The second layer repeats a category and lists its rows in another order.
        var first = Mark.Points(Column.Categorical(["Completed", "Started"], _stages), Column.Copy([1, 2]));
        var second = Mark.Points(Column.Categorical(["Processing", "Completed", "Processing"], _stages), Column.Copy([3, 4, 5]));
        var layout = FixedTextLayout.Create(Figure.Single(Panel.Create(first, second)).Prepare(TestContext.Current.CancellationToken));

        AssertPlaces(layout, layout.Panels[0], [2, 0, 1, 2, 1]);

        // Without the order, each layer has an order of its own.
        var inferred = Plots.Points(["Completed", "Started"], [1, 2]).Add(Mark.Points(["Processing", "Completed"], [3, 4]));
        AssertMismatch(inferred.WithX(Axis.Category()));
    }

    [Fact]
    public void PanelsWithACommonAxisSharePositions()
    {
        var upper = Plots.Points(Column.Categorical(["Completed"], _stages), Column.Copy([1]));
        var lower = Plots.Points(Column.Categorical(["Processing", "Started"], _stages), Column.Copy([2, 3]));
        var layout = FixedTextLayout.Create(Figure.Grid(2, 1, upper, lower).WithSharedX().Prepare(TestContext.Current.CancellationToken));

        Assert.Equal(layout.Panels[0].PlotArea.X, layout.Panels[1].PlotArea.X);
        Assert.Equal(layout.Panels[0].PlotArea.Width, layout.Panels[1].PlotArea.Width);
        AssertPlaces(layout, layout.Panels[1], [2, 1, 0]);

        var reversed = Plots.Points(Column.Categorical(["Completed"], ["Completed", "Processing", "Started"]), Column.Copy([1]));
        Assert.False(Figure.Grid(2, 1, reversed, lower).WithSharedX().TryPrepare(out _, out var faults));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(faults).Code);
    }

    [Fact]
    public void ARepeatedOrMissingCategoryIsRejected()
    {
        Assert.Throws<ArgumentException>("categories", () => Column.Categorical(["a"], ["a", "b", "a"]));
        Assert.Throws<ArgumentException>("categories", () => Column.Categorical(["a"], ["a", null!]));
        Assert.Throws<ArgumentException>("categories", () => Column.Categorical([1.0], [1, double.NaN]));
        Assert.Throws<ArgumentException>("categories", () => Column.Categorical([0.0], [0.0, -0.0]));
        Assert.Throws<ArgumentException>("categories", () => Column.Categorical<NaInt<int>>([1], [1, NaInt<int>.Na]));
    }

    [Fact]
    public void AValueOutsideTheCategoriesIsRejectedWithItsRow()
    {
        var error = Assert.Throws<ArgumentException>("values", () => Column.Categorical(["Started", null, "started"], _stages));
        Assert.Contains("started", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 2", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("values", () => Column.Categorical(["Started"], []));
    }

    [Fact]
    public void AMissingArrayIsRejected()
    {
        Assert.Throws<ArgumentNullException>("values", () => Column.Categorical((string[])null!, _stages));
        Assert.Throws<ArgumentNullException>("categories", () => Column.Categorical(_stages, (string[])null!));
    }

    [Fact]
    public void AMissingKeyKeepsItsRow()
    {
        var text = Column.Categorical(["Completed", null, "Started"], _stages);
        var number = Column.Categorical([3, double.NaN, 1], [1, 2, 3]);
        var integer = Column.Categorical<NaInt<int>>([3, NaInt<int>.Na, 1], [1, 2, 3]);

        AssertGap(text);
        AssertGap(number);
        AssertGap(integer);

        static void AssertGap<T>(Column<T> column)
            where T : notnull
        {
            Assert.Equal([true, false, true], Enumerable.Range(0, 3).Select(column.IsValid));
            Assert.False(Figure.Single(Plots.Counts(column)).TryPrepare(out _, out _));
            var table = Prepare(Plots.Counts(column, MissingObservationHandling.Omit)).GetTable("layer-1");
            Assert.Equal([1, 0, 1], table.Values<int>("count"));
            Assert.Equal([1], table.OmittedRows);
        }
    }

    [Fact]
    public void AKeyThatSaysItIsMissingIsAGapButNotACategory()
    {
        // The declared type has no missing value. Only the object in the row says that it is one.
        var (known, gap) = (new Key("a"), new Gap());
        Key[] values = [known, gap];
        var column = Column.Categorical(values, [known]);

        Assert.Equal([true, false], Enumerable.Range(0, 2).Select(column.IsValid));
        foreach (var keys in new[] { Column.Copy(values), column })
        {
            var table = Prepare(Plots.Counts(keys, MissingObservationHandling.Omit)).GetTable("layer-1");
            Assert.Equal([1], table.Values<int>("count"));
            Assert.Equal([1], table.OmittedRows);
        }

        Assert.Throws<ArgumentException>("categories", () => Column.Categorical([known], [known, gap]));
    }

    [Fact]
    public void NoRowsStillDeclareTheCategories()
    {
        Assert.Equal([0, 0, 0], Counts(Column.Categorical([], _stages)).Values<int>("count"));

        // As in a series, an empty set declares no categories.
        var series = new Series<double>([double.NaN]).WithCategories(CategorySet.CreateOrdered<double>());
        Assert.Equal(Column.FromSeries(series), Column.Categorical([double.NaN], Array.Empty<double>()));
    }

    [Fact]
    public void LabelsThatConflictAreReportedWhenTheFigureIsPrepared()
    {
        // The keys and the order agree, but only the series has labels.
        int[] codes = [40, 10];
        var labeled = Column.FromSeries(
            new Series<int>(codes).WithCategories(CategorySet.CreateOrdered(40, 10)).WithValueLabels([new(40, "Draft")]));
        AssertMismatch(Panel.Create(
            Mark.Points(labeled, Column.Copy([1, 2])), Mark.Points(Column.Categorical(codes, [40, 10]), Column.Copy([1, 2]))));

        // The keys differ, but a reader could not tell their labels apart.
        AssertInvalid(Column.Categorical([new Site(1, "North")], [new(1, "North"), new(2, "North")]));
        AssertInvalid(Column.Categorical(["North"], ["North", " "]));

        static void AssertInvalid<T>(Column<T> column)
            where T : notnull
        {
            Assert.False(Figure.Single(Plots.Counts(column)).TryPrepare(out _, out var faults));
            Assert.Equal(PlotDiagnosticCode.InvalidData, Assert.Single(faults).Code);
        }
    }

    private static PreparedFigure Prepare(Panel panel) => Figure.Single(panel).Prepare();

    private static PreparedTable Counts<T>(Column<T> column)
        where T : notnull => Prepare(Plots.Counts(column)).GetTable("layer-1");

    private static void AssertMismatch(Panel panel)
    {
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(faults).Code);
    }

    // Three categories divide the width into equal parts, and each point is in the middle of its part.
    private static void AssertPlaces(PlotLayout layout, PanelLayout panel, int[] expected)
    {
        var area = panel.PlotArea;
        var points = XDocument.Parse(SvgFile.Write(layout.Picture)).Descendants()
            .Where(element => element.Name.LocalName == "use")
            .Select(element => double.Parse(element.Attribute("x")!.Value, CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(expected.Length, points.Length);
        Assert.All(expected.Zip(points), pair =>
            Assert.Equal(area.X + ((pair.First + 0.5) / 3 * area.Width), pair.Second, 0.001));
    }

    private record Key(string Name);

    private sealed record Gap() : Key("gap"), INaValue
    {
        bool INaValue.HasValue => false;

        bool INaValue.IsNa => true;

        object INaValue.Value => throw new NaValueException();
    }

    private sealed record Site(int Code, string Town)
    {
        public override string ToString() => Town;
    }
}
