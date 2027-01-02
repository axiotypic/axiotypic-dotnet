// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Checks what a report says from its content, so that a change of layout cannot hide a lost number or caution.</summary>
public sealed class BacktestContentTests
{
    private const double Missing = double.NaN;

    private static readonly CultureInfo s_german = CultureInfo.GetCultureInfo("de-DE");

    // The only error is 5.5 - 4.
    private static readonly BacktestReport s_halves = Backtest.Run(
        Forecasters.LastValue(), Series.Create([1.0, 2, 4, 5.5]), horizon: 1, origins: 1, season: 1);

    [Fact]
    public void TheTablesHoldTheScoresWorkedByHand()
    {
        // BacktestWorkedExampleTests shows the working. The errors are 38/6, 34/6 and 25/6 for single periods, and 20/3,
        // 8/3 and 5 for the total.
        var content = Budget([10, 12, 11, 15, 12, 16, 8, 30], origins: 3).ToContent(ContentOptions.Default);

        var tables = content.Blocks.OfType<TableBlock>().ToArray();
        Assert.Equal(3, tables.Length);
        AssertTable(
            tables[0],
            CellAlignment.Start,
            ["Single periods", "Error", "Scaled error", "Held by 90% range"],
            ["Budget", "6.333", "2.405", "-"],
            ["Last value", "5.667", "2.129", "67%"],
            ["Last season (2)", "4.167", "1.548", "67%"]);
        AssertTable(
            tables[1],
            CellAlignment.Start,
            ["Total of 2", "Error", "Scaled error", "Held by 90% range"],
            ["Budget", "6.667", "2.667", "-"],
            ["Last value", "2.667", "1", "100%"],
            ["Last season (2)", "5", "1.876", "67%"]);
        AssertTable(
            tables[2],
            CellAlignment.End,
            ["Error by periods ahead", "Budget", "Last value", "Last season (2)", "Held by 90% range (Budget)"],
            ["1", "5", "5", "2", "-"],
            ["2", "7.667", "6.333", "6.333", "-"]);
        Assert.Equal(
            ["Test on past data: 3 starting points, 2 periods ahead, season of 2.", "Comparing the errors in the first two tables:"],
            content.Blocks.OfType<ParagraphBlock>().Select(p => Text(Assert.Single(p.Lines))));
        Assert.Equal(
            [
                "For single periods, Budget did not beat Last value or Last season (2).",
                "For the total, Budget did not beat Last value or Last season (2).",
            ],
            Assert.Single(content.Blocks.OfType<ListBlock>()).Items.Select(Text));
        AssertCautions(content, separateOrigins: "At most 2 of the starting points forecast separate periods.");
        Assert.Equal(7, content.Blocks.Length);
    }

    [Fact]
    public void AMissingOutcomeIsAWarning() => AssertCautions(
        Backtest.Run(Forecasters.LastValue(), Series.Create([1, 2, 4, 3, 5, 7, Missing, 9]), 2, 3, season: 1)
            .ToContent(ContentOptions.Default),
        separateOrigins: "At most 2 of the starting points forecast separate periods.",
        "Not scored, because an outcome is missing: 2 of 6 single periods and 2 of 3 totals.");

    [Fact]
    public void AScaledErrorThatLeavesOutForecastsIsAWarning() => AssertCautions(
        // At the first starting point every value is 5, so there is no change to divide by.
        Backtest.Run(Forecasters.LastValue(), Series.Create([5.0, 5, 5, 5, 9, 12]), 1, 2, season: 1)
            .ToContent(ContentOptions.Default),
        separateOrigins: "At most 2 of the starting points forecast separate periods.",
        "The scaled error leaves out 1 of 2 forecasts, because the mean change in their history is zero or could not be "
            + "calculated.");

    [Fact]
    public void AShareThatLeavesOutForecastsIsAWarning()
    {
        // Only the first of the two periods has a range.
        var mixed = new FunctionForecaster("Mixed", (_, _) => new Forecast(
            [ForecastValue.FromStudentT(5, 1, 5), ForecastValue.FromPoint(5)], ForecastValue.FromPoint(10)));
        // The first total and the upper ends of both simple ranges overflow. The second total fits.
        var zero = new FunctionForecaster("Zero", (_, horizon) => new Forecast(
            Enumerable.Repeat(ForecastValue.FromPoint(0), horizon), ForecastValue.FromStudentT(0, 1, 5)));

        AssertCautions(
            Backtest.Run(mixed, Series.Create([1.0, 2, 4, 5, 9]), 2, 1, season: 1).ToContent(ContentOptions.Default),
            separateOrigins: "At most 1 of the starting points forecasts separate periods.",
            "The share held for Mixed uses 1 of 2 single periods, because the others have no range or are too large to compare.");
        AssertCautions(
            Backtest.Run(zero, Series.Create([1e308, 0, 6e307, 1.3e308, 0]), 2, 2, season: 1).ToContent(ContentOptions.Default),
            separateOrigins: "At most 1 of the starting points forecasts separate periods.",
            "The share held for Last value uses 1 of 2 totals, because the others have no range or are too large to compare.",
            "The share held for Last season (1) uses 1 of 2 totals, because the others have no range or are too large to compare.");
    }

