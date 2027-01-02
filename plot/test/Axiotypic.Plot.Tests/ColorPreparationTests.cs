// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot.Tests;

public class ColorPreparationTests
{
    private static readonly ColorMiddle _zero = ColorMiddle.Create(0);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PanelsThatShareARangeGiveOneNumberOneColor(bool exchanged)
    {
        var (first, second) = (new Colors(), new Colors());
        var wide = first.Add(Column.Copy([-10, 0, 10]));
        var narrow = second.Add(Column.Copy([0, 10]));
        ColorPreparation.Share(exchanged ? [second.Preparation, first.Preparation] : [first.Preparation, second.Preparation]);

        Assert.Equal(["af8d44", "4f5d5e", "00294c"], first.Paint(wide));
        Assert.Equal(["4f5d5e", "00294c"], second.Paint(narrow));
        Assert.Equal("-10 to 10", second.Scale!.Limits.Describe());
    }

    [Fact]
    public void WithoutSharingTheSecondZeroHasTheLowestColor()
    {
        // This shows that the test above can fail. With a middle of zero both panels would reach 10, and share by accident.
        var second = new Colors();
        Assert.Equal(["af8d44", "00294c"], second.Paint(second.Add(Column.Copy([0, 10]))));

        var centered = new Colors(middle: _zero);
        Assert.Equal(["919191", "602900"], centered.Paint(centered.Add(Column.Copy([0, 10]))));
    }

    [Fact]
    public void BothSidesOfTheMiddleChangeColorAtTheSameRate()
    {
        var colors = new Colors(middle: _zero);
        var values = colors.Add(Column.Copy([-5, 0, 5, 10]));

        Assert.Equal([64, 128, 192, 256], colors.Levels(values));
        Assert.Equal(["1966a8", "919191", "9e4c10", "602900"], colors.Paint(values));
        Assert.Equal("-5 to 10", colors.Scale!.Limits.Describe());
        Assert.Equal((64, 256), (colors.Scale.LowestLevel, colors.Scale.HighestLevel));
    }

    [Fact]
    public void OppositeValuesAreEquallyFarFromTheMiddleEvenWhenTheyRound()
    {
        // 3 of 256 is 1.5 levels.
        var colors = new Colors(middle: _zero);

        Assert.Equal([0, 126, 128, 130, 256], colors.Levels(colors.Add(Column.Copy([-256, -3, 0, 3, 256]))));
    }

    [Theory]
    [InlineData(17.9, 25.6)]
    [InlineData(0.1, 0.3)]
    [InlineData(1, 768)]
    public void OppositeDoublesRoundToLevelsAtTheSameDistance(double inner, double outer)
    {
        var colors = new Colors(middle: _zero);
        var levels = colors.Levels(colors.Add(Column.Copy([-outer, -inner, 0, inner, outer])));

        Assert.Equal([0, 128, 256], [levels[0], levels[2], levels[4]]);
        Assert.Equal(256, levels[1] + levels[3]);

        // The level of a short side's limit follows the same rule.
        var below = new Colors(Domain.Create(new Range<double>(-inner, outer), "limits"), _zero);
        var above = new Colors(Domain.Create(new Range<double>(-outer, inner), "limits"), _zero);
        Assert.Equal((levels[1], levels[3]), (below.Scale!.LowestLevel, above.Scale!.HighestLevel));
    }

