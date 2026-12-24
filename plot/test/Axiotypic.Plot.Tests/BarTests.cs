// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class BarTests
{
    private static readonly Series<int> _stages =
        Series.Create([70, 40, 70], "stage", CategorySet.CreateOrdered(40, 10, 70))
            .WithValueLabels([new(40, "Started"), new(10, "Practicing"), new(70, "Complete")]);

    [Fact]
    public void TheStageChartCountsOneZeroAndTwoInDeclaredOrder()
    {
        var table = Figure.Single(Plot.Counts(_stages)).Prepare().Table("layer-1");

        Assert.Equal([40, 10, 70], table.Values<int>("key"));
        Assert.Equal([0, 1, 2], table.Values<int>("position"));
        Assert.Equal(["Started", "Practicing", "Complete"], table.Values<string>("text"));
        Assert.Equal([1, 0, 2], table.Values<int>("count"));
        Assert.Null(table.CountBelow);
        Assert.Null(table.CountAbove);
    }

    [Fact]
    public void CountsAgreeWithNumerics()
    {
        var random = new Philox(6);
        var values = Enumerable.Range(0, 500).Select(_ => (int)(random.NextDouble() * 30) is 7 ? NaInt<int>.Na : (int)(random.NextDouble() * 20)).ToArray();
        CategorySet<NaInt<int>>[] sets =
        [
            CategorySet.CreateOrdered([.. Enumerable.Range(0, 25).Reverse().Select(value => (NaInt<int>)value)]),
            CategorySet.Create([.. Enumerable.Range(0, 25).Select(value => (NaInt<int>)(value * 7 % 25))]),
            CategorySet.Create([1, NaInt<int>.Na, .. Enumerable.Range(0, 25).Where(value => value != 1).Select(value => (NaInt<int>)value)]),
        ];

        Assert.All(sets, set =>
        {
            var series = new Series<NaInt<int>>(values).WithCategories(set);
            var layer = Prepare(Plot.Counts(series)).Layers[0];

            Assert.Equal(series.CategoryCounts(), layer.Table!.Values<int>("count"));
            Assert.Equal([.. set], layer.Table.Values<NaInt<int>>("key"));

            // Each set of rows holds exactly the rows of its category.
            var source = Assert.IsType<RowSetSource>(layer.Source);
            Assert.All(set.Index(), pair => Assert.Equal(
                Enumerable.Range(0, values.Length).Where(row => values[row].Equals(pair.Item)),
                source.Rows[source.Offsets[pair.Index]..source.Offsets[pair.Index + 1]]));
        });
    }

    [Fact]
    public void AMissingCategoryHasABandOnlyWhenTheSetListsIt()
    {
        var listed = Prepare(Panel.Create(Mark.Counts(Column.FromSeries(
            new Series<string>(["b", null!, "a", null!]).WithCategories(CategorySet.Create<string>(["a", null!, "b"]))))));
        Assert.Equal(["a", "NA", "b"], listed.X.Categories!.Texts);
        Assert.Equal([1, 2, 1], listed.Layers[0].Table!.Values<int>("count"));

        var unlisted = Prepare(Panel.Create(Mark.Counts(Column.Copy(["b", null!, "a", null!]))));
        Assert.Equal(["b", "a"], unlisted.X.Categories!.Texts);
        Assert.Equal([1, 1], unlisted.Layers[0].Table!.Values<int>("count"));

        // Only the rows that no band counts are left out.
        Assert.Empty(listed.Layers[0].Excluded);
        Assert.Equal([1, 3], unlisted.Layers[0].Excluded);
    }

    [Fact]
    public void AListedMissingCategoryIsAPlaceForEveryMark()
    {
        var series = new Series<string>(["b", null!, "a"]).WithCategories(CategorySet.Create<string>(["a", null!, "b"]));
        var categories = Column.FromSeries(series);
        var heights = Column.Copy([1, 2, 3]);
        RowRun[] all = [new(0, 3)];

        foreach (var mark in new[] { Mark.Bars(categories, heights), Mark.Points(categories, heights), Mark.Line(categories, heights) })
        {
            var layer = Prepare(Panel.Create(mark).WithX(Axis.Category())).Layers[0];
            Assert.Equal(all, layer.Runs);
            Assert.Equal([2, 1, 0], Assert.IsType<PreparedCategoryColumn<string>>(layer.Channels[0]).Positions);
        }

        Assert.Equal(all, Prepare(Panel.Create(Mark.Points(heights, categories)).WithY(Axis.Category())).Layers[0].Runs);

        // A missing height still has no bar, and a missing value that the categories do not list still has no place.
        Assert.Equal([new RowRun(0, 1), new RowRun(2, 1)], Prepare(Panel.Create(Mark.Bars(categories, Column.Copy([1, double.NaN, 3])))).Layers[0].Runs);
        Assert.Equal([new RowRun(0, 1), new RowRun(2, 1)], Prepare(Plot.Bars(["b", null!, "a"], [1, 2, 3])).Layers[0].Runs);
    }

    [Fact]
    public void ValuesThatCanBeMissingHaveTheSameTextInEveryCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            AssertText("-1.5", (NaValue<decimal>)(-1.5m));
            AssertText("12/24/2026", (NaValue<DateOnly>)new DateOnly(2026, 12, 24));
            AssertText("-1.5", new NaFloat<double>(-1.5));
            AssertText("-1", (NaInt<int>)(-1));
            AssertText("a", (NaValue<string>)"a");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        static void AssertText<T>(string text, T value)
            where T : notnull
        {
            Assert.Equal([text], Prepare(Panel.Create(Mark.Counts(Column.Copy([value])))).X.Categories!.Texts);
        }
    }

    [Theory]
    [InlineData(typeof(long), true)]
    [InlineData(typeof(NaInt<long>), true)]
    [InlineData(typeof(NaValue<long>), true)]
    [InlineData(typeof(NaValue<DateTime>), true)]
    [InlineData(typeof(NaInt<DateTime64>), true)]
    [InlineData(typeof(Guid), true)]
    [InlineData(typeof(string), false)]
    [InlineData(typeof(NaValue<string>), false)]
    public void KeysWithAPublicHashAreSorted(Type type, bool isSorted)
    {
        Assert.Equal(isSorted, CategoryHash.IsPublic(type));
    }

    [Fact]
    public void SortedKeysThatCanBeMissingAreFound()
    {
        var day = new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);
        NaValue<DateTime>[] values = [day.AddDays(1), day, NaValue<DateTime>.Na, day.AddDays(1)];

        Assert.Equal([2, 1], Prepare(Panel.Create(Mark.Counts(Column.Copy(values)))).Layers[0].Table!.Values<int>("count"));
    }

    [Fact]
    public void ValuesWithNoDeclaredCategoriesKeepTheOrderInWhichTheyAppear()
    {
        AssertOrder(["b", "a", "c"], [2, 1, 1], ["b", "a", "b", "c"]);
        AssertOrder([3.0, -1, 0], [1, 1, 2], [3, -1, 0.0, -0.0]);
        AssertOrder([new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1)], [1, 1], [new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1)]);
        AssertOrder([DateTime.MaxValue, default], [1, 1], [DateTime.MaxValue, default]);

        static void AssertOrder<T>(T[] keys, int[] counts, T[] values)
            where T : notnull
        {
            var table = Prepare(Panel.Create(Mark.Counts(Column.Copy(values)))).Layers[0].Table!;
            Assert.Equal(keys, table.Values<T>("key"));
            Assert.Equal(counts, table.Values<int>("count"));
        }
    }

    [Fact]
    public void AValueThatIsNotDeclaredIsReportedWithItsRow()
    {
        // A series checks its values once, but shares the array of the caller, who can still change it.
        int[] codes = [70, 40, 70];
        var series = Series.Create(codes, "stage", CategorySet.CreateOrdered(40, 10, 70));
        codes[1] = 99;

        AssertFault(Plot.Counts(series), PlotDiagnosticCode.InvalidData, "x", 1, "Layer 'layer-1' has a value in row 1 of its x channel that is not one of its declared categories.");
        AssertFault(
            Panel.Create(Mark.Bars(Column.FromSeries(series), Column.Copy([1, 2, double.NaN]))),
            PlotDiagnosticCode.InvalidData, "x", 1, "Layer 'layer-1' has a value in row 1");
        Assert.Throws<NumericsArgumentException>(() => Series.Create([99], "stage", CategorySet.CreateOrdered(40, 10, 70)));
    }

    [Fact]
    public void ASetKeepsItsOwnRuleForEqualCategories()
    {
        var set = CategorySet.Create(new HashSet<string>(["low", "high"], StringComparer.OrdinalIgnoreCase));
        var panel = Prepare(Plot.Counts(new Series<string>(["LOW", "low", "High"]).WithCategories(set)));

        Assert.Equal(["low", "high"], panel.X.Categories!.Texts);
        Assert.Equal([2, 1], panel.Layers[0].Table!.Values<int>("count"));
    }

    [Fact]
    public void TwoCategoriesWithOneLabelStayApart()
    {
        // The label of the first category is the text of the second, which has no label.
        var labeled = new Series<int>([1, 2, 3])
            .WithCategories(CategorySet.CreateOrdered(1, 2, 3))
            .WithValueLabels([new(1, "2"), new(3, "2 (1)")]);
        Assert.Equal(["2 (1)", "2", "2 (1) #3"], Prepare(Plot.Counts(labeled)).X.Categories!.Texts);

        // These two are different values with the same text.
        var texts = Prepare(Panel.Create(Mark.Counts(Column.Copy([new Named(1), new Named(2)])))).X.Categories!.Texts;
        Assert.Equal(["same", "same #2"], texts);
    }

    [Fact]
    public void BarsStandOnZero()
    {
        AssertLimits("0", "9", [3, 9]);
        AssertLimits("-9", "0", [-3, -9]);
        AssertLimits("-3", "9", [-3, 9]);
        AssertLimits("0", "0.5", [0.5]);
        AssertLimits("0", "1", [0, 0]);
        AssertLimits("0", "1", [0.0, -0.0]);

        // Points alone still get a step on each side.
        Assert.Equal("4", $"{Prepare(Plot.Points([0], [5])).Y.Domain!.Start}");

        static void AssertLimits<T>(string start, string end, T[] heights)
            where T : notnull
        {
            var domain = Prepare(Plot.Bars(Enumerable.Range(0, heights.Length).ToArray(), heights)).Y.Domain!;
            Assert.Equal((start, end), ($"{domain.Start}", $"{domain.End}"));
        }
    }

    [Fact]
    public void ABarWithNoHeightKeepsItsPlace()
    {
        var panel = Prepare(Plot.Bars(["a", "b", "c"], [1, double.NaN, 3]));

        Assert.Equal(["a", "b", "c"], panel.X.Categories!.Texts);
        Assert.Equal([new RowRun(0, 1), new RowRun(2, 1)], panel.Layers[0].Runs);

        var empty = Prepare(Plot.Bars(["a"], [double.NaN]));
        Assert.Equal(["a"], empty.X.Categories!.Texts);
        Assert.Null(empty.Y.Domain);
    }

    [Fact]
    public void ARepeatedCategoryIsReported()
    {
        AssertFault(
            Plot.Bars(["a", "b", "a"], [1, 2, 3]),
            PlotDiagnosticCode.InvalidData, "x", 2, "Layer 'layer-1' has the same category in rows 0 and 2. Give each category one bar.");

        // A row with no height draws no bar, so it repeats nothing.
        Assert.Equal(2, Prepare(Plot.Bars(["a", "b", "a"], [double.NaN, 2, 3])).X.Categories!.Texts.Length);
    }

    [Fact]
    public void TheFirstLayerSetsTheCategories()
    {
        var heights = Mark.Bars(Column.Copy([70, 40]), Column.Copy([1.5, 0.5]));
        var points = Mark.Points(Column.Copy([10, 70]), Column.Copy([1, 2]));

        var panel = Prepare(Plot.Counts(_stages).Add(heights).Add(points));

        Assert.Equal(["Started", "Practicing", "Complete"], panel.X.Categories!.Texts);
        Assert.Equal([2, 0], Positions(panel.Layers[1]));
        Assert.Equal([1, 2], Positions(panel.Layers[2]));

        // The order of the bars layer comes first here, and it has no 10.
        AssertFault(
            Panel.Create(heights, Mark.Counts(Column.FromSeries(_stages))),
            PlotDiagnosticCode.InvalidData, "x", null, "Layer 'layer-2' has the category 'Practicing', but the x axis of panel 'panel-1' does not.");
        AssertFault(
            Panel.Create(heights, Mark.Points(Column.Copy([70L]), Column.Copy([1]))),
            PlotDiagnosticCode.AxisTypeMismatch, "x", null, "The x axis of panel 'panel-1' has categories of type Int32, but layer 'layer-2' has Int64 values");

        static IEnumerable<int> Positions(PreparedLayer layer)
        {
            return Assert.IsType<PreparedCategoryColumn<int>>(layer.Channels[0]).Positions;
        }
    }

    [Fact]
    public void AnEmptyLayerSetsNoCategories()
    {
        // Its type does not matter either.
        var empty = Mark.Counts(Column.Copy(Array.Empty<string>()));

        var panel = Prepare(Panel.Create(empty, Mark.Counts(Column.FromSeries(_stages)), empty));

        Assert.Equal(["Started", "Practicing", "Complete"], panel.X.Categories!.Texts);
    }

    [Fact]
    public void TwoCountsAtOnePlaceAreReported()
    {
        // The set of the first layer ignores case, so both categories of the second layer have the same place.
        var loose = new Series<string>(["low"]).WithCategories(CategorySet.Create(new HashSet<string>(["low"], StringComparer.OrdinalIgnoreCase)));

        AssertFault(
            Plot.Counts(loose).Add(Mark.Counts(Column.Copy(["low", "LOW"]))),
            PlotDiagnosticCode.InvalidData, "x", null, "Layer 'layer-2' has the categories 'low' and 'LOW', which have one place on the x axis of panel 'panel-1'.");
    }

    [Fact]
    public void PointsCanUseACategoryAxisOnEitherSide()
    {
        var stage = Column.FromSeries(_stages);
        var across = Prepare(Panel.Create(Mark.Points(stage, Column.Copy([1, 2, 3]))).WithX(Axis.Category().WithTitle("Stage")));
        var up = Prepare(Panel.Create(Mark.Points(Column.Copy([1, 2, 3]), stage)).WithY(Axis.Category()));

        Assert.Equal((ScaleKind.Category, "Stage"), (across.X.Kind, across.X.Title));
        Assert.Equal((ScaleKind.Linear, ScaleKind.Category), (up.X.Kind, up.Y.Kind));
        Assert.Equal(("-1/2", "5/2"), Ends(across.X));
        Assert.Equal(Ends(across.X), Ends(up.Y));

        static (string, string) Ends(PreparedScale scale)
        {
            var two = ExactNumber.FromInteger(2);
            return ($"{(scale.Domain!.Start * two)}/2", $"{(scale.Domain.End * two)}/2");
        }
    }

    [Fact]
    public void ALayerThatNeedsAnotherAxisIsReportedOnce()
    {
        AssertFault(
            Plot.Bars([1, 2], [1, 2]).WithX(Axis.Linear()),
            PlotDiagnosticCode.AxisTypeMismatch, "x", null, "The x axis of panel 'panel-1' is linear, but the bars of layer 'layer-1' stand on categories.");
        AssertFault(
            Plot.Bars(["a"], [1]).WithY(Axis.Category()),
            PlotDiagnosticCode.AxisTypeMismatch, "y", null, "The y axis of panel 'panel-1' has categories, but layer 'layer-1' needs a linear axis for its y channel.");
        AssertFault(Plot.Bars(["a"], ["tall"]), PlotDiagnosticCode.AxisTypeMismatch, "y", null, "The y axis of panel 'panel-1' is not set, so it is linear");
        var one = Column.Copy([1]);
        AssertFault(
            Panel.Create(Mark.Rectangles(one, one, one, one)).WithX(Axis.Category()),
            PlotDiagnosticCode.AxisTypeMismatch, "x", null, "The x axis of panel 'panel-1' has categories, but layer 'layer-1' needs a linear axis");
        AssertFault(
            Panel.Create(Mark.RuleX(1)).WithX(Axis.Category()),
            PlotDiagnosticCode.AxisTypeMismatch, "x", null, "The x axis of panel 'panel-1' has categories");
    }

    [Fact]
    public void NoCategoriesGiveNoLimits()
    {
        var panel = Prepare(Panel.Create(Mark.Counts(Column.Copy(Array.Empty<string>()))));
        Assert.Null(panel.X.Domain);
        Assert.Null(panel.Y.Domain);
        Assert.Null(Prepare(Panel.Create().WithX(Axis.Category())).X.Categories);

        // Declared categories stay, with a count of zero.
        var declared = Prepare(Plot.Counts(new Series<int>([]).WithCategories(CategorySet.CreateOrdered(2, 1))));
        Assert.Equal(["2", "1"], declared.X.Categories!.Texts);
        Assert.Equal([0, 0], declared.Layers[0].Table!.Values<int>("count"));
        Assert.Equal(("0", "1"), ($"{declared.Y.Domain!.Start}", $"{declared.Y.Domain.End}"));
    }

    [Fact]
    public void RectanglesNeedTheirSidesInOrder()
    {
        var low = Column.Copy([1.0, 5, double.NaN]);
        var high = Column.Copy([2.0, 4, 0]);
        var level = Column.Copy([3, 3, 3]);

        AssertFault(
            Panel.Create(Mark.Rectangles(low, high, level, level)),
            PlotDiagnosticCode.InvalidData, "x", 1, "Layer 'layer-1' has a left above its right in row 1. Swap the two.");
        AssertFault(
            Panel.Create(Mark.Rectangles(level, level, low, high)),
            PlotDiagnosticCode.InvalidData, "y", 1, "Layer 'layer-1' has a bottom above its top in row 1. Swap the two.");

        // They do not stand on zero.
        var panel = Prepare(Panel.Create(Mark.Rectangles(Column.Copy([5]), Column.Copy([6]), Column.Copy([7m]), Column.Copy([9m]))));
        Assert.Equal(("5", "6", "7", "9"), ($"{panel.X.Domain!.Start}", $"{panel.X.Domain.End}", $"{panel.Y.Domain!.Start}", $"{panel.Y.Domain.End}"));
    }

    [Fact]
    public void ARuleWidensTheLimits()
    {
        var panel = Prepare(Plot.Points([5, 6], [5, 6]).Add(Mark.RuleY(0.0)).Add(Mark.RuleX(10m)));

        Assert.Equal(("5", "10", "0", "6"), ($"{panel.X.Domain!.Start}", $"{panel.X.Domain.End}", $"{panel.Y.Domain!.Start}", $"{panel.Y.Domain.End}"));
        Assert.Throws<ArgumentException>("value", () => Mark.RuleX(double.NaN));
        Assert.Throws<ArgumentException>("value", () => Mark.RuleY(double.NegativeInfinity));
        Assert.Throws<ArgumentException>("value", () => Mark.RuleY(NaInt<int>.Na));
        AssertFault(Panel.Create(Mark.RuleX('a')), PlotDiagnosticCode.AxisTypeMismatch, "x", null, "The x axis of panel 'panel-1' is not set");
    }

    [Fact]
    public void FactoriesCheckTheirColumns()
    {
        var (one, two) = (Column.Copy([1]), Column.Copy([1, 2]));

        Assert.Throws<ArgumentException>("heights", () => Mark.Bars(one, two));
        Assert.Throws<ArgumentNullException>("categories", () => Mark.Bars((Column<int>)null!, two));
        Assert.Throws<ArgumentNullException>("heights", () => Plot.Bars(["a"], (int[])null!));
        Assert.Throws<ArgumentException>("right", () => Mark.Rectangles(one, two, one, one));
        Assert.Throws<ArgumentException>("bottom", () => Mark.Rectangles(one, one, two, one));
        Assert.Throws<ArgumentException>("top", () => Mark.Rectangles(one, one, one, two));
        Assert.Throws<ArgumentNullException>("values", () => Mark.Counts<int>(null!));
        Assert.Throws<ArgumentNullException>("values", () => Plot.Counts<int>(null!));
    }

    [Fact]
    public void ShortCallsEqualTheirExplicitComposition()
    {
        Assert.Equal(Panel.Create(Mark.Counts(Column.FromSeries(_stages))), Plot.Counts(_stages));
        Assert.Equal(Panel.Create(Mark.Bars(Column.Copy(["a"]), Column.Copy([1]))), Plot.Bars(["a"], [1]));
        Layer[] layers =
        [
            Mark.RuleX(1), Mark.RuleY(1), Mark.RuleX(1.0), Mark.RuleX(2), Mark.Counts(Column.Copy([1])),
            Mark.Bars(Column.Copy([1]), Column.Copy([1])), Mark.Points(Column.Copy([1]), Column.Copy([1])),
        ];
        Assert.Equal(layers.Length, layers.Distinct().Count());
        Assert.Equal(Mark.RuleX(1), Mark.RuleX(1));
        Assert.NotEqual(Axis.Category(), Axis.Linear());
        Assert.Equal(Axis.Category().WithTitle("Stage"), Axis.Category().WithTitle("Stage"));
    }

    private static PreparedPanel Prepare(Panel panel)
    {
        return Figure.Single(panel).Prepare().Panels[0];
    }

    private static void AssertFault(Panel panel, PlotDiagnosticCode code, string channel, int? row, string message)
    {
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
        var fault = Assert.Single(faults);
        Assert.StartsWith(message, fault.Message, StringComparison.Ordinal);
        Assert.Equal((code, channel, row), (fault.Code, fault.Channel, fault.Row));
    }

    private sealed record Named(int Id)
    {
        public override string ToString()
        {
            return string.Create(CultureInfo.InvariantCulture, $"same");
        }
    }
}
