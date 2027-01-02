// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Forecasting;

public sealed class ForecastContentTests
{
    [Fact]
    public void TheLimitsAreThoseOfEachPeriodAndOfTheTotalItself()
    {
        var method = Forecasters.LocalLevel(levelVariance: 0.5, measurementVariance: 1, initialLevel: 10, initialVariance: 1);
        var forecast = method.Fit([10, 12, 11, 13]).Forecast(3);
        var table = Table(forecast);

        Assert.Equal(["Period", "Forecast", "Lower", "Upper"], table.Columns.Select(column => Text(column.Text)));
        Assert.Equal(["1", "2", "3", "Total"], table.Rows.Select(row => Text(row[0])));
        Assert.Equal(6, table.RoundedDigits);
        Assert.Null(table.OmittedRows);
        Assert.Equal(
            [
                "Lower and Upper are the limits of a 90% prediction interval.",
                "Adding the period limits can give the wrong interval for the total.",
            ],
            table.Notes.Select(Text));
        foreach (var (row, value) in table.Rows.Zip(forecast.Periods.Append(forecast.Total)))
        {
            var (lower, upper) = value.GetInterval(0.90);
            Assert.Equal([Number(value.Point), Number(lower), Number(upper)], row.Skip(1).Select(Text));
        }

        static string Number(double value) => value.ToString("G6", CultureInfo.InvariantCulture);
    }

    [Fact]
    public void PointForecastsNeedNoColumnsForLimits()
    {
        var forecast = new Forecast([ForecastValue.FromPoint(1), ForecastValue.FromPoint(2)], ForecastValue.FromPoint(3));
        var table = Table(forecast);

        Assert.Equal(["Period", "Forecast"], table.Columns.Select(column => Text(column.Text)));
        Assert.Equal(["1", "1", "2", "2", "Total", "3"], table.Rows.SelectMany(row => row.Select(Text)));
        Assert.Equal("No prediction intervals are available for the forecasts shown.", Text(Assert.Single(table.Notes)));
    }

    [Fact]
    public void OnlyThePointForecastsHaveBlankLimits()
    {
        var forecast = new Forecast(
            [ForecastValue.FromStudentT(2, 0, 1), ForecastValue.FromStudentT(3, 1e308, 1)],
            ForecastValue.FromPoint(5));
        var table = Table(forecast);

        Assert.Equal(["1", "2", "2", "2"], table.Rows[0].Select(Text));
        Assert.Equal(["2", "3", "-Infinity", "Infinity"], table.Rows[1].Select(Text));
        Assert.Equal(["Total", "5", "", ""], table.Rows[2].Select(Text));
        Assert.Contains("Blank limits mean that no interval is available for that forecast.", table.Notes.Select(Text));
    }

    [Fact]
    public void EvenTheSmallestLimitKeepsTheTotalAndItsInterval()
    {
        var periods = Enumerable.Range(1, 25).Select(i => ForecastValue.FromPoint(i));
        var forecast = new Forecast(periods, ForecastValue.FromStudentT(325, 0, 10));
        var table = Table(forecast, new ContentOptions { MaxRows = 1 });

        Assert.Equal(new OmittedRows(1, 24), table.OmittedRows);
        Assert.Equal(["1", "1", "", ""], table.Rows[0].Select(Text));
        Assert.Equal(["Total", "325", "325", "325"], table.Rows[1].Select(Text));
        Assert.Equal(2, table.Rows.Length);
        Assert.Equal(26, Table(forecast, new ContentOptions { MaxRows = null }).Rows.Length);
    }

    [Fact]
    public void TheWriterSkipsOmittedIntervalsAndReportsFailuresWithoutTheMessage()
    {
        var failed = new FailedInterval();
        var forecast = new Forecast([ForecastValue.FromPoint(1), failed, ForecastValue.FromPoint(3)], ForecastValue.FromPoint(6));
        var table = Table(forecast, new ContentOptions { MaxRows = 2 });

        Assert.Equal(new OmittedRows(1, 1), table.OmittedRows);
        Assert.Equal(["1", "3", "Total"], table.Rows.Select(row => Text(row[0])));
        Assert.Equal(0, failed.Calls);

        var text = forecast.ToString();
        Assert.Equal(1, failed.Calls);
        Assert.Contains("Could not calculate the 90% prediction interval for 1 of 4 rows shown.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Private data", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTextUsesTheInvariantCultureAndTheTableCanUseAnother()
    {
        var forecast = new Forecast([ForecastValue.FromPoint(1.5)], ForecastValue.FromPoint(1.5));
        var previous = CultureInfo.CurrentCulture;
        try
        {
            var german = CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentCulture = german;

            Assert.Contains("1.5", forecast.ToString(), StringComparison.Ordinal);
            Assert.Contains("1,5", TextContentWriter.Render(forecast, new ContentOptions { FormatProvider = german }),
                StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static TableBlock Table(Forecast forecast, ContentOptions? options = null) =>
        Assert.IsType<TableBlock>(Assert.Single(forecast.ToContent(options ?? ContentOptions.Default).Blocks));

    private static string Text(RichText text) => string.Concat(text.Runs.Select(run => run.Text));

    private sealed class FailedInterval() : ForecastValue(2)
    {
        internal int Calls { get; private set; }

        protected override (double Lower, double Upper) GetIntervalCore(double level)
        {
            Calls++;
            throw new InvalidOperationException("Private data");
        }
    }
}
