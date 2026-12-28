// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>
/// Checks every figure of a report against a series worked by hand: 10, 12, 11, 15, 12, 16, 8, 30, with a season of 2,
/// two periods ahead and three starting points. The method under test is a budget of 17 for every period.
/// </summary>
/// <remarks>
/// <code>
/// Periods before the starting point      4            5            6
/// What happened next                     12, 16       16, 8        8, 30
/// Total of the two                       28           24           38
/// Changes in the history                 2, -1, 4     and -3       and 4
/// Mean size of the changes               7/3          10/4 = 2.5   14/5 = 2.8
///
/// Budget                                 17, 17       17, 17       17, 17
///   errors                               -5, -1       -1, -9       -9, 13
///   total and its error                  34, -6       34, -10      34, 4
///
/// Last value                             15, 15       12, 12       16, 16
///   errors                               -3, 1        4, -4        -8, 14
///   total and its error                  30, -2       24, 0        32, 6
///   mean square of the changes           21/3 = 7     30/4 = 7.5   46/5 = 9.2
///   t with 3, 4 and 5 degrees            2.3534       2.1318       2.0150
///   reach one ahead, t sqrt(v)           6.2265       5.8382       6.1118
///   reach two ahead, t sqrt(2v)          8.8057       8.2565       8.6434
///   reach of the total, t sqrt(5v)       13.9229      13.0546      13.6664
///   held                                 yes, yes     yes, yes     no, no
///   total held                           yes          yes          yes
///
/// Last season                            11, 15       15, 12       12, 16
///   errors                               1, 1         1, -4        -4, 14
///   total and its error                  26, 2        27, -3       28, 10
///   changes over a season                1, 3         and 1        and 1
///   mean square of those                 10/2 = 5     11/3         12/4 = 3
///   t with 2, 3 and 4 degrees            2.9200       2.3534       2.1318
///   reach one and two ahead, t sqrt(v)   6.5293       4.5065       3.6924
///   reach of the total, t sqrt(2v)       9.2338       6.3731       5.2219
///   held                                 yes, yes     yes, yes     no, no
///   total held                           yes          yes          no
/// </code>
/// The t values come from a printed table of the 95% point.
/// </remarks>
public sealed class BacktestWorkedExampleTests
{
    private const double Tolerance = 1e-12;

    private static readonly BacktestReport s_report = Backtest.Run(
        new FunctionForecaster("Budget", (_, horizon) => FunctionForecaster.Points(Enumerable.Repeat(17.0, horizon))),
        Series.Create([10.0, 12, 11, 15, 12, 16, 8, 30]),
        horizon: 2,
        origins: 3,
        season: 2);

    [Fact]
    public void TheReportSaysWhatWasTested()
    {
        Assert.Equal(2, s_report.Horizon);
        Assert.Equal(3, s_report.Origins);
        Assert.Equal(2, s_report.SeparateOrigins);
        Assert.Equal(2, s_report.Season);
        Assert.Equal(0.9, s_report.Level);
        Assert.Equal(
            ["Budget", "Last value", "Last season (2)"],
            [s_report.Method.Name, s_report.LastValue.Name, s_report.LastSeason.Name]);
    }

    [Fact]
    public void EachForecastMatches()
    {
        AssertPredictions(
            s_report.LastValue.Periods[0],
            (4, 1, 15, 6.2265, 12, 7.0 / 3),
            (5, 1, 12, 5.8382, 16, 2.5),
            (6, 1, 16, 6.1118, 8, 2.8));
        AssertPredictions(
            s_report.LastValue.Periods[1],
            (4, 2, 15, 8.8057, 16, 7.0 / 3),
            (5, 2, 12, 8.2565, 8, 2.5),
            (6, 2, 16, 8.6434, 30, 2.8));
        AssertPredictions(
            s_report.LastValue.Total,
            (4, 2, 30, 13.9229, 28, 7.0 / 3),
            (5, 2, 24, 13.0546, 24, 2.5),
            (6, 2, 32, 13.6664, 38, 2.8));
        AssertPredictions(
            s_report.LastSeason.Periods[0],
            (4, 1, 11, 6.5293, 12, 7.0 / 3),
            (5, 1, 15, 4.5065, 16, 2.5),
            (6, 1, 12, 3.6924, 8, 2.8));
        AssertPredictions(
            s_report.LastSeason.Periods[1],
            (4, 2, 15, 6.5293, 16, 7.0 / 3),
            (5, 2, 12, 4.5065, 8, 2.5),
            (6, 2, 16, 3.6924, 30, 2.8));
        AssertPredictions(
            s_report.LastSeason.Total,
            (4, 2, 26, 9.2338, 28, 7.0 / 3),
            (5, 2, 27, 6.3731, 24, 2.5),
            (6, 2, 28, 5.2219, 38, 2.8));
        AssertPredictions(
            s_report.Method.Total,
            (4, 2, 34, double.NaN, 28, 7.0 / 3),
            (5, 2, 34, double.NaN, 24, 2.5),
            (6, 2, 34, double.NaN, 38, 2.8));
    }

