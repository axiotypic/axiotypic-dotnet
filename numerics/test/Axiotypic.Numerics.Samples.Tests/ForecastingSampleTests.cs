// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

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

    [Fact]
    public async Task YearlySurplusPrintsTheOutputOnThePage()
    {
        // The guide in site/guides/numerics includes this file.
        var path = Path.Combine(SampleProgram.DirectoryFor("YearlySurplus"), "YearlySurplus.txt");
        var expected = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);

        Assert.NotEmpty(expected);
        Assert.Equal(expected, await BothLanguagesAsync("YearlySurplus"));
    }

    [Fact]
    public async Task YearlySurplusAgreesWithASeparateCalculation()
    {
        var lines = await SampleProgram.OutputAsync("YearlySurplus.cs");

        // yearly_surplus.py in the reference values of the Forecasting tests prints the numbers from Python. Run it again after a
        // change to the history or the costs. Generalized least squares on the 48 months, in NumPy, gives the mean and standard
        // deviation of the income.
        const double Income = 5438.5800;
        const double IncomeDeviation = 131.3829;

        // Textbook formulas give the two costs. The normal quantile at 95% is 1.6448536.
        const double Running = (4800.0 + 5000 + 5400) / 3;
        const double RunningVariance = ((600.0 * 600) + (200 * 200) + (400 * 400)) / 36;
        var logVariance = Math.Pow(Math.Log(400.0 / 100) / (2 * 1.6448536), 2);
        var repairs = Math.Sqrt(100.0 * 400) * Math.Exp(logVariance / 2);
        var repairsVariance = repairs * repairs * (Math.Exp(logVariance) - 1);
        var mean = Income - Running - repairs;
        var deviation = Math.Sqrt((IncomeDeviation * IncomeDeviation) + RunningVariance + repairsVariance);

        AssertNumbers("Income", [0.051, 0.051], Income, IncomeDeviation);
        AssertNumbers("Running costs", [0.051, 0.051], Running, Math.Sqrt(RunningVariance));
        AssertNumbers("Repairs", [0.051, 0.051], repairs, Math.Sqrt(repairsVariance));
        AssertNumbers("Surplus, exact", [0.051, 0.051], mean, deviation);

        // Four standard errors of 100,000 draws, and the rounding.
        AssertNumbers("Surplus, simulated", [2.7, 2.0], mean, deviation);

        // SciPy integrates the normal distribution over both costs for the ranges and the share below zero.
        double[] limits = [4, 8, 8, 1.2];
        AssertNumbers("As planned", limits, 153.34, -194.48, 477.77, 22.35);
        AssertNumbers("Income 5% lower", limits, -118.59, -459.94, 198.42, 71.34);
        AssertNumbers("Running costs up to 5800", limits, 20.01, -452.95, 431.81, 44.52);
        AssertNumbers("Repairs twice as high", limits, -65.23, -526.58, 329.22, 57.18);

        void AssertNumbers(string name, double[] tolerances, params double[] expected)
        {
            var line = Assert.Single(lines, line => line.StartsWith(name + "  ", StringComparison.Ordinal));
            var numbers = Fields(line[name.Length..].Replace("%", "", StringComparison.Ordinal)).Split(' ');
            Assert.Equal(expected.Length, numbers.Length);
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], double.Parse(numbers[i], CultureInfo.InvariantCulture), tolerances[i]);
            }
        }
    }

    private static string Fields(string line) => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static async Task<string[]> BothLanguagesAsync(string name)
    {
        var lines = await SampleProgram.OutputAsync(name + ".cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync(name + ".fsx"));
        return lines;
    }
}
