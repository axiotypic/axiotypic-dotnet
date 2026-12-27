// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed class SummaryTableTests
{
    [Fact]
    public void WeightsDetermineMomentsAndBothIntervals()
    {
        // The positive draws have the same masses as the four values 0, 0, 2, 4.
        var variable = new VariableDraws(1, 4, "x", 1, null, null, derived: false);
        variable.MarkExcluded(0, 0);
        variable.Store(0, 1, [4], ParameterTransform.Identity);
        variable.Store(0, 2, [0], ParameterTransform.Identity);
        variable.Store(0, 3, [2], ParameterTransform.Identity);
        var weighted = variable.WithEstimation([0, 0.25, 0.5, 0.25], RowOrder.Steps);

        var central = weighted.Summaries(0.5);
        var row = Assert.Single(central);
        Assert.Equal(1.5, row.Mean);
        Assert.Equal(Math.Sqrt(2.75), row.StandardDeviation, 14);
        Assert.Equal((0.0, 2.0), (row.Lower, row.Upper));
        Assert.True(double.IsNaN(row.RankNormalizedRHat));
        Assert.True(double.IsNaN(row.BulkEffectiveSampleSize));
        Assert.True(double.IsNaN(row.TailEffectiveSampleSize));
        Assert.Contains("- means unavailable", central.ToString(), StringComparison.Ordinal);
        var columns = central.ToString().Split('\n')[2].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["-", "-", "-"], columns[^3..]);

        var shortest = weighted.Summaries(new SummaryOptions(0.5, SummaryInterval.Shortest));
        Assert.Equal(row with { Upper = 0 }, Assert.Single(shortest));
        Assert.StartsWith("50% shortest interval", shortest.ToString(), StringComparison.Ordinal);
        Assert.Contains("lower  upper", shortest.ToString(), StringComparison.Ordinal);
        Assert.Equal(row, Assert.Single(weighted.Summaries(0.5)));
    }

    [Fact]
    public void SelectionKeepsOrderAndRepetitionsAcrossFits()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1), new Dimension("site", ["A", "B"]));
        var first = model.SamplePrior(24, 1, TestContext.Current.CancellationToken);
        var second = model.SamplePrior(9, 2, TestContext.Current.CancellationToken);
        var quantities = new[] { first.Quantities[1], second.Quantities[0], first.Quantities[1] };
        var table = quantities.Summary(new SummaryOptions(0.8));
        Assert.Equal(quantities.Select(q => q.Variable.Summary(q.Element, 0.8)), table);
        Assert.Equal(0.8, table.Options.Level);
        Assert.Equal(SummaryInterval.Central, table.Options.Interval);
        Assert.Contains("80% central interval", table.ToString(), StringComparison.Ordinal);
        var empty = Array.Empty<ElementDraws>().Summary();
        Assert.Empty(empty);
        Assert.Equal(0, empty.ToDataFrame().RowCount);
        Assert.StartsWith("90% central interval", empty.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(12345.67, 1000, "1.2E+04")]
    [InlineData(0.000000123456, 0.000000001, "1.23E-07")]
    [InlineData(1.25, 0, "1.25")]
    [InlineData(-1.25, double.NaN, "-1.25")]
    public void TheMeanStaysReadableAtDifferentScales(double mean, double error, string expected)
    {
        var row = new ElementSummary("x", mean, error, mean, mean, 1, double.NaN);
        var table = new SummaryTable([row], new SummaryOptions(Math.BitDecrement(1)));
        var lines = table.ToString().Split('\n');
        Assert.DoesNotContain("100% central interval", lines[0], StringComparison.Ordinal);
        Assert.Equal(expected, lines[2].Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]);
    }

    [Fact]
    public void AFrameIsAnIndependentCopyOfAllTheUnroundedNumbers()
    {
        var row = new ElementSummary("x", Math.PI, 1.2, -9, 10, 40.2, 1.01)
        {
            RankNormalizedRHat = 1.001,
            BulkEffectiveSampleSize = 34.5,
        };
        var table = new SummaryTable([row], new SummaryOptions());
        var frame = table.ToDataFrame();
        Assert.Equal(["name", "mean", "standardDeviation", "lower", "upper", "monteCarloStandardError",
            "effectiveSampleSize", "rHat", "bulkEffectiveSampleSize", "tailEffectiveSampleSize", "rankNormalizedRHat"],
            frame.Select(column => column.Name));
        Assert.Equal("x", ((Series<string>)frame[0])[0]);
        Assert.Equal([Math.PI, 1.2, -9, 10, 1.2 / Math.Sqrt(40.2), 40.2, 1.01, 34.5, double.NaN, 1.001],
            frame.Skip(1).Cast<Series<double>>().Select(column => column[0]));
        ((Series<double>)frame["mean"]!)[0] = 0;
        Assert.Equal(Math.PI, table[0].Mean);
    }

    [Fact]
    public void TheErrorSetsThePrecisionOfTheMeanInEveryCulture()
    {
        var first = new ElementSummary("a", -4.4321, 3, -10, 1, 3600, 1);
        var second = first with { Name = "b\nc", StandardDeviation = 0.3 };
        var table = new SummaryTable([first, second], new SummaryOptions());
        var saved = CultureInfo.CurrentCulture;
        try
        {
            var invariant = table.ToString();
            CultureInfo.CurrentCulture = new CultureInfo("")
            {
                NumberFormat = new NumberFormatInfo { NumberDecimalSeparator = ",", NegativeSign = "minus " },
            };
            Assert.Equal(invariant, table.ToString());
            var lines = invariant.Split('\n');
            Assert.Equal(4, lines.Length);
            Assert.StartsWith("90% central interval", lines[0], StringComparison.Ordinal);
            Assert.Contains("5%", lines[1], StringComparison.Ordinal);
            Assert.Contains("95%", lines[1], StringComparison.Ordinal);
            Assert.Equal("-4.43", lines[2].Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]);
            Assert.Equal("-4.432", lines[3].Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]);
            Assert.StartsWith(@"b\u000Ac", lines[3], StringComparison.Ordinal);
            Assert.Equal(lines[1].Length, lines[2].Length);
            Assert.Equal(lines[2].Length, lines[3].Length);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void InvalidIntervalsAndMissingQuantitiesAreRefusedEvenForEmptySelections()
    {
        foreach (var level in new[] { 0, 1, -0.1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => Array.Empty<ElementDraws>().Summary(level));
        }

        Assert.Throws<ArgumentOutOfRangeException>("interval", () => new SummaryOptions(interval: (SummaryInterval)42));
        Assert.Throws<ArgumentNullException>("options", () => Array.Empty<ElementDraws>().Summary(null!));
        Assert.Throws<ArgumentNullException>("quantities", () => SummaryExtensions.Summary(null!));
        Assert.Throws<ArgumentException>("quantities", () => new ElementDraws[] { null! }.Summary());
    }
}
