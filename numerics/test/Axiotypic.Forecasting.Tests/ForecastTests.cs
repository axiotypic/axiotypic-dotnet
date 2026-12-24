// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Forecasting;

public sealed class ForecastTests
{
    [Fact]
    public void AnInfiniteNumberOfDegreesOfFreedomGivesANormalRange()
    {
        // 1.959964 is the 97.5% point of the standard normal distribution, from a printed table.
        var (lower, upper) = ForecastValue.FromStudentT(100, 10, double.PositiveInfinity).GetInterval(0.95);

        Assert.Equal(100 - 19.59964, lower, 1e-5);
        Assert.Equal(100 + 19.59964, upper, 1e-5);
    }

    [Fact]
    public void ASingleNumberHasNoRange()
    {
        var value = ForecastValue.FromPoint(3);

        Assert.Equal(3.0, value.Point);
        Assert.Equal((double.NaN, double.NaN), value.GetInterval(0.9));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    [InlineData(90.0)]
    [InlineData(double.NaN)]
    public void ALevelMustBeBetweenZeroAndOne(double level)
    {
        Assert.Throws<ArgumentOutOfRangeException>(nameof(level), () => ForecastValue.FromPoint(3).GetInterval(level));
    }

    [Fact]
    public void AValueMustBeFinite()
    {
        Assert.Throws<ArgumentOutOfRangeException>("point", () => ForecastValue.FromPoint(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("point", () => ForecastValue.FromStudentT(double.PositiveInfinity, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("standardError", () => ForecastValue.FromStudentT(0, -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("standardError", () => ForecastValue.FromStudentT(0, double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>("degreesOfFreedom", () => ForecastValue.FromStudentT(0, 1, 0));
    }

    [Fact]
    public void AForecastCopiesItsPeriods()
    {
        ForecastValue[] periods = [ForecastValue.FromPoint(1), ForecastValue.FromPoint(2)];
        var forecast = new Forecast(periods, ForecastValue.FromPoint(3));
        periods[0] = ForecastValue.FromPoint(9);

        Assert.Equal(1.0, forecast.Periods[0].Point);
        Assert.Equal(2, forecast.Horizon);
        Assert.Equal(3.0, forecast.Total().Point);
    }

    [Fact]
    public void AForecastNeedsPeriodsAndATotal()
    {
        var one = ForecastValue.FromPoint(1);

        Assert.Throws<ArgumentException>("periods", () => new Forecast([], one));
        Assert.Throws<ArgumentException>("periods", () => new Forecast([one, null!], one));
        Assert.Throws<ArgumentNullException>("periods", () => new Forecast(null!, one));
        Assert.Throws<ArgumentNullException>("total", () => new Forecast([one], null!));
    }

    [Fact]
    public void AModelMustForecastThePeriodsItWasAskedFor()
    {
        var method = new FunctionForecaster("Too short", (_, _) => FunctionForecaster.Points([1]));

        Assert.Throws<InvalidOperationException>(() => method.Fit([1, 2]).Forecast(2));
    }

    [Fact]
    public void AMethodNeedsAName()
    {
        Assert.Throws<ArgumentException>("name", () => new FunctionForecaster(" ", (_, _) => null!));
    }
}
