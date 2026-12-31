// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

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
        Assert.False(value.TryGetInterval(0.9, out var interval));
        Assert.Equal((double.NaN, double.NaN), interval);
    }

    [Fact]
    public void AZeroStandardErrorGivesARangeOfNoWidth()
    {
        var value = ForecastValue.FromStudentT(3, 0, 5);

        Assert.True(value.TryGetInterval(0.9, out var interval));
        Assert.Equal((3.0, 3.0), interval);
        Assert.Equal(value.GetInterval(0.9), interval);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    [InlineData(90.0)]
    [InlineData(double.NaN)]
    public void ALevelMustBeBetweenZeroAndOne(double level)
    {
        ForecastValue[] values = [ForecastValue.FromPoint(3), ForecastValue.FromStudentT(3, 1, 5)];
        foreach (var value in values)
        {
            Assert.Throws<ArgumentOutOfRangeException>(nameof(level), () => value.GetInterval(level));
            Assert.Throws<ArgumentOutOfRangeException>(nameof(level), () => value.TryGetInterval(level, out _));
        }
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
    public void TheRangesOfAForecastDoNotDependOnWhichWereReadBefore()
    {
        double[] levels = [0.9, 0.5, 1e-12, 0.2, 0.9, 0.95];
        var forecast = Fit();
        var expected = levels.Select(level => Fit().Periods.Select(period => period.GetInterval(level)).ToArray()).ToArray();
        Assert.Equal(5, expected.Select(ranges => ranges[0]).Distinct().Count());

        for (var l = 0; l < levels.Length; l++)
        {
            Assert.Equal(expected[l], forecast.Periods.Select(period => period.GetInterval(levels[l])));
        }

        // Several threads can read one forecast.
        Parallel.For(0, 20_000, i =>
            Assert.Equal(expected[i % 6][i % 4], forecast.Periods[i % 4].GetInterval(levels[i % 6])));

        static Forecast Fit() => Forecasters.LastSeason(2).Fit([3.0, 5, 4, 8, 6, 9, 5, 11]).Forecast(4);
    }

    [Fact]
    public void AForecastCopiesItsPeriodsAndKeepsItsTotal()
    {
        ForecastValue[] periods = [ForecastValue.FromPoint(1), ForecastValue.FromPoint(2)];
        var total = ForecastValue.FromPoint(3);
        var forecast = new Forecast(periods, total);
        periods[0] = ForecastValue.FromPoint(9);

        Assert.Equal(1.0, forecast.Periods[0].Point);
        Assert.Equal(2, forecast.Horizon);
        Assert.Same(total, forecast.Total);
    }

    [Fact]
    public void AForecastCannotBeChangedThroughItsPeriods()
    {
        var forecast = Forecasters.LastValue().Fit([1, 2, 2]).Forecast(2);
        var other = ForecastValue.FromPoint(200);

        // A read-only wrapper can still give out the array that it wraps, as its SyncRoot.
        if (forecast.Periods is System.Collections.ICollection collection)
        {
            Assert.Throws<NotSupportedException>(() => collection.SyncRoot);
        }

        if (forecast.Periods is IList<ForecastValue> list)
        {
            Assert.Throws<NotSupportedException>(() => list[0] = other);
        }

        Assert.IsNotType<ForecastValue[]>(forecast.Periods);
        Assert.Equal(2.0, forecast.Periods[0].Point);
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e-20)]
    [InlineData(1e-9)]
    [InlineData(0.01)]
    [InlineData(0.4)]
    public void ASmallLevelKeepsItsWidth(double level)
    {
        // With one degree of freedom the reach is tan(pi * level / 2). Near zero, the normal one is level * sqrt(pi / 2),
        // less a part that is smaller by level squared.
        var (lower, upper) = ForecastValue.FromStudentT(0, 1, 1).GetInterval(level);
        var expected = Math.Tan(0.5 * Math.PI * level);

        Assert.Equal(1.0, upper / expected, 1e-13);
        Assert.Equal(-upper, lower);
        if (level < 1e-7)
        {
            var normal = ForecastValue.FromStudentT(0, 1, double.PositiveInfinity).GetInterval(level).Upper;
            Assert.Equal(1.0, normal / (level * Math.Sqrt(0.5 * Math.PI)), 1e-13);
        }
    }

    [Fact]
    public void ALargeStandardErrorWithFewDegreesOfFreedomKeepsASmallRange()
    {
        // The density of t at zero is about 0.05 here, so half its inverse times the standard error is too large.
        var (_, upper) = ForecastValue.FromStudentT(0, 1e308, 0.01).GetInterval(1e-12);

        Assert.InRange(upper, 0.9e297, 1.1e297);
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
    public void AForecastMustFitInOneArray()
    {
        var method = new FunctionForecaster("Unused", (_, _) => throw new InvalidOperationException());

        Assert.Throws<OverflowException>(() => method.Fit([1]).Forecast(int.MaxValue));
    }

    [Fact]
    public void AMethodMustReturnAModelAndAForecast()
    {
        var method = new FunctionForecaster("No forecast", (_, _) => null!);

        Assert.Throws<InvalidOperationException>(() => new MissingModel().Fit([1]));
        Assert.Throws<InvalidOperationException>(() => method.Fit([1]).Forecast(1));
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(double.NaN, 1)]
    [InlineData(1, double.NaN)]
    public void ACustomRangeNeedsBothEndsInOrderOrNeither(double lower, double upper)
    {
        var value = new CustomRange(lower, upper);

        Assert.Throws<InvalidOperationException>(() => value.GetInterval(0.9));
        Assert.Throws<InvalidOperationException>(() => value.TryGetInterval(0.9, out _));
        Assert.Contains("Could not calculate", new Forecast([value], value).ToString(), StringComparison.Ordinal);
    }

    private sealed class MissingModel() : Forecaster("No model")
    {
        protected override ForecastModel FitCore(ReadOnlySpan<double> history) => null!;
    }

    private sealed class CustomRange(double lower, double upper) : ForecastValue(1)
    {
        protected override (double Lower, double Upper) GetIntervalCore(double level) => (lower, upper);
    }

    [Fact]
    public void AMethodNeedsAName()
    {
        Assert.Throws<ArgumentException>("name", () => new FunctionForecaster(" ", (_, _) => null!));
    }
}
