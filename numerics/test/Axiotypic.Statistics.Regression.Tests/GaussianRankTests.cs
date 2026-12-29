// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Gaussian fits of designs in which a column is a combination of others apart from rounding.</summary>
/// <remarks>
/// https://github.com/axiotypic/axiotypic-dotnet/issues/348 lists the designs. With an intercept, the solver subtracts an origin
/// from a predictor whose values are close together. That can hide the combination from its own rank check.
/// </remarks>
public sealed class GaussianRankTests
{
    private const double UnixMilliseconds = 1_766_000_000_000;
    private const double Ticks = 6.39e17;

    [Theory]
    [InlineData("milliseconds and seconds", "seconds")]
    [InlineData("seconds and seconds elapsed", "elapsed")]
    [InlineData("Celsius and Kelvin", "kelvin")]
    [InlineData("four shares", "share 4")]
    [InlineData("total of a thousand shares", "total")]
    public void AColumnThatRepeatsOthersIsRefusedAndNamed(string name, string column)
    {
        foreach (var rows in new[] { 10, 100, 1000 })
        {
            for (var seed = 1UL; seed <= 20; seed++)
            {
                var random = new Philox(seed);
                var result = FitNoise(Dependent(name, rows, random), random);
                Assert.Equal(column, Assert.IsType<RankDeficient>(result.Value).AliasedColumn?.DisplayName);
            }
        }
    }

    [Theory]
    [InlineData(1_000, "clock")]
    [InlineData(100_000, null)]
    public void AClockThatAddsUpItsStepsIsRefused(int rows, string? column)
    {
        // Apart from the rounding of each addition, the clock is a tenth of the row number. Over 100,000 rows that rounding
        // is more than the tolerance, so the rule misses it. The solver allows for more rounding if there are more rows.
        var clock = new double[rows];
        for (var i = 1; i < rows; i++)
        {
            clock[i] = clock[i - 1] + 0.1;
        }

        var design = Build(("row", Fill(rows, i => i)), ("clock", clock));
        Assert.Equal(column is null, DesignRank.Find(design).AliasedColumns.Count == 0);
        var refused = Assert.IsType<RankDeficient>(FitNoise(design, new Philox(1)).Value);
        Assert.Equal(column, refused.AliasedColumn?.DisplayName);
    }

    [Theory]
    [InlineData(UnixMilliseconds, 60_000)]
    [InlineData(Ticks, 10_000_000)]
    public void TimeStampsOverAShortSpanFit(double origin, int span)
    {
        // Unix milliseconds within one minute, and .NET ticks within one second.
        foreach (var rows in new[] { 10, 100, 1000 })
        {
            var random = new Philox(3);
            var elapsed = Fill(rows, _ => 128 * Math.Round(random.NextInt32(0, span) / 128.0));
            var y = Fill(rows, i => 5 + 2 * elapsed[i] / span + random.NextDouble());
            var fit = Fit(Build(("time", [.. elapsed.Select(value => origin + value)])), y).GetFitOrThrow();
            var expected = Fit(Build(("time", elapsed)), y).GetFitOrThrow();
            Assert.Equal(1, fit.Coefficients[1] / expected.Coefficients[1], 1e-9);
            Assert.Equal(1, fit.GetCoefficientTest(1).StandardError / expected.GetCoefficientTest(1).StandardError, 1e-9);
        }
    }

    [Fact]
    public void AYearWithItsSquareAndCubeFits()
    {
        var year = Fill(60, i => 1960 + i);
        var design = Build(("year", year), ("square", Array.ConvertAll(year, value => value * value)),
            ("cube", Array.ConvertAll(year, value => value * value * value)));
        Assert.Equal(4, FitNoise(design, new Philox(5)).GetFitOrThrow().Rank);
    }