    [Fact]
    public void EveryLevelIsTheExactShareRoundedAwayFromTheMiddle()
    {
        // The middle and the values have no short binary form, and the steps include exact halves of a level.
        var colors = new Colors(middle: ColorMiddle.Create(0.1m));
        decimal[] values = [.. Enumerable.Range(-256, 513).Select(half => 0.1m + (half * 0.7m))];
        var levels = colors.Levels(colors.Add(Column.Copy(values)));

        // Each value is a whole number of half levels from the middle, and a half goes away from it.
        Assert.Equal(
            Enumerable.Range(-256, 513).Select(half => (int?)(128 + (Math.Sign(half) * ((Math.Abs(half) + 1) / 2)))), levels);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(null)]
    public void PanelsThatShareARangeNeedTheSameMiddle(int? other)
    {
        var first = new Colors(middle: _zero, panel: "left");
        var second = new Colors(middle: other is { } value ? ColorMiddle.Create(value) : null, panel: "right");
        first.Add(Column.Copy([-10, 0, 5, 10]));
        second.Add(Column.Copy([-10, 0, 5, 10]));

        ColorPreparation.Share([first.Preparation, second.Preparation]);

        Assert.Empty(first.Faults);
        var problem = Assert.Single(second.Faults);
        Assert.Equal((PlotDiagnosticCode.InvalidData, "right", "color"), (problem.Code, problem.Panel, problem.Channel));
        Assert.Equal("Panels 'left' and 'right' need the same middle value to share the color scale.", problem.Message);
    }

    [Theory]
    [InlineData(500, 501, 1)]
    [InlineData(-5, -1, 1)]
    [InlineData(0, 10, 0)]
    [InlineData(-10, 0, 0)]
    public void FixedLimitsMustNotLeaveOutTheMiddle(int start, int end, int problems)
    {
        var colors = new Colors(Domain.Create(new Range<int>(start, end), "limits"), _zero);

        Assert.Equal(problems, colors.Faults.Count);
        Assert.All(colors.Faults, problem =>
        {
            Assert.Equal((PlotDiagnosticCode.InvalidData, "panel", "color"), (problem.Code, problem.Panel, problem.Channel));
            Assert.Equal($"The limits {start} to {end} of the color scale of panel 'panel' leave out its middle value 0.", problem.Message);
        });
    }

