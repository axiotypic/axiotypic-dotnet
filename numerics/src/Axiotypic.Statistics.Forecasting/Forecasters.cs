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

    /// <summary>
    /// Tracks a changing level with an optional trend and season, with fixed variances and unknown starting values.
    /// </summary>
    /// <param name="trend">Whether the level has a slope, and whether the slope fades.</param>
    /// <param name="season">The number of periods in a season: 12 for months, 4 for quarters, and 1 for no season.</param>
    /// <param name="levelVariance">Variance of the independent change in the level each period, beside the slope.</param>
    /// <param name="measurementVariance">Variance of the independent error in each reading.</param>
    /// <param name="trendVariance">Variance of the independent change in the slope each period. With 0, the slope changes
    /// only by its damping. Without a trend, this must be 0.</param>
    /// <param name="seasonVariance">Variance of the independent change in the season each period. With 0, the season
    /// repeats exactly. Without a season, this must be 0.</param>
    /// <param name="damping">The share of the slope that remains after each period, between 0 and 1, for
    /// <see cref="Trend.Damped"/>. For any other trend, this must be 1.</param>
    /// <remarks>
    /// The changes and measurement errors are normal with mean zero. The level moves by the slope before the slope is
    /// damped. A missing row advances the calendar, and rows before the first known value have no effect. Ranges assume the
    /// supplied variances and damping are known. Without a trend and a season, this is
    /// <see cref="LocalLevel(double, double)"/>.
    /// <para>
    /// A season needs a known value in each of its parts. A trend needs one more, in a part that already has one. Fitting
    /// throws an <see cref="ArgumentException"/> that says how many values are needed.
    /// </para>
    /// <para>
    /// Fitting throws an <see cref="InvalidOperationException"/> if a reading has zero predictive variance. It throws an
    /// <see cref="ArithmeticException"/>, which can be an <see cref="OverflowException"/>, if a value does not fit in a
    /// <see cref="double"/> or rounding leaves no reliable result. That includes a slope that has faded almost completely
    /// before a part of the season repeats. The time to fit rises steeply with the length of the season.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="trend"/> is not defined, <paramref name="season"/> is
    /// less than one, a variance is negative or not finite, or the damping is out of range.</exception>
    /// <exception cref="ArgumentException">There is a variance or a damping for a part that the method does not
    /// have.</exception>
    public static Forecaster Structural(Trend trend, int season, double levelVariance, double measurementVariance,
        double trendVariance = 0, double seasonVariance = 0, double damping = 1)
    {
        CheckParts(trend, season);
        LocalLevelForecaster.CheckVariance(levelVariance, nameof(levelVariance));
        LocalLevelForecaster.CheckVariance(measurementVariance, nameof(measurementVariance));
        LocalLevelForecaster.CheckVariance(trendVariance, nameof(trendVariance));
        LocalLevelForecaster.CheckVariance(seasonVariance, nameof(seasonVariance));
        if (trend == Trend.None && trendVariance != 0)
        {
            throw new ArgumentException("There is no trend, so its variance must be 0.", nameof(trendVariance));
        }

        if (season == 1 && seasonVariance != 0)
        {
            throw new ArgumentException("There is no season, so its variance must be 0.", nameof(seasonVariance));
        }

        if (trend == Trend.Damped)
        {
            if (!(damping > 0 && damping < 1))
            {
                throw new ArgumentOutOfRangeException(nameof(damping), damping,
                    "The damping of a damped trend must be greater than 0 and less than 1.");
            }
        }
        else if (damping != 1)
        {
            throw new ArgumentException("Only a damped trend has a damping. It must be 1 here.", nameof(damping));
        }

        return trend == Trend.None && season == 1
            ? LocalLevel(levelVariance, measurementVariance)
            : new StructuralForecaster(trend, season,
                new StructuralVariances(levelVariance, trendVariance, seasonVariance, measurementVariance), damping);
    }

    /// <summary>
    /// Tracks a changing level with a trend, a season or both, and averages over how fast each changes instead of choosing
    /// one setting.
    /// </summary>
    /// <param name="trend">Whether the level has a slope, and whether the slope fades.</param>
    /// <param name="season">The number of periods in a season: 12 for months, 4 for quarters, and 1 for no season.</param>
    /// <remarks>
    /// The model is that of <see cref="Structural(Trend, int, double, double, double, double, double)"/>. The history rarely
    /// says how large each variance is, so the method tries thousands of settings, weights each by how well it explains the
    /// history, and simulates whole futures from all of them.
    /// <para>
    /// Before the history, every setting in these ranges is equally likely. They are measured against the usual size of the
    /// surprises in the series. A change in the slope can have a standard deviation of up to 0.2 of that size, and one in the
    /// season up to 0.5. The damping is from 0.80 to 0.98. If the series may change faster, each forecast says so in
    /// <see cref="Forecast.Warnings"/>. A short history often says too little to show this.
    /// </para>
    /// <para>
    /// These ranges are cautious. When little is changing, they are often wider than needed, most of all after a short
    /// history.
    /// </para>
    /// <para>
    /// If the average does not settle, there is still a forecast, and its warnings say so. <see cref="LocalLevel()"/> refuses
    /// instead.
    /// </para>
    /// <para>
    /// The history needs three known values more than <see cref="Structural(Trend, int, double, double, double, double, double)"/>:
    /// 16 for months with a trend. Fitting throws an <see cref="ArgumentException"/> that says how many values are needed. The
    /// time to fit rises steeply with the length of the history.
    /// </para>
    /// <para>
    /// <see cref="ForecastModel.Forecast(int)"/>, which <see cref="Backtest"/> calls, draws 10,000 paths with a seed of 0.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="trend"/> is not defined, or <paramref name="season"/> is
    /// less than one.</exception>
    /// <exception cref="ArgumentException">There is neither a trend nor a season. Use <see cref="LocalLevel()"/>.</exception>
    public static AveragedStructuralForecaster Structural(Trend trend, int season)
    {
        CheckParts(trend, season);
        return trend == Trend.None && season == 1
            ? throw new ArgumentException("There is neither a trend nor a season. Use Forecasters.LocalLevel() for a level alone.",
                nameof(trend))
            : new AveragedStructuralForecaster(trend, season);
    }

    private static void CheckParts(Trend trend, int season)
    {
        if (!Enum.IsDefined(trend))
        {
            throw new ArgumentOutOfRangeException(nameof(trend), trend, "The trend is not defined.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(season, 1);
    }
}