    [Fact]
    public void TicksWithinTenMillisecondsFitAfterSubtractingTheFirst()
    {
        var random = new Philox(7);
        var time = Fill(200, _ => Ticks + 128 * random.NextInt32(0, 100_000 / 128));
        var y = Fill(200, i => 2 * (time[i] - time[0]) / 1e5 + 0.1 * random.NextDouble());
        var refused = Fit(Build(("time", time)), y);
        Assert.Equal("time", Assert.IsType<RankDeficient>(refused.Value).AliasedColumn?.DisplayName);
        Assert.Contains("subtract the first value", Assert.Throws<InvalidOperationException>(refused.GetFitOrThrow).Message,
            StringComparison.Ordinal);

        var fit = Fit(Build(("time", [.. time.Select(value => value - time[0])])), y).GetFitOrThrow();
        Assert.Equal(2, 1e5 * fit.Coefficients[1], 0.05);
    }

    [Fact]
    public void ADurationFitsWhereAnEndTimeIsRefused()
    {
        // Unix microseconds. The durations are about 100 microseconds, with a standard deviation of 29.
        var random = new Philox(4);
        var start = Fill(200, _ => 1.766e15 + random.NextInt32(0, 60_000_000));
        var duration = Fill(200, _ => random.NextInt32(50, 150));
        var end = Fill(200, i => start[i] + duration[i]);
        var refused = Assert.IsType<RankDeficient>(FitNoise(Build(("start", start), ("end", end)), random).Value);
        Assert.Equal("end", refused.AliasedColumn?.DisplayName);
        Assert.IsType<GaussianFit>(FitNoise(Build(("start", start), ("duration", duration)), random).Value);
    }

    [Fact]
    public void TheNamedColumnCanFollowTheOneToChange()
    {
        // The time varies just enough. The predictor partly follows it, and a large multiple of the time cancels in that part.
        var predictor = Fill(12, i => i + i * 7 % 5);
        var refused = FitNoise(Build(("time", Fill(12, i => 1e13 + i)), ("x", predictor)), new Philox(1));
        Assert.Equal("x", Assert.IsType<RankDeficient>(refused.Value).AliasedColumn?.DisplayName);
        Assert.Contains("or a column before it", Assert.Throws<InvalidOperationException>(refused.GetFitOrThrow).Message,
            StringComparison.Ordinal);
        Assert.IsType<GaussianFit>(FitNoise(Build(("time", Fill(12, i => i)), ("x", predictor)), new Philox(1)).Value);
    }

    [Fact]
    public void TheMessageNamesTheColumnAndSaysWhatToDo()
    {
        var x = Fill(5, i => i);
        var result = Fit(Build(("x", x), ("copy", x)), [1, 3, 2, 5, 4]);
        var column = Assert.IsType<RankDeficient>(result.Value).AliasedColumn;
        Assert.Equal(2, column?.Index);
        var message = Assert.Throws<InvalidOperationException>(result.GetFitOrThrow).Message;
        Assert.Contains("the column 'copy' is", message, StringComparison.Ordinal);
        Assert.Contains("remove it", message, StringComparison.Ordinal);
        Assert.Contains("use a duration", message, StringComparison.Ordinal);
    }

    [Fact]
    public void NoColumnIsNamedForAWideDesignOrACountModel()
    {
        double[] x = [1, 2, 4];
        var wide = Build(("x", x), ("copy", x), ("other", [3, 1, 2]));
        Assert.Null(Assert.IsType<RankDeficient>(Fit(wide, [1, 3, 2]).Value).AliasedColumn);

        var aliased = Build(("x", x), ("copy", x));
        var counts = GeneralizedLinearModel.FitPoisson(new RegressionSpec(aliased, Response.Poisson([1, 3, 2]), Link.Log));
        Assert.Null(Assert.IsType<RankDeficient>(counts.Value).AliasedColumn);
    }

    [Theory]
    [InlineData(1.5e308)]
    [InlineData(-1.5e308)]
    [InlineData(5e-324)]
    [InlineData(0)]
    public void AConstantAtTheLimitsOfADoubleIsNamed(double value)
    {
        // The size of the constant is outside the range of a double, or loses its digits.
        var design = Build(("constant", Fill(9, _ => value)), ("x", Fill(9, i => i)));
        var refused = Assert.IsType<RankDeficient>(FitNoise(design, new Philox(1)).Value);
        Assert.Equal("constant", refused.AliasedColumn?.DisplayName);
    }

