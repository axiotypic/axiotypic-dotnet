// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Joint tests in models whose predictor is far from zero, so that the terms of a contrast cancel.</summary>
/// <remarks>
/// Four groups have five rows each, for the years 2016 to 2020. Rounding decides what a dependent row looks like, and it
/// differs between processors. Each test therefore uses every rotation of the counts. The expected statistics come from
/// Newton's method in mpmath with 40 significant digits, on the same model with 2018 subtracted from the year.
/// </remarks>
public sealed class DependentRestrictionTests
{
    private const double Middle = 2018;

    private static readonly int[] s_counts = [8, 4, 3, 5, 3, 9, 6, 5, 7, 4, 9, 9, 2, 9, 8, 6, 5, 2, 9, 2];

    [Theory]
    [InlineData("poisson")]
    [InlineData("binomial")]
    [InlineData("gaussian")]
    public void EachGroupAgainstTheMeanOfAllIsRefused(string family) =>
        RefusesEveryRotation(family, intercept: false, AgainstMean);

    [Theory]
    [InlineData("poisson")]
    [InlineData("binomial")]
    [InlineData("gaussian")]
    public void GroupMeansWithTheirAverageAreRefused(string family) => RefusesEveryRotation(family, intercept: true,
        schema => WithAverage(schema, Middle, Middle, Middle, Middle));

    [Theory]
    [InlineData("poisson")]
    [InlineData("binomial")]
    [InlineData("gaussian")]
    public void MeansInDifferentYearsWithTheirAverageAreRefused(string family)
    {
        // The average of these years is rounded by one unit in its last place, 2.3e-13. A Gaussian fit subtracts the mean
        // year without rounding, so it can see that difference.
        RefusesEveryRotation(family, intercept: true, schema => WithAverage(schema, 2016.1, 2017.7, 2018.4, 2019.3));
    }

    [Theory]
    [InlineData("poisson")]
    [InlineData("binomial")]
    [InlineData("gaussian")]
    public void TwoMeansWithTheirDifferenceAreRefused(string family)
    {
        // The terms of the means cancel and those of the difference do not. The difference has the rounding of the means,
        // which a limit from its own terms would not allow for.
        RefusesEveryRotation(family, intercept: true, schema => Contrast.Stack(
            Contrast.Linear(schema, Mean(0, Middle)),
            Contrast.Linear(schema, Mean(1, Middle)),
            Contrast.Linear(schema, [0, 1, 0, 0, 0])));
    }

    [Fact]
    public void TheErrorSuggestsAnotherOrigin()
    {
        var fit = Fit("poisson", intercept: false, turn: 0);
        var exception = Assert.Throws<ArgumentException>("hypothesis", () => fit.WaldTest(AgainstMean(fit.Schema).EqualTo()));
        Assert.Contains("Subtract an origin", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("poisson", 4.416536538022885, 0.21985695566075747)]
    [InlineData("binomial", 8.6024496722237525, 0.035071250022673758)]
    public void AnyThreeGroupsAgainstTheMeanOfAllGiveTheSameTest(string family, double statistic, double pValue)
    {
        var fit = Fit(family, intercept: false, turn: 0);
        var all = AgainstMean(fit.Schema);
        for (var omitted = 0; omitted < all.RowCount; omitted++)
        {
            var others = Enumerable.Range(0, all.RowCount).Where(row => row != omitted).Select(row => all.RowSpan(row).ToArray());
            var test = fit.WaldTest(Stack(fit.Schema, [.. others]).EqualTo());

            // The terms are about 1e4 times the standard errors, which leaves about 12 digits.
            Assert.Equal(1, test.Statistic / statistic, 1e-9);
            Assert.Equal(1, test.PValue / pValue, 1e-9);
        }
    }

    [Theory]
    [InlineData("poisson", 2016, 1, 351.91207476437233)]
    [InlineData("binomial", 2016, 1, 9.0145338155353226)]
    [InlineData("poisson", 1.7e9, 60, 351.91207476437233)]
    [InlineData("binomial", 1.7e9, 60, 9.0145338155353226)]
    public void IndependentMeansAreTestedInAnyUnits(string family, double origin, double step, double statistic)
    {
        // Neither the origin and unit of the time nor the size of a row changes the test. The last two cases use Unix
        // seconds, one minute apart. The terms are then about 1e8 times the standard errors, which leaves about 8 digits.
        var fit = Fit(family, intercept: true, turn: 0, origin, step);
        double[] units = [1e-100, 1, 1e100, 1e-3];
        double[][] rows = [.. units.Select((unit, group) =>
            Mean(group, origin + 2 * step).Select(weight => weight * unit).ToArray())];
        var test = fit.WaldTest(Stack(fit.Schema, rows).EqualTo());
        Assert.Equal(1, test.Statistic / statistic, 1e-6);
    }

    [Fact]
    public void ADependentSetWithALargeDiagonalIsRefused()
    {
        // The first and last columns of these rows are equal, so at most 15 of the 16 rows are independent. Yet each
        // diagonal of the triangular factor is above the limit. Kahan's matrix is the best-known example of this.
        const int Size = 16;
        var fit = Identity(Size, "gaussian", [.. Enumerable.Repeat(1.0, Size + 1)]);
        double[][] rows = [.. Enumerable.Range(0, Size).Select(row =>
        {
            var weights = new double[Size];
            for (var column = 0; column < row; column++)
            {
                weights[column] = Math.ScaleB(-0.75, -column);
            }

            weights[row] = Math.ScaleB(1, -row);
            weights[^1] = weights[0];
            return weights;
        })];

        var exception = Assert.Throws<ArgumentException>("hypothesis", () => fit.WaldTest(Stack(fit.Schema, rows).EqualTo()));
        Assert.Contains("independent contrast rows", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("gaussian", 1.0)]
    [InlineData("gaussian", 1.3e308)]
    [InlineData("gaussian", 1e-310)]
    [InlineData("poisson", 1.0)]
    [InlineData("poisson", 1e308)]
    [InlineData("poisson", 1e-310)]
    public void RowsNearTheLimitsOfADoubleGiveTheSameTest(string family, double unit)
    {
        // The coefficients are independent, with standard errors of one. The estimates are one in the Gaussian fit and zero
        // in the Poisson fit. For the largest units, the terms of a row add up to more than a double can hold.
        var fit = Identity(2, family, [1, 1, 1]);
        var test = family == "gaussian"
            ? fit.WaldTest(Stack(fit.Schema, [unit, 0], [0, 1]).EqualTo())
            : fit.WaldTest(Stack(fit.Schema, [unit, unit], [1, -1]).EqualTo([unit, 0]));
        Assert.Equal(family == "gaussian" ? 1 : 0.5, test.Statistic, 1e-12);
    }

    [Fact]
    public void TermsBelowTheRangeOfADoubleDoNotStopTheTest()
    {
        // The residual standard deviation is the smallest positive double, and the estimates are zero.
        var design = new DesignMatrixBuilder().Continuous<double>("a", [1, 0, 0]).Continuous<double>("b", [2, 1, 0]).Build();
        var fit = GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Gaussian([0, 0, double.Epsilon]), Link.Identity)).GetFitOrThrow();
        Assert.Equal(0, fit.WaldTest(Stack(fit.Schema, [-0.18, 0.4], [1, 2]).EqualTo()).Statistic);
    }

