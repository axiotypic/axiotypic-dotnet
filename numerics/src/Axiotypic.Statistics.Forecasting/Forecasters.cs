// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Creates forecasting methods.</summary>
public static class Forecasters
{
    /// <summary>Repeats the last known value for every period ahead.</summary>
    /// <remarks>
    /// The range assumes that the change from each period to the next is independent of the others and normal, with a
    /// mean of zero and the same spread throughout. A series with a trend or a season breaks this. The history needs at
    /// least two known values.
    /// </remarks>
    public static Forecaster LastValue() => new LastSeasonForecaster("Last value", 1);

    /// <summary>
    /// Repeats the last season. With monthly data and a season of 12, each month gets the value of the same month last
    /// year.
    /// </summary>
    /// <param name="season">The number of periods in a season: 12 for months, 4 for quarters. With 1, this is
    /// <see cref="LastValue"/>.</param>
    /// <remarks>
    /// The range assumes that the change from each period to the same one a season later is independent of the others
    /// and normal, with a mean of zero and the same spread throughout. A series that grows breaks this. The history
    /// needs a known value in each part of the season, and at least one change over a season.
    /// <para>The name of the method holds the season, as in "Last season (12)".</para>
    /// <para>If the value a season ago is missing, the forecast takes the one before it, and its range is wider.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="season"/> is less than one.</exception>
    public static Forecaster LastSeason(int season)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(season, 1);

        return new LastSeasonForecaster($"Last season ({season})", season);
    }

    /// <summary>Tracks a changing level, and averages over how fast it changes instead of choosing one setting.</summary>
    /// <remarks>
    /// The level follows a random walk and each reading has an independent error, both normal. The history rarely says how
    /// large each is, so the method tries hundreds of settings, weights each by how well it explains the history, and
    /// simulates whole futures from all of them. A missing row advances the calendar. The history needs at least four known
    /// values that are not all equal.
    /// <para>
    /// Before the history, every gain from 0 to 1 is equally likely, every starting level is equally likely, and so is
    /// every order of magnitude of the variances. The gain is the share of a surprise that the level keeps.
    /// </para>
    /// <para>
    /// <see cref="ForecastModel.Forecast(int)"/>, which <see cref="Backtest"/> calls, draws 10,000 paths with a seed of 0.
    /// It throws if the average did not settle. See <see cref="AveragedLevelModel.IsStable"/>.
    /// </para>
    /// </remarks>
    public static AveragedLevelForecaster LocalLevel() => new();

    /// <summary>Tracks a changing level with fixed variances and an unknown starting level.</summary>
    /// <param name="levelVariance">Variance of the independent change in the level each period.</param>
    /// <param name="measurementVariance">Variance of the independent error in each reading.</param>
    /// <remarks>
    /// The changes and measurement errors are normal with mean zero. The first known value fixes the estimate of
    /// the level, with uncertainty equal to the measurement variance. The history needs at least one known value.
    /// A missing row advances the calendar. Ranges assume the supplied variances are known.
    /// <para>
    /// Fitting throws an <see cref="InvalidOperationException"/> if a reading has zero predictive variance, because the
    /// level is already known exactly and readings have no error. It throws an <see cref="ArithmeticException"/>, which
    /// can be an <see cref="OverflowException"/>, if a variance or the log likelihood does not fit in a
    /// <see cref="double"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A variance is negative or not finite.</exception>
    public static Forecaster LocalLevel(double levelVariance, double measurementVariance) =>
        new LocalLevelForecaster(levelVariance, measurementVariance, null, 0);

    /// <summary>Tracks a changing level from a normal prediction for the first row, with fixed variances.</summary>
    /// <param name="levelVariance">Variance of the independent change in the level each period.</param>
    /// <param name="measurementVariance">Variance of the independent error in each reading.</param>
    /// <param name="initialLevel">Mean of the level at the first row, before observing it.</param>
    /// <param name="initialVariance">Variance of the level at the first row, before observing it.</param>
    /// <remarks>
    /// The history needs at least one row. No change precedes the first row. Every subsequent row, even a missing
    /// one, advances the level by one independent normal change. Measurement errors are independent and normal.
    /// Ranges assume the supplied variances are known.
    /// <para>
    /// Fitting throws an <see cref="InvalidOperationException"/> if a reading has zero predictive variance, because the
    /// level is already known exactly and readings have no error. It throws an <see cref="ArithmeticException"/>, which
    /// can be an <see cref="OverflowException"/>, if a variance or the log likelihood does not fit in a
    /// <see cref="double"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">An argument is not finite or a variance is negative.</exception>
    public static Forecaster LocalLevel(double levelVariance, double measurementVariance,
        double initialLevel, double initialVariance) =>
        new LocalLevelForecaster(levelVariance, measurementVariance, initialLevel, initialVariance);
}
