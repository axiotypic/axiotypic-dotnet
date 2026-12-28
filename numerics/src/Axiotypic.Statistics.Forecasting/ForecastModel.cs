// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>A method fitted to the past values of one series.</summary>
public abstract class ForecastModel
{
    /// <summary>Forecasts the periods after the last row of the history.</summary>
    /// <param name="horizon">The number of periods to forecast.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="horizon"/> is less than one.</exception>
    /// <exception cref="OverflowException">A forecast is too large for a <see cref="double"/>.</exception>
    /// <exception cref="InvalidOperationException">The model returned a forecast of another length.</exception>
    public Forecast Forecast(int horizon)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(horizon, 1);
        var forecast = ForecastCore(horizon);

        return forecast.Horizon == horizon
            ? forecast
            : throw new InvalidOperationException(
                $"The model returned a forecast of {forecast.Horizon} periods instead of {horizon}.");
    }

    /// <summary>Forecasts a positive number of periods.</summary>
    protected abstract Forecast ForecastCore(int horizon);
}