    [Fact]
    public void TheLimitsForOtherTablesDoNotShortenTheReport()
    {
        double[] values = [.. Enumerable.Range(0, 60).Select(i => 12_345.678 * (i * i % 11))];
        var report = Backtest.Run(Forecasters.LastValue(), Series.Create(values), horizon: 30, origins: 2, season: 1);

        var content = report.ToContent(new ContentOptions { MaxRows = 1, MaxDigits = 1 });

        Assert.Equal(30, content.Blocks.OfType<TableBlock>().Last().Rows.Length);
        Assert.All(content.Blocks.OfType<TableBlock>(), table => Assert.Null(table.OmittedRows ?? (object?)table.RoundedDigits));
        Assert.Equal(report.ToString(CultureInfo.InvariantCulture), TextContentWriter.Render(content));
    }

    [Fact]
    public void TheTextUsesTheCultureOnlyWhenItIsAskedTo()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = s_german;

#pragma warning disable CA1305 // This checks the overload without a culture.
            Assert.Equal("1.5", ErrorIn(s_halves.ToString()));
#pragma warning restore CA1305
            Assert.Equal("1,5", ErrorIn(s_halves.ToString(null)));
            Assert.Equal("1,5", ErrorIn(s_halves.ToString(s_german)));
            Assert.Equal("1.5", ErrorIn(s_halves.ToString(CultureInfo.InvariantCulture)));
            // This one has formats for dates and none for numbers.
            Assert.Equal("1.5", ErrorIn(s_halves.ToString(DateTimeFormatInfo.InvariantInfo)));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void ANumberFormatIsUsedInTheTablesAndTheSentences()
    {
        var format = new NumberFormatInfo { NumberDecimalSeparator = "_", NumberGroupSeparator = "'" };
        var report = Backtest.Run(
            Forecasters.LastValue(), Series.Create([0, 1, 2, 1_234_569]), 1, 1, season: 1, level: 0.995);

        var text = report.ToString(format);

        Assert.Contains("Held by 99_5% range", text, StringComparison.Ordinal);
        Assert.Equal("1'234'567", ErrorIn(text));
        Assert.Equal("1_5", ErrorIn(s_halves.ToString(format)));
    }

    [Theory]
    [InlineData(0.07, "7%")] // A hundred times this level is 7.000000000000001.
    [InlineData(0.99999, "99.999%")]
    [InlineData(0.00001, "0.001%")]
    [InlineData(1e-14, "1E-12%")]
    [InlineData(1.4e-12, "1.4E-10%")]
    [InlineData(0.9999999999999999, "99.99999999999999%")]
    public void AHeadingDoesNotRoundTheLevelToNoneOrAll(double level, string expected)
    {
        var report = Backtest.Run(
            Forecasters.LastValue(), Series.Create([1.0, 2, 4, 5.5]), horizon: 1, origins: 1, season: 1, level);

        var headings = report.ToContent(new ContentOptions { MaxDigits = 1 }).Blocks.OfType<TableBlock>()
            .Select(table => Text(table.Columns[^1].Text));

        var heading = $"Held by {expected} range";
        Assert.Equal([heading, heading, $"{heading} (Last value)"], headings);
    }

    [Fact]
    public void ANameWithALineBreakStaysOnOneLine()
    {
        var method = new FunctionForecaster(
            "Two\nlines", (_, horizon) => FunctionForecaster.Points(Enumerable.Repeat(0.0, horizon)));

        var text = Backtest.Run(method, Series.Create([1.0, 2, 4, 5.5]), 1, 1, season: 1)
            .ToString(CultureInfo.InvariantCulture);

        Assert.Contains("\nTwo\\nlines  ", text, StringComparison.Ordinal);
        Assert.Contains("For the total, Two\\nlines did not beat", text, StringComparison.Ordinal);
    }

    [Fact]
    public void OptionsAreNeeded() => Assert.Throws<ArgumentNullException>("options", () => s_halves.ToContent(null!));

    private static BacktestReport Budget(double[] values, int origins) => Backtest.Run(
        new FunctionForecaster("Budget", (_, horizon) => FunctionForecaster.Points(Enumerable.Repeat(17.0, horizon))),
        Series.Create(values),
        horizon: 2,
        origins,
        season: 2);

    private static string Text(RichText text) => string.Concat(text.Runs.Select(run => run.Text));

    /// <summary>Finds the error of the method, which is the second cell of the first row.</summary>
    private static string ErrorIn(string text) =>
        text.Split('\n')[4].Split("  ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[1];

    private static void AssertTable(TableBlock table, CellAlignment first, string[] headings, params string[][] rows)
    {
        Assert.Equal(headings, table.Columns.Select(column => Text(column.Text)));
        Assert.Equal(first, table.Columns[0].Alignment);
        Assert.All(table.Columns.Skip(1), column => Assert.Equal(CellAlignment.End, column.Alignment));
        Assert.Equal(rows, table.Rows.Select(row => row.Select(Text).ToArray()));
    }

    /// <summary>Checks every callout: the warnings, and then the note that each report ends with.</summary>
    private static void AssertCautions(RichContent content, string separateOrigins, params string[] warnings)
    {
        const string chance =
            " Chance can decide a small difference, so this does not show which method will do better next time.";
        Assert.Equal(
            [.. warnings.Select(text => (CalloutKind.Warning, text)), (CalloutKind.Note, separateOrigins + chance)],
            content.Blocks.OfType<CalloutBlock>().Select(callout => (callout.Kind, Text(callout.Text))));
        Assert.IsType<CalloutBlock>(content.Blocks[^1]);
    }
}
