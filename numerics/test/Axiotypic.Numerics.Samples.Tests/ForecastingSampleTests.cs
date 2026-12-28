// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Samples;

[Trait("Tier", "Functional")]
public sealed class ForecastingSampleTests
{
    [Fact]
    public async Task LastSeasonRepeatsEachMonthAndGivesTheYearItsOwnInterval()
    {
        var lines = await BothLanguagesAsync("SeasonalForecast");

        // The 48 changes from one year to the next give a rounded half-width of 26 per month and 90 per year.
        Assert.Equal([
            "Month Forecast Lower Upper",
            "----- -------- ----- -----",
            "Jan 363 337 389", "Feb 366 340 392", "Mar 431 405 457",
            "Apr 422 396 448", "May 425 399 451", "Jun 400 374 426",
            "Jul 355 329 381", "Aug 345 319 371", "Sep 437 411 463",
            "Oct 451 425 477", "Nov 472 446 498", "Dec 562 536 588",
            "Year 5029 4939 5119",
            "",
            "Lower and Upper are the limits of a 90% prediction interval."
        ], lines.Select(Fields));
    }

    [Fact]
    public async Task LocalLevelKeepsTheSameEstimateAsTheIntervalWidens()
    {
        var lines = await BothLanguagesAsync("LocalLevel");

        // The forecast error variances are 2, 2.5 and 3. Shared changes give the total a variance of 14.5.
        Assert.Equal([
            "Period Forecast Lower Upper",
            "------- -------- ----- -----",
            "Month 1 12.00 9.67 14.33",
            "Month 2 12.00 9.40 14.60",
            "Month 3 12.00 9.15 14.85",
            "Total 36.00 29.74 42.26",
            "",
            "Lower and Upper are the limits of a 90% prediction interval."
        ], lines.Select(Fields));
    }

    [Fact]
    public async Task BacktestComparesTheFittedLineWithBothBaselines()
    {
        var lines = await BothLanguagesAsync("Backtest");
        Assert.Equal("Test on past data: 24 starting points, 12 periods ahead, season of 12.", lines[0]);

        // The first table scores individual months and the second scores annual totals.
        Assert.Equal([
            "Straight line 46.34 0.9517 -",
            "Last value 65.79 1.352 98%",
            "Last season (12) 13.66 0.2789 77%",
            "Straight line 138.4 2.857 -",
            "Last value 558.7 11.48 100%",
            "Last season (12) 116.7 2.369 38%"
        ], lines.Where(line => line.StartsWith("Straight line ", StringComparison.Ordinal)
            || line.StartsWith("Last ", StringComparison.Ordinal)).Select(Fields));
    }

    private static string Fields(string line) => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static async Task<string[]> BothLanguagesAsync(string name)
    {
        var lines = await SampleProgram.OutputAsync(name + ".cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync(name + ".fsx"));
        return lines;
    }
}
