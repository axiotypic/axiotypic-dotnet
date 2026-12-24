// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Forecasting;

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
}