    // An indicator for each of the first rows, and one row of zeros.
    private static RegressionFit Identity(int size, string family, double[] response)
    {
        var builder = new DesignMatrixBuilder();
        for (var column = 0; column < size; column++)
        {
            builder.Continuous($"x{column}", Enumerable.Range(0, size + 1).Select(row => row == column ? 1.0 : 0).ToArray());
        }

        var design = builder.Build();
        return GeneralizedLinearModel.Fit(family == "poisson"
            ? new RegressionSpec(design, Response.Poisson(Array.ConvertAll(response, value => (int)value)), Link.Log)
            : new RegressionSpec(design, Response.Gaussian(response), Link.Identity)).GetFitOrThrow();
    }

    private static void RefusesEveryRotation(string family, bool intercept, Func<DesignSchema, Contrast> restrictions)
    {
        List<string> answered = [];
        for (var turn = 0; turn < s_counts.Length; turn++)
        {
            var fit = Fit(family, intercept, turn);
            var hypothesis = restrictions(fit.Schema).EqualTo();
            try
            {
                answered.Add($"rotation {turn}: {fit.WaldTest(hypothesis)}");
            }
            catch (ArgumentException exception) when (exception.Message.Contains("independent contrast rows", StringComparison.Ordinal))
            {
                // This is the refusal that the test expects.
            }
        }

        Assert.Empty(answered);
    }

    private static RegressionFit Fit(string family, bool intercept, int turn, double origin = 2016, double step = 1)
    {
        int[] counts = [.. s_counts[turn..], .. s_counts[..turn]];
        var groups = counts.Select((_, i) => i / 5).ToArray();
        var builder = new DesignMatrixBuilder();
        if (intercept)
        {
            builder.Intercept();
        }

        var design = builder.Categorical<int>("group", groups, [0, 1, 2, 3], intercept ? null : Coding.Indicators())
            .Continuous<double>("time", counts.Select((_, i) => origin + step * (i % 5)).ToArray()).Build();
        return GeneralizedLinearModel.Fit(family switch
        {
            "poisson" => new RegressionSpec(design, Response.Poisson(counts), Link.Log),
            "binomial" => new RegressionSpec(design, Response.Binomial(counts, 12), Link.Logit),
            _ => new RegressionSpec(design, Response.Gaussian(counts.Select(count => (double)count).ToArray()), Link.Identity),
        }).GetFitOrThrow();
    }

    // The four rows add up to zero.
    private static Contrast AgainstMean(DesignSchema schema) => Stack(schema,
        [0.75, -0.25, -0.25, -0.25, 0],
        [-0.25, 0.75, -0.25, -0.25, 0],
        [-0.25, -0.25, 0.75, -0.25, 0],
        [-0.25, -0.25, -0.25, 0.75, 0]);

    private static Contrast WithAverage(DesignSchema schema, params double[] years)
    {
        double[][] means = [.. years.Select((year, group) => Mean(group, year))];
        double[] average = [.. Enumerable.Range(0, 5).Select(column => means.Average(row => row[column]))];
        return Stack(schema, [.. means, average]);
    }

    // The mean of a group in a design with an intercept, where the first group has no column.
    private static double[] Mean(int group, double time) =>
        [1, group == 1 ? 1 : 0, group == 2 ? 1 : 0, group == 3 ? 1 : 0, time];

    private static Contrast Stack(DesignSchema schema, params double[][] rows) =>
        Contrast.Stack([.. rows.Select(row => Contrast.Linear(schema, row))]);
}