    [Fact]
    public void TheUnitsOfAPredictorDoNotChangeTheAnswer()
    {
        var random = new Philox(9);
        var x = Fill(50, _ => 273.15 + 0.01 * random.NextInt32(-1000, 3000));
        foreach (var power in new[] { -1000, 0, 1000 })
        {
            double[] scaled = [.. x.Select(value => Math.ScaleB(value, power))];
            double[] shifted = [.. x.Select(value => value - 273.15)];
            var refused = Assert.IsType<RankDeficient>(FitNoise(Build(("a", scaled), ("b", shifted)), random).Value);
            Assert.Equal("b", refused.AliasedColumn?.DisplayName);
            Assert.IsType<GaussianFit>(FitNoise(Build(("a", scaled)), random).Value);
        }
    }

    [Fact]
    public void TheFactorsOfTheSolverGiveTheAnswerOfTheRuleOnTheRows()
    {
        // Half of these designs have a noisy copy of another column. Rounding can decide a copy within 5% of the limit.
        var random = new Philox(77);
        int independent = 0, dependent = 0;
        for (var trial = 0; trial < 3000; trial++)
        {
            var rows = random.NextInt32(6, 60);
            var builder = new DesignMatrixBuilder();
            if (random.NextDouble() < 0.7)
            {
                builder.Intercept();
            }

            var columns = new List<double[]>();
            var count = random.NextInt32(1, 6);
            for (var j = 0; j < count; j++)
            {
                double[] values;
                if (j > 0 && random.NextDouble() < 0.4)
                {
                    var (source, scale) = (columns[random.NextInt32(0, j)], Power(-3, 3));
                    var (shift, noise) = (random.NextDouble() < 0.5 ? 0 : 273.15 * scale, Power(-17, -9));
                    values = Fill(rows, i => scale * source[i] * (1 + noise * (random.NextDouble() - 0.5)) + shift);
                }
                else
                {
                    var (origin, scale) = (random.NextDouble() < 0.5 ? 0 : Power(-2, 16), Power(-6, 6));
                    values = Fill(rows, _ => origin + scale * random.NextDouble());
                }

                columns.Add(values);
                builder.Continuous($"x{j}", values);
            }

            var design = builder.Build();
            var expected = FirstAliased(design, 0.95e-13);
            if (expected != FirstAliased(design, 1.05e-13))
            {
                continue;
            }

            var result = FitNoise(design, random).Value;
            Assert.Equal(expected, result is RankDeficient { AliasedColumn: { } column } ? column.Index : -1);
            Assert.Equal(expected < 0, result is GaussianFit);
            independent += expected < 0 ? 1 : 0;
            dependent += expected < 0 ? 0 : 1;
        }

        Assert.InRange(independent, 1000, 3000);
        Assert.InRange(dependent, 1000, 3000);

        double Power(double low, double high) => Math.Pow(10, low + (high - low) * random.NextDouble());
    }

    [Fact]
    public void ASmallerToleranceOfFitEstimableKeepsColumnsThatFitGaussianRefuses()
    {
        // The times of ADurationFitsWhereAnEndTimeIsRefused. The coefficient of the end time is that of the duration.
        var random = new Philox(4);
        var start = Fill(200, _ => 1.766e15 + random.NextInt32(0, 60_000_000));
        var duration = Fill(200, _ => random.NextInt32(50, 150));
        var y = Fill(200, i => 0.02 * duration[i] + random.NextDouble());
        var design = Build(("start", start), ("end", Fill(200, i => start[i] + duration[i])));
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity);
        Assert.IsType<RankDeficient>(GeneralizedLinearModel.FitGaussian(spec).Value);