    [Fact]
    public void EachScoreMatches()
    {
        // The errors above, added up without their signs and divided by how many there are.
        AssertScore(s_report.Method.Periods[0], 3, 15 / 3.0, ((5 / (7 / 3.0)) + (1 / 2.5) + (9 / 2.8)) / 3, double.NaN);
        AssertScore(s_report.Method.Periods[1], 3, 23 / 3.0, ((1 / (7 / 3.0)) + (9 / 2.5) + (13 / 2.8)) / 3, double.NaN);
        AssertScore(s_report.Method.Overall, 6, 38 / 6.0, 2.4047619047619047, double.NaN);
        AssertScore(s_report.Method.Total, 3, 20 / 3.0, 8 / 3.0, double.NaN);

        AssertScore(s_report.LastValue.Periods[0], 3, 15 / 3.0, ((3 / (7 / 3.0)) + (4 / 2.5) + (8 / 2.8)) / 3, 2 / 3.0);
        AssertScore(s_report.LastValue.Periods[1], 3, 19 / 3.0, ((1 / (7 / 3.0)) + (4 / 2.5) + (14 / 2.8)) / 3, 2 / 3.0);
        AssertScore(s_report.LastValue.Overall, 6, 34 / 6.0, 2.1285714285714286, 4 / 6.0);
        AssertScore(s_report.LastValue.Total, 3, 8 / 3.0, 1.0, 1.0);

        AssertScore(s_report.LastSeason.Periods[0], 3, 6 / 3.0, ((1 / (7 / 3.0)) + (1 / 2.5) + (4 / 2.8)) / 3, 2 / 3.0);
        AssertScore(s_report.LastSeason.Periods[1], 3, 19 / 3.0, ((1 / (7 / 3.0)) + (4 / 2.5) + (14 / 2.8)) / 3, 2 / 3.0);
        AssertScore(s_report.LastSeason.Overall, 6, 25 / 6.0, 1.5476190476190477, 4 / 6.0);
        AssertScore(s_report.LastSeason.Total, 3, 15 / 3.0, 1.8761904761904762, 2 / 3.0);
    }

    [Fact]
    public void TheReportSaysThatTheMethodDoesNotBeatTheSimpleForecasts()
    {
        const string expected = """
            Test on past data: 3 starting points, 2 periods ahead, season of 2.

            Single periods   Error  Scaled error  Held by 90% range
            ---------------  -----  ------------  -----------------
            Budget           6.333         2.405                  -
            Last value       5.667         2.129                67%
            Last season (2)  4.167         1.548                67%

            Total of 2       Error  Scaled error  Held by 90% range
            ---------------  -----  ------------  -----------------
            Budget           6.667         2.667                  -
            Last value       2.667             1               100%
            Last season (2)      5         1.876                67%

            Error by periods ahead  Budget  Last value  Last season (2)  Held by 90% range (Budget)
            ----------------------  ------  ----------  ---------------  --------------------------
                                 1       5           5                2                           -
                                 2   7.667       6.333            6.333                           -

            Comparing the errors in the first two tables:

            - For single periods, Budget did not beat Last value or Last season (2).
            - For the total, Budget did not beat Last value or Last season (2).

            Note: At most 2 of the starting points forecast separate periods. Chance can decide a small difference, so this does not show which method will do better next time.

            """;

        Assert.False(s_report.BeatsSimpleForecasts);
        Assert.False(s_report.BeatsSimpleForecastsOnTotal);
        Assert.Equal(expected.ReplaceLineEndings("\n"), s_report.ToString(CultureInfo.InvariantCulture));
    }

    private static void AssertPredictions(
        BacktestScore score,
        params (int Length, int Ahead, double Point, double Reach, double Outcome, double Change)[] expected)
    {
        Assert.Equal(expected.Length, score.Predictions.Count);
        foreach (var (e, actual) in expected.Zip(score.Predictions))
        {
            Assert.Equal((e.Length, e.Ahead), (actual.HistoryLength, actual.PeriodsAhead));
            Assert.Equal(e.Point, actual.Point, Tolerance);
            Assert.Equal(e.Outcome, actual.Outcome, Tolerance);
            Assert.Equal(e.Outcome - e.Point, actual.Error, Tolerance);
            Assert.Equal(e.Change, actual.PastChange, Tolerance);
            Assert.Equal(Math.Abs(e.Outcome - e.Point) / e.Change, actual.ScaledError, Tolerance);
            if (double.IsNaN(e.Reach))
            {
                Assert.Equal((double.NaN, double.NaN, null), (actual.Lower, actual.Upper, actual.IsHeld));
                continue;
            }

            // The t values have four decimals, and so do the results.
            Assert.Equal(e.Point - e.Reach, actual.Lower, 4e-4);
            Assert.Equal(e.Point + e.Reach, actual.Upper, 4e-4);
            Assert.Equal(Math.Abs(e.Outcome - e.Point) <= e.Reach, actual.IsHeld);
        }
    }

    private static void AssertScore(BacktestScore score, int count, double error, double scaledError, double coverage)
    {
        Assert.Equal((count, count), (score.Count, score.ScaledCount));
        Assert.Equal(error, score.MeanAbsoluteError, Tolerance);
        Assert.Equal(scaledError, score.MeanAbsoluteScaledError, Tolerance);
        Assert.Equal(coverage, score.Coverage, Tolerance);
    }
}
