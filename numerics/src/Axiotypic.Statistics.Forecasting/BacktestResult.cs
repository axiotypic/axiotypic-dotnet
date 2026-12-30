// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The scores of one method in a test on past data.</summary>
public sealed class BacktestResult
{
    private readonly ForecastWarnings[] _warnings;

    internal BacktestResult(string name, BacktestPrediction[][] periods, BacktestPrediction[] totals,
        ForecastWarnings[] warnings)
    {
        _warnings = warnings;
        Name = name;
        Overall = new BacktestScore([.. periods.SelectMany(p => p)]);
        Periods = ImmutableCollectionsMarshal.AsImmutableArray(Array.ConvertAll(periods, p => new BacktestScore(p)));
        Total = new BacktestScore(totals);
    }

    /// <summary>Gets the name of the method.</summary>
    public string Name { get; }

    /// <summary>Gets the score of all the forecasts of single periods together.</summary>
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

    /// <summary>
    /// Gets how many of the forecasts, one from each starting point, had <see cref="ForecastWarnings.AverageNotSettled"/>.
    /// </summary>
    public int UnsettledCount => CountWarnings(ForecastWarnings.AverageNotSettled);

    internal int CountWarnings(ForecastWarnings warning) => _warnings.Count(warnings => warnings.HasFlag(warning));
}
