// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Forecasting;

/// <summary>A forecast of one or more periods and of their total.</summary>
public class Forecast
{
    private readonly ForecastValue _total;

    /// <summary>Combines the forecasts of each period with a forecast of their total.</summary>
    /// <param name="periods">The forecast of each period, the nearest first. They are copied.</param>
    /// <param name="total">The forecast of the sum of the periods. Work out its range from how the errors of the periods
    /// move together. The sum of their ranges is not the range of the sum.</param>
    /// <exception cref="ArgumentException">There are no periods, or one of them is <see langword="null"/>.</exception>
    public Forecast(IEnumerable<ForecastValue> periods, ForecastValue total)
    {
        ArgumentNullException.ThrowIfNull(periods);
        ArgumentNullException.ThrowIfNull(total);
        ForecastValue[] copy = [.. periods];
        if (copy.Length == 0 || copy.Contains(null))
        {
            throw new ArgumentException("A forecast needs at least one period, and none can be null.", nameof(periods));
        }

        Periods = ImmutableCollectionsMarshal.AsImmutableArray(copy);
        _total = total;
    }

    /// <summary>Gets the number of periods in the forecast.</summary>
    public int Horizon => Periods.Count;

    /// <summary>Gets the forecast of each period. The first is one period ahead.</summary>
    public IReadOnlyList<ForecastValue> Periods { get; }

    /// <summary>Gets the forecast of the sum of all the periods.</summary>
    /// <remarks>
    /// Its range is not the sum of the ranges in <see cref="Periods"/>, which would be too wide unless the errors of the
    /// periods always moved together. If errors in one period tend to carry over to the next, as they do for
    /// <see cref="Forecasters.LastValue"/>, it is also wider than for errors that have nothing to do with each other.
    /// </remarks>
    public ForecastValue Total() => _total;
}
