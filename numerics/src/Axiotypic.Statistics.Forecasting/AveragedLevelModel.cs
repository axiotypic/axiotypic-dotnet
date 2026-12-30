// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>A changing level fitted to one series, averaged over its settings.</summary>
public sealed class AveragedLevelModel : ForecastModel
{
    // Backtest cannot pass a number of paths or a seed. The documentation of Forecasters.LocalLevel gives both.
    private const int DefaultPaths = 10_000;
    private const ulong DefaultSeed = 0;

    private readonly LocalLevelWeightedFit _fit;

    internal AveragedLevelModel(LocalLevelWeightedFit fit)
    {
        _fit = fit;
        var rounds = new LevelAverage[fit.Rounds.Length];
        for (var i = 0; i < rounds.Length; i++)
        {
            rounds[i] = new LevelAverage(fit.Rounds[i]);
        }

        Rounds = ImmutableCollectionsMarshal.AsImmutableArray(rounds);
    }

    /// <summary>Gets whether the average settled. If not, there is no forecast.</summary>
    /// <remarks>
    /// The fit starts with 128 settings and doubles the count up to 4,096. Two doublings in a row must give similar
    /// averages and prediction intervals, with the weight spread across enough settings. If the checks fail, each
    /// forecast throws an <see cref="InvalidOperationException"/>.
    /// </remarks>
    public bool IsStable => _fit.IsStable;

    /// <summary>Gets the initial average and the average after each doubling of the number of settings.</summary>
    public IReadOnlyList<LevelAverage> Rounds { get; }

    /// <summary>
    /// Gets the average over the most settings, which is the last of <see cref="Rounds"/>. If the fit is not stable, use it
    /// only to find out why.
    /// </summary>
    public LevelAverage Average => Rounds[^1];

    /// <summary>Finds the single setting that makes the history most likely, to compare with other software.</summary>
    /// <remarks>
    /// The first call runs the search. Later calls reuse the result. The search does not need a stable average.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Two settings explain the history equally well, or the search ran
    /// out of steps.</exception>
    /// <exception cref="ArithmeticException">The search met a value that is not finite, or a variance does not fit in a
    /// <see cref="double"/>, which gives an <see cref="OverflowException"/>.</exception>
    public LevelSetting GetBestSetting() => new(_fit.Best);

    /// <summary>Simulates whole futures of the periods after the last row of the history.</summary>
    /// <param name="horizon">The number of periods to forecast.</param>
    /// <param name="paths">The number of futures. With 10,000, the estimated probability of an event with a 90% chance
    /// has a standard error of 0.3 percentage points.</param>
    /// <param name="seed">The seed that replays the futures.</param>
    /// <param name="run">Which of many forecasts with the same seed this is, from 0 to <see cref="uint.MaxValue"/>. Each run
    /// has futures of its own.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="cancellationToken">Stops the simulation before it allocates the paths or between paths.</param>
    /// <remarks>
    /// Each path draws one setting and one scale, and keeps both for all its periods. The number of workers does not change
    /// a result. Path i draws from <c>PhiloxStreams.Create(seed, RandomStreamOperation.NumericsForecast, run, i)</c>, so
    /// more paths or a longer horizon keep the values that a smaller forecast gave.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="horizon"/> or <paramref name="paths"/> is less than
    /// one, <paramref name="run"/> is out of range, or the number of workers is neither positive nor -1.</exception>
    /// <exception cref="InvalidOperationException">The average did not settle. See <see cref="IsStable"/>.</exception>
    /// <exception cref="OverflowException">A simulated value, a total or a variance does not fit in a <see cref="double"/>,
    /// or the paths need more values than one array can hold.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public SimulatedForecast Forecast(int horizon, int paths, ulong seed, long run = 0, int maxDegreeOfParallelism = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(horizon, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(paths, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(run);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(run, (long)uint.MaxValue);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        var mixture = _fit.Posterior ?? throw new InvalidOperationException(
            $"The average over the settings did not settle after {Average.SettingCount} settings, so there is no forecast. "
                + "Rounds holds the diagnostics. GetBestSetting gives one setting and leaves out uncertainty about it.");

        return LocalLevelPaths.Simulate(mixture, horizon, paths, seed, run, maxDegreeOfParallelism, cancellationToken);
    }

    /// <inheritdoc/>
    protected override Forecast ForecastCore(int horizon) => Forecast(horizon, DefaultPaths, DefaultSeed);
}