        var fit = GeneralizedLinearModel.FitEstimable(spec, 1e-15).GetFitOrThrow();
        Assert.Empty(fit.DesignRank.AliasedColumns);
        var actual = fit.Estimate(Contrast.ForColumn(design.Schema.Columns[2]))[0];
        var expected = Fit(Build(("start", start), ("duration", duration)), y).GetFitOrThrow().GetCoefficientTest(2);
        Assert.Equal(1, actual.Estimate / expected.Estimate, 1e-3);
        Assert.Equal(1, actual.StandardError / expected.StandardError, 1e-3);
    }

    [Fact]
    public void AMixedModelNamesTheColumnOfItsFixedEffects()
    {
        var random = new Philox(6);
        var spec = new RegressionSpec(Dependent("milliseconds and seconds", 40, random),
            Response.Gaussian(Fill(40, _ => random.NextDouble())), Link.Identity);
        var groups = GroupIndex.Create(Series.Create([.. Enumerable.Range(0, 40).Select(i => i % 5)], name: "school"), [0, 1, 2, 3, 4]);
        var result = GeneralizedLinearMixedModel.Fit(spec.WithVarying(groups, new DesignMatrixBuilder(40).Intercept().Build()));
        Assert.Equal("seconds", Assert.IsType<RankDeficient>(result.Value).AliasedColumn?.DisplayName);
    }

    [Fact]
    public void APairsBootstrapRefusesASampleThatOnlyRoundingKeepsIndependent()
    {
        // Without the first row, the predictor hardly varies for its size. That happens in about 36% of the samples.
        double[] x = [0, .. Enumerable.Range(0, 40).Select(i => 1e15 + (i % 2 == 0 ? 1 : -1))];
        double[] y = [0, .. Enumerable.Range(0, 40).Select(i => i % 2 == 0 ? 1.06 : -0.94)];
        var fit = Fit(Build(("x", x)), y).GetFitOrThrow();
        var result = PairsBootstrap.ConfidenceIntervals(fit, 999, 8, cancellationToken: TestContext.Current.CancellationToken);
        Assert.InRange(result.Failed, 300, 430);
        Assert.Equal(result.Failed, result.Replicates.Count(replicate => replicate.Status == FitStatus.RankDeficient));
    }

    // Returns the position of the first column that the rule on the rows finds, or -1.
    private static int FirstAliased(DesignMatrix design, double tolerance) =>
        DesignRank.Find(design, tolerance).AliasedColumns is [var first, ..] ? first.Index : -1;

    private static DesignMatrix Dependent(string name, int rows, Philox random)
    {
        switch (name)
        {
            case "milliseconds and seconds":
                var milliseconds = Fill(rows, _ => UnixMilliseconds + random.NextInt32(0, 3_600_000));
                return Build(("milliseconds", milliseconds), ("seconds", [.. milliseconds.Select(value => value / 1000)]));
            case "seconds and seconds elapsed":
                var seconds = Fill(rows, _ => (UnixMilliseconds + random.NextInt32(0, 3_600_000)) / 1000);
                return Build(("seconds", seconds), ("elapsed", [.. seconds.Select(value => value - seconds[0])]));
            case "Celsius and Kelvin":
                var celsius = Fill(rows, _ => 0.1 * random.NextInt32(150, 250));
                return Build(("celsius", celsius), ("kelvin", [.. celsius.Select(value => value + 273.15)]));
            case "four shares":
                var parts = Enumerable.Range(0, 4).Select(_ => Fill(rows, _ => 1 + 0.01 * random.NextDouble())).ToArray();
                return Build([.. parts.Select((part, k) => ($"share {k + 1}", Fill(rows, i => part[i] / parts.Sum(other => other[i]))))]);
            default:
                return Build(("x", Fill(rows, _ => random.NextDouble())), ("total", Fill(rows, _ =>
                {
                    var shares = Fill(1000, _ => random.NextDouble());
                    var sum = shares.Sum();
                    return shares.Sum(share => share / sum);
                })));
        }
    }

    private static DesignMatrix Build(params (string Name, double[] Values)[] columns)
    {
        var builder = new DesignMatrixBuilder().Intercept();
        foreach (var (name, values) in columns)
        {
            builder.Continuous(name, values);
        }

        return builder.Build();
    }

    private static double[] Fill(int count, Func<int, double> value) => [.. Enumerable.Range(0, count).Select(value)];

    private static FitResult<GaussianFit> FitNoise(DesignMatrix design, Philox random) =>
        Fit(design, Fill(design.RowCount, _ => random.NextDouble()));

    private static FitResult<GaussianFit> Fit(DesignMatrix design, double[] y) =>
        GeneralizedLinearModel.FitGaussian(new RegressionSpec(design, Response.Gaussian(y), Link.Identity));
}
