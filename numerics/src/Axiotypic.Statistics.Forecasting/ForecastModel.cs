// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>A method fitted to the past values of one series.</summary>
public abstract class ForecastModel
{
    /// <summary>Forecasts the periods after the last row of the history.</summary>
    /// <param name="horizon">The number of periods to forecast.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="horizon"/> is less than one.</exception>
    /// <exception cref="OverflowException">A forecast is too large for a <see cref="double"/> or the periods or
    /// simulated values cannot fit in one array.</exception>
    /// <exception cref="InvalidOperationException">A fit averaged over settings did not settle, or a custom model
    /// returned no forecast or one of another length.</exception>
    public Forecast Forecast(int horizon)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(horizon, 1);
        if (horizon > Array.MaxLength)
        {
            throw new OverflowException("The forecast needs more periods than one array can hold.");
        }

        var forecast = ForecastCore(horizon) ?? throw new InvalidOperationException("The model returned no forecast.");

        return forecast.Horizon == horizon
            ? forecast
            : throw new InvalidOperationException(
                $"The model returned a forecast of {forecast.Horizon} periods instead of {horizon}.");
    }

    /// <summary>Forecasts a positive number of periods.</summary>
    protected abstract Forecast ForecastCore(int horizon);

    // A variance can round to zero or infinity even when its square root fits. Make its exponent even
    // before halving it, then restore the units of the readings.
    private protected static double StandardError(in ExactProductSum variance, int unitExponent = 0)
    {
        var (value, exponent) = variance.GetNormalizedSum();
        return Math.ScaleB(Math.Sqrt(Math.ScaleB(value, exponent & 1)), (exponent >> 1) + unitExponent);
    }
}