    [Fact]
    public void APanelReportsInheritedLimitsThatLeaveOutItsMiddle()
    {
        var first = new Colors(Domain.Create(new Range<int>(500, 501), "limits"), _zero, "left");
        var second = new Colors(middle: _zero, panel: "right");

        ColorPreparation.Share([first.Preparation, second.Preparation]);

        Assert.Equal(
            "The limits 500 to 501 of the color scale of panel 'right' leave out its middle value 0.",
            Assert.Single(second.Faults).Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoMiddlesGiveOneReportEvenWhenTheLimitsLeaveOneOut(bool exchanged)
    {
        var limited = new Colors(Domain.Create(new Range<int>(500, 501), "limits"), panel: "limited");
        var centered = new Colors(middle: _zero, panel: "centered");

        ColorPreparation.Share(exchanged
            ? [centered.Preparation, limited.Preparation]
            : [limited.Preparation, centered.Preparation]);

        Assert.Contains("the same middle value", Assert.Single([.. limited.Faults, .. centered.Faults]).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PanelsThatShareARangeNeedOneTitle()
    {
        var first = new Colors(panel: "left", title: "Residual, mm");
        var second = new Colors(panel: "right", title: "Pressure, kPa");
        ColorPreparation.Share([first.Preparation, second.Preparation]);

        Assert.Empty(first.Faults);
        var problem = Assert.Single(second.Faults);
        Assert.Equal((PlotDiagnosticCode.InvalidData, "right", "color"), (problem.Code, problem.Panel, problem.Channel));
        Assert.Equal("Panels 'left' and 'right' need the same title to share the color scale.", problem.Message);
    }

    [Theory]
    [InlineData(null, "Residual", null, "dose", "Residual")]
    [InlineData("Residual", null, "dose", null, "Residual")]
    [InlineData("Residual", "Residual", "dose", "speed", "Residual")]
    [InlineData(null, null, "dose", "dose", "dose")]
    [InlineData(null, null, null, "dose", "dose")]
    [InlineData(null, null, "dose", "speed", null)]
    [InlineData(null, null, null, null, null)]
    public void PanelsThatShareARangeHaveTheSameTitle(
        string? firstTitle, string? secondTitle, string? firstName, string? secondName, string? expected)
    {
        var first = new Colors(title: firstTitle);
        var second = new Colors(title: secondTitle);
        first.Add(new Column<int>([1, 2], firstName));
        second.Add(new Column<int>([1, 2], secondName));

        ColorPreparation.Share([first.Preparation, second.Preparation]);

        Assert.Empty(first.Faults);
        Assert.Empty(second.Faults);
        Assert.Equal(expected, first.Scale!.Title);
        Assert.Equal(expected, second.Scale!.Title);
    }

    [Fact]
    public void AMiddleFromADoubleReadsAsItsShortestText()
    {
        var colors = new Colors(middle: ColorMiddle.Create(0.1));
        colors.Add(Column.Copy([0.2, 0.5]));
        Assert.Equal("0.1 to 0.5", colors.Scale!.Limits.Describe());

        var outside = new Colors(Domain.Create(new Range<int>(1, 2), "limits"), ColorMiddle.Create(0.1));
        Assert.EndsWith("leave out its middle value 0.1.", Assert.Single(outside.Faults).Message, StringComparison.Ordinal);

        // The double is a little above the decimal limit, so its shortest text would seem to lie on it.
        var near = new Colors(Domain.Create(new Range<decimal>(0, 0.1m), "limits"), ColorMiddle.Create(0.1));
        Assert.EndsWith(
            "The limits 0 to 0.1 of the color scale of panel 'panel' leave out its middle value "
                + "0.1000000000000000055511151231257827021181583404541015625.",
            Assert.Single(near.Faults).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AReportNeverPutsTheMiddleInsideTheLimitsThatLeaveItOut()
    {
        // The double is a little above the decimal, so the middle lies just below the limits. Both would read 0.1.
        var colors = new Colors(Domain.Create(new Range<double>(0.1, 1), "limits"), ColorMiddle.Create(0.1m));

        Assert.Equal(
            "The limits 0.1000000000000000055511151231257827021181583404541015625 to 1 of the color scale of panel 'panel' "
                + "leave out its middle value 0.1.",
            Assert.Single(colors.Faults).Message);

        // Limits that differ from the middle in their short text keep that text.
        var apart = new Colors(Domain.Create(new Range<double>(0.2, 1), "limits"), ColorMiddle.Create(0.1m));
        Assert.StartsWith("The limits 0.2 to 1 of", Assert.Single(apart.Faults).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALargeIntegerMiddleKeepsAllItsDigits()
    {
        // The nearest double is one less.
        const long middle = (1L << 53) + 1;
        var colors = new Colors(middle: ColorMiddle.Create(middle));
        colors.Add(Column.Copy([middle + 2]));

        Assert.Equal("9007199254740993 to 9007199254740995", colors.Scale!.Limits.Describe());
    }

    [Fact]
    public void APanelWithTwoColumnNamesLeavesTheGroupWithoutATitle()
    {
        var first = new Colors();
        var second = new Colors();
        first.Add(new Column<int>([1, 2], "dose"));
        second.Add(new Column<int>([1, 2], "dose"));
        second.Add(new Column<int>([1, 2], "speed"));

        ColorPreparation.Share([first.Preparation, second.Preparation]);

        Assert.Null(first.Scale!.Title);
        Assert.Null(second.Scale!.Title);
    }

    [Fact]
    public void AConflictNamesTheFirstPanelWithATitle()
    {
        var untitled = new Colors(panel: "first");
        var titled = new Colors(panel: "second", title: "T");
        var other = new Colors(panel: "third", title: "U");

        ColorPreparation.Share([untitled.Preparation, titled.Preparation, other.Preparation]);

        Assert.Empty(untitled.Faults);
        Assert.Empty(titled.Faults);
        Assert.Equal(
            "Panels 'second' and 'third' need the same title to share the color scale.", Assert.Single(other.Faults).Message);
    }

    [Fact]
    public void AMiddleMustBeAFiniteNumber()
    {
        Assert.Throws<ArgumentException>("value", () => ColorMiddle.Create(double.NaN));
        Assert.Throws<ArgumentException>("value", () => ColorMiddle.Create(double.PositiveInfinity));
        Assert.Throws<ArgumentException>("value", () => ColorMiddle.Create("0"));
    }

    [Fact]
    public void ADecimalWithoutAShortFormKeepsItsShare()
    {
        // A third of the way is 85.33 levels. Neither a double nor a count of trillionths holds this decimal.
        var colors = new Colors();

        Assert.Equal([0, 85, 256], colors.Levels(colors.Add(Column.Copy([0m, 1m / 3m, 1m]))));
    }

    [Fact]
    public void AConstantTakesTheMiddleColorUnlessTheScaleHasAnotherMiddle()
    {
        var constant = new Colors();
        Assert.Equal(["4f5d5e", "4f5d5e"], constant.Paint(constant.Add(Column.Copy([7, 7]))));
        Assert.Equal("6 to 8", constant.Scale!.Limits.Describe());

        var centered = new Colors(middle: _zero);
        Assert.Equal([256], centered.Levels(centered.Add(Column.Copy([7]))));
        Assert.Equal("0 to 7", centered.Scale!.Limits.Describe());

        var neutral = new Colors(middle: _zero);
        Assert.Equal(["919191"], neutral.Paint(neutral.Add(Column.Copy([0]))));
        Assert.Equal("-1 to 1", neutral.Scale!.Limits.Describe());
    }

    [Fact]
    public void AMissingValueHasNoColorAndDoesNotCountForTheRange()
    {
        // The caller stored a zero in place of the missing value. It would otherwise take the neutral color.
        var colors = new Colors(middle: _zero);
        var values = colors.Add(Column.Copy([5, 0, 10], [true, false, true]));

        Assert.Equal([192, null, 256], colors.Levels(values));

        var high = new Colors();
        high.Add(Column.Copy([5, 0, 10], [true, false, true]));
        Assert.Equal("5 to 10", high.Scale!.Limits.Describe());
    }

    [Fact]
    public void NoNumbersGiveNoRange()
    {
        var missing = new Colors(middle: _zero);
        var values = missing.Add(Column.Copy([double.NaN, double.NaN]));
        Assert.Null(missing.Scale);
        Assert.False(values.IsPresent(0));

        var empty = new Colors();
        empty.Add(Column.Copy(Array.Empty<int>()));
        Assert.Null(empty.Scale);

        var fixedLimits = new Colors(Domain.Create(new Range<int>(0, 10), "limits"));
        fixedLimits.Add(Column.Copy([double.NaN]));
        Assert.Equal("0 to 10", fixedLimits.Scale!.Limits.Describe());
    }

    [Fact]
    public void AValueOutsideFixedLimitsTakesTheColorOfTheNearerLimit()
    {
        var colors = new Colors(Domain.Create(new Range<int>(0, 10), "limits"));
        var values = colors.Add(Column.Copy([-3.0, 0, 5, 10, 12]));

        Assert.Equal([0, 0, 128, 256, 256], colors.Levels(values));
        Assert.Equal([-1, 0, 0, 0, 1], Enumerable.Range(0, 5).Select(row =>
        {
            colors.Scale!.LevelOf(values, row, out var side);
            return side;
        }));

        // The shorter side ends before the last color, so a value below it stops at the same place.
        var centered = new Colors(Domain.Create(new Range<int>(-5, 10), "limits"), _zero);
        Assert.Equal([64, 64], centered.Levels(centered.Add(Column.Copy([-100, -5]))));
    }

    [Fact]
    public void ARowKeepsItsOwnColorWhenAnEarlierRowHasNoPosition()
    {
        // Row 1 has no x. Row 2 has a position and no color, with a zero stored in its place.
        double[] x = [0, double.NaN, 2, 3];
        ImmutableArray<RowRun> runs = [new(0, 1), new(2, 2)];
        var color = RowValues.Create(Column.Copy([10, 99, 0, 40], [true, true, false, true]));
        var colors = new Colors();

        var values = colors.Preparation.Bind("layer", color, runs);

        // Row 1 is not drawn, so its 99 neither widens the range nor moves to row 2.
        Assert.Equal([0, null, 256], runs.SelectMany(run => Enumerable.Range(run.Start, run.Length))
            .Select(row => colors.Scale!.LevelOf(values, row, out _)));
        Assert.Equal("10 to 40", colors.Scale!.Limits.Describe());

        var rows = new CompleteRows(runs, color.Length);
        var table = new PreparedTable([rows.Keep("x", Column.Copy(x), default), color.Keep("color", rows, default)], rows, default);
        Assert.Equal([0, 2, 3], table.Values<double>("x"));
        Assert.Equal([true, false, true], table.Present("color"));
        Assert.Equal(["10", "NaN", "40"], table.ExactValues("color"));
        Assert.Equal(double.NaN, table.Columns[1].Display(1));
        Assert.Equal([0, 2, 3], table.SourceRows.Select(row => Assert.Single(row)));
        Assert.Equal([1], table.OmittedRows);
    }

    [Fact]
    public void ChangingTheCallersArrayChangesNoColor()
    {
        int[] source = [-10, 0, 10];
        var color = RowValues.Create(Column.Copy(source));
        source[1] = 10;
        var colors = new Colors();

        Assert.Equal([0, 128, 256], colors.Levels(colors.Preparation.Bind("layer", color, [new(0, 3)])));
        Assert.Equal(color, RowValues.Create(Column.Copy([-10, 0, 10])));
        Assert.NotEqual(color, RowValues.Create(Column.Copy(source)));
    }

    [Fact]
    public void EachProblemNamesTheColorChannel()
    {
        var infinite = new Colors();
        infinite.Add(Column.Copy([1, double.PositiveInfinity]));
        AssertProblem(infinite, PlotDiagnosticCode.InvalidData, "layer", 1);

        var text = new Colors();
        text.Add(Column.Copy(["a"]));
        var problem = AssertProblem(text, PlotDiagnosticCode.AxisTypeMismatch, "layer", null);
        Assert.Equal(
            "The color scale of panel 'panel' is linear, but layer 'layer' has String values in its color channel. "
                + "A color scale takes only number types, such as Int32, Double and Decimal.",
            problem.Message);

        var equal = new Colors(Domain.Create(new Range<int>(3, 3), "limits"));
        AssertProblem(equal, PlotDiagnosticCode.InvalidData, null, null);

        static PlotDiagnostic AssertProblem(Colors colors, PlotDiagnosticCode code, string? layer, int? row)
        {
            var problem = Assert.Single(colors.Faults);
            Assert.Equal((code, "panel", layer, "color", row), (problem.Code, problem.Panel, problem.Layer, problem.Channel, problem.Row));
            return problem;
        }
    }

    [Fact]
    public void NeighboringLargeIntegersKeepTheirOwnColors()
    {
        // No double can tell the two apart.
        const long large = 1L << 53;
        var colors = new Colors();

        Assert.Equal([0, 256], colors.Levels(colors.Add(Column.Copy([large, large + 1]))));
    }

    /// <summary>Prepares the colors of one panel whose rows all have a position.</summary>
    private sealed class Colors
    {
        private readonly bool _hasMiddle;

        public Colors(Domain? limits = null, ColorMiddle? middle = null, string panel = "panel", string? title = null)
        {
            _hasMiddle = middle is not null;
            Preparation = new(panel, title, limits, middle, Faults);
            Preparation.CheckLimits();
        }

        public ImmutableArray<PlotDiagnostic>.Builder Faults { get; } = ImmutableArray.CreateBuilder<PlotDiagnostic>();

        public ColorPreparation Preparation { get; }

        public PreparedColorScale? Scale => Preparation.Finish();

        public PreparedColumn Add<T>(Column<T> values)
            where T : notnull => Preparation.Bind("layer", RowValues.Create(values), values.Values.IsEmpty ? [] : [new(0, values.Values.Length)]);

        public int?[] Levels(PreparedColumn values) =>
            [.. Enumerable.Range(0, values.Length).Select(row => Scale!.LevelOf(values, row, out _))];

        public string[] Paint(PreparedColumn values) =>
            [.. Levels(values).Select(level => Hex(ColorLevels.Get(_hasMiddle, PlotTheme.Light)[level!.Value]))];

        private static string Hex(Rgba32 color) => $"{color.R:x2}{color.G:x2}{color.B:x2}";
    }
}
