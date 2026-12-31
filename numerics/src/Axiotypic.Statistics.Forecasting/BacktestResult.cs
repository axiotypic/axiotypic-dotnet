// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The scores of one method in a test on past data.</summary>
public sealed class BacktestResult
{
    internal BacktestResult(string name, BacktestPrediction[] periods, BacktestPrediction[] totals)
    {
        Name = name;
        (Overall, Periods) = BacktestScore.FromPeriods(periods, totals.Length);
        Total = BacktestScore.FromTotals(totals);
    }

    /// <summary>Gets the name of the method.</summary>
    public string Name { get; }

    /// <summary>
    /// Gets the score of all forecasts of single periods together. The predictions are in order of periods ahead,
    /// then by starting point from earliest to latest.
    /// </summary>
    public BacktestScore Overall { get; }

    /// <summary>
    /// Gets the score for each number of periods ahead. The first is for one period ahead, with one forecast from each
    /// starting point.
    /// </summary>
    public IReadOnlyList<BacktestScore> Periods { get; }

    /// <summary>
    /// Gets the score of the forecasts of the total over all the periods ahead. Its scaled error divides by the same
    /// change over one period, so do not compare it with that of a single period.
    /// </summary>
    public BacktestScore Total { get; }
}
