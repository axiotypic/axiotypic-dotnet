// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

/// <summary>Runs the C# examples of the library's README. If a result here changes, change it there too.</summary>
public sealed class ReadmeTests
{
    private static readonly Series<double> s_income = Series.Create(
    [
        344.0, 351, 403, 401, 425, 392, 341, 336, 403, 426, 452, 535,
        347, 371, 425, 390, 415, 387, 325, 338, 421, 423, 469, 530,
        326, 351, 408, 398, 421, 372, 332, 320, 417, 426, 460, 556,
        319, 353, 419, 403, 427, 403, 355, 350, 444, 439, 454, 564,
        363, 366, 431, 422, 425, 400, 355, 345, 437, 451, 472, 562,
    ]);

    [Fact]
    public void TheForecastOfNextYearMatches()
    {
        var method = Forecasters.LastSeason(season: 12);
        var forecast = method.Fit(s_income).Forecast(horizon: 12);
        var january = forecast.Periods[0].Point;
        var total = forecast.Total();
        var (low, high) = total.GetInterval(level: 0.90);

        Assert.Equal(363.0, january);
        Assert.Equal(5029.0, total.Point);
        Assert.Equal((4939.0, 5119.0), (Math.Round(low), Math.Round(high)));
    }
}
