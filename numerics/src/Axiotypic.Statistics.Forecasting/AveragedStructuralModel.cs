// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>A level with a trend or a season fitted to one series, averaged over its settings.</summary>
public sealed class AveragedStructuralModel : ForecastModel
{
    // Backtest cannot pass a number of paths or a seed. The documentation of Forecasters.Structural gives both.
    private const int DefaultPaths = 10_000;
    private const ulong DefaultSeed = 0;

    private readonly StructuralEstimation _estimation;
    private readonly StructuralWeightedFit _fit;
    private readonly Lazy<StructuralSetting> _best;

    internal AveragedStructuralModel(StructuralEstimation estimation, int maxSettings)
    {
        _estimation = estimation;
        _fit = estimation.Average(maxSettings);
        _best = new Lazy<StructuralSetting>(() => new StructuralSetting(estimation.FindBest()));
        var rounds = new StructuralAverage[_fit.Rounds.Length];
        for (var i = 0; i < rounds.Length; i++)
        {
            rounds[i] = new StructuralAverage(_fit.Rounds[i]);
        }

        Rounds = ImmutableCollectionsMarshal.AsImmutableArray(rounds);
        Average = new StructuralAverage(_fit.Average);
        Warnings = (_fit.IsStable ? ForecastWarnings.None : ForecastWarnings.AverageNotSettled)
            | (_fit.SlopeMayExceedRange ? ForecastWarnings.SlopeNearLimit : ForecastWarnings.None)
            | (_fit.SeasonMayExceedRange ? ForecastWarnings.SeasonNearLimit : ForecastWarnings.None);
    }

    /// <summary>Gets whether the average settled. If not, there is still a forecast, with a warning.</summary>
    /// <remarks>
    /// The fit starts with 256 settings and doubles the number until two doublings in a row hardly change the 90% range for
    /// the total of the next 12 periods, up to 4,096. In 120 simulated series, 10 averages did not settle. The ends of their
    /// ranges were still within 0.32% of the width of a separate calculation. <see cref="AveragedLevelModel"/> refuses to
    /// forecast in this case.
    /// </remarks>
    public bool IsStable => _fit.IsStable;

    /// <summary>Gets the reasons to trust the forecasts less. Each forecast has them too.</summary>
    /// <remarks>
    /// The warnings about a limit mean that more than a quarter of the weight is in the top tenth of the changes that the
    /// method allows. With a short history the weight stays spread out, so they often miss a series that changes faster.
    /// </remarks>
    public ForecastWarnings Warnings { get; }

    /// <summary>Gets the average of each round of settings on its own.</summary>
    public IReadOnlyList<StructuralAverage> Rounds { get; }

    /// <summary>Gets the average over the settings of every round, which the forecasts use.</summary>
    public StructuralAverage Average { get; }

    /// <summary>Finds the single setting that makes the history most likely, to compare with other software.</summary>
    /// <remarks>
    /// The average does not need this. The first call does the search, and later ones return the same result.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The search did not settle, or a reading has no variance at the best
    /// setting.</exception>
    /// <exception cref="ArithmeticException">Rounding leaves no reliable result, or a variance does not fit in a
    /// <see cref="double"/>, which gives an <see cref="OverflowException"/>.</exception>
    public StructuralSetting GetBestSetting() => _best.Value;

    /// <summary>Simulates whole futures of the periods after the last row of the history.</summary>
    /// <param name="horizon">The number of periods to forecast.</param>
    /// <param name="paths">The number of futures. With 10,000, chance moves the share of futures inside a 90% range by about
    /// 0.3 percentage points.</param>
    /// <param name="seed">The seed that replays the futures.</param>
    /// <param name="run">Which of many forecasts with the same seed this is, from 0 to <see cref="uint.MaxValue"/>. Each run
    /// has futures of its own.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="cancellationToken">Stops the simulation between paths.</param>
    /// <returns>The futures. Check <see cref="Forecast.Warnings"/>.</returns>
    /// <remarks>
    /// Each path draws one setting and one scale, and keeps both for all its periods. The number of workers does not change
    /// a result. Path i draws from <c>PhiloxStreams.Create(seed, RandomStreamOperation.NumericsForecast, run, i)</c>, so
    /// more paths or a longer horizon keep the values that a smaller forecast gave. The time and memory for each setting rise
    /// with the square of the horizon or faster.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="horizon"/> or <paramref name="paths"/> is less than
    /// one, <paramref name="run"/> is out of range, or the number of workers is neither positive nor -1.</exception>
    /// <exception cref="OverflowException">A simulated value or a total does not fit in a <see cref="double"/>, or the paths
    /// need more values than one array can hold.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public SimulatedForecast Forecast(int horizon, int paths, ulong seed, long run = 0, int maxDegreeOfParallelism = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(horizon, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(paths, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(run);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(run, (long)uint.MaxValue);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        return StructuralPaths.Simulate(_fit.Posterior, _estimation.Regression, _estimation.Units, horizon, paths, seed, run,
            Warnings, maxDegreeOfParallelism, cancellationToken);
    }

    /// <inheritdoc/>
    protected override Forecast ForecastCore(int horizon) => Forecast(horizon, DefaultPaths, DefaultSeed);
}
