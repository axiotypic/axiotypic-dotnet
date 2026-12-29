// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Joint tests of mixed models whose predictor is far from zero, so that the terms of a contrast cancel.</summary>
/// <remarks>
/// Five treatments have four subjects each. A subject has an intercept of its own and up to five visits, and one visit in
/// seven is missing. Rounding decides what a dependent row looks like, so each refusal is tested with 20 responses. The
/// reference is the same model with the middle of the visits as the origin, where no terms cancel.
/// </remarks>
public sealed class DependentMixedRestrictionTests
{
    private const int Treatments = 5;

    private static readonly double[] s_subjects = [3.1, -1.4, 0.6, 2.2, -2.7, -0.8, 1.9, -3.2, 0.3, 4.0];
    private static readonly double[] s_errors =
        [0.4, -1.1, 0.9, 0.2, -0.6, 1.5, -0.3, -1.4, 0.7, 0.1, 1.2, -0.9, 0.5, -0.2, -1.7, 0.8, 1.0, -0.5, 0.3, -0.7];

    [Theory]
    [InlineData(false, 2016, 1)]
    [InlineData(false, 20_000, 1)]
    [InlineData(false, 1.7e9, 86_400)]
    [InlineData(true, 2016, 1)]
    [InlineData(true, 20_000, 1)]
    [InlineData(true, 1.7e9, 86_400)]
    public void DependentMeansAreRefused(bool kenwardRoger, double origin, double step)
    {
        // The times are years, days since 1970 and seconds since 1970. The mean of each treatment has a time of its own.
        // The sets are all means with their average, two means with a combination of them, and each mean with multiples of
        // it, one at a time.
        double[] times = [1.9, 2.2, 1.6, 2.7, 2.1];
        double[] multiples = [0.3, 0.7, 1.1, 1.7];
        List<string> answered = [];
        for (var turn = 0; turn < s_errors.Length; turn++)
        {
            var fit = Fit(turn, origin, step);
            double[][] means = [.. times.Select((time, treatment) => Mean(treatment, origin + step * (time + 0.01 * turn)))];
            double[] average = [.. Enumerable.Range(0, fit.Rank).Select(column => means.Average(row => row[column]))];
            double[][][] dependent =
            [
                [.. means, average],
                [means[0], means[1], [.. means[0].Zip(means[1], (first, second) => 0.3 * first + 0.7 * second)]],
                .. means.SelectMany(mean => multiples.Select(multiple =>
                    new[] { mean, Array.ConvertAll(mean, weight => multiple * weight) })),
            ];
            for (var set = 0; set < dependent.Length; set++)
            {
                var hypothesis = Stack(fit, dependent[set]);
                var exception = Record.Exception(() => Test(fit, kenwardRoger, hypothesis));
                if (exception is not ArgumentException { ParamName: "hypothesis" })
                {
                    answered.Add($"response {turn}, set {set}: {exception?.Message}");
                }
            }
        }

        Assert.Empty(answered);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALoadedFitRefusesTheSameRows(bool kenwardRoger)
    {
        const double Year = 2018.1;
        for (var turn = 0; turn < s_errors.Length; turn++)
        {
            var fit = Fit(turn, 2016, 1);
            using var stream = new MemoryStream();
            fit.Save(stream, includeKenwardRoger: true);
            stream.Position = 0;
            var loaded = GeneralizedLinearMixedModel.Load(stream);

            double[][] means = [Mean(0, Year), Mean(1, Year), Mean(2, Year)];
            Assert.Equal(Test(fit, kenwardRoger, Stack(fit, means)), Test(loaded, kenwardRoger, Stack(loaded, means)));
            double[] combination = [.. means[0].Zip(means[1], (first, second) => 0.3 * first + 0.7 * second)];
            Assert.Throws<ArgumentException>("hypothesis", () => Test(loaded, kenwardRoger, Stack(loaded, means[0], means[1], combination)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheErrorSuggestsAnotherOrigin(bool kenwardRoger)
    {
        var fit = Fit(0, 2016, 1);
        var hypothesis = Stack(fit, [1, 0, 0, 0, 0, 2018], [2, 0, 0, 0, 0, 4036]);
        var exception = Assert.Throws<ArgumentException>("hypothesis", () => Test(fit, kenwardRoger, hypothesis));
        Assert.Contains("Subtract an origin", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, 2016, 1, 1e-10)]
    [InlineData(false, 1.7e9, 86_400, 1e-9)]
    [InlineData(false, 1.7e9, 60, 1e-6)]
    [InlineData(true, 2016, 1, 1e-10)]
    [InlineData(true, 1.7e9, 86_400, 1e-9)]
    [InlineData(true, 1.7e9, 60, 1e-6)]
    public void TheOriginOfTheTimeDoesNotChangeATest(bool kenwardRoger, double origin, double step, double tolerance)
    {
        // For times one minute apart, the terms are about 1e8 times the standard errors. A variance calculated from the
        // coefficient covariance would have no correct digits, because it loses twice as many as a standard error does.
        for (var turn = 0; turn < s_errors.Length; turn++)
        {
            var fit = Fit(turn, origin, step);
            var centered = Fit(turn, -2, 1);
            var expected = Test(centered, kenwardRoger, Means(centered, 0));
            var actual = Test(fit, kenwardRoger, Means(fit, origin + 2 * step));
            Assert.Equal(1, actual.Statistic / expected.Statistic, tolerance);
            Assert.Equal(1, actual.Degrees / expected.Degrees, tolerance);

            var expectedMean = TestMean(centered, kenwardRoger, 0);
            var actualMean = TestMean(fit, kenwardRoger, origin + 2 * step);
            Assert.Equal(1, actualMean.Error / expectedMean.Error, tolerance);
            Assert.Equal(1, actualMean.Degrees / expectedMean.Degrees, tolerance);
        }

        static LinearHypothesis Means(MixedModelFit fit, double time) =>
            Stack(fit, [.. Enumerable.Range(0, Treatments).Select(treatment => Mean(treatment, time))]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheUnitOfAPredictorDoesNotMakeRowsDependent(bool kenwardRoger)
    {
        // The slope for a time in units of 1e-10 has a standard error 1e10 times smaller than the one for the intercept.
        var plain = Fit(3, -2, 1);
        var expected = Test(plain, kenwardRoger, Coefficients(plain));
        var fit = Fit(3, -2e10, 1e10);
        var actual = Test(fit, kenwardRoger, Coefficients(fit));
        Assert.Equal(1, actual.Statistic / expected.Statistic, 1e-10);

        static LinearHypothesis Coefficients(MixedModelFit fit) => Stack(fit, [1, 0, 0, 0, 0, 0], [0, 0, 0, 0, 0, 1]);
    }

    [Fact]
    public void AnEstimateWhoseVarianceOverflowsFails()
    {
        var fit = Fit(0, -2, 1);
        var error = Assert.Throws<OverflowException>(() => fit.Estimate(Contrast.Linear(fit.Schema, [1e160, 0, 0, 0, 0, 0])));
        Assert.Equal("Contrast covariance overflowed.", error.Message);
    }

    private static (double Statistic, double Degrees) Test(MixedModelFit fit, bool kenwardRoger, LinearHypothesis hypothesis)
    {
        if (kenwardRoger)
        {
            var adjusted = fit.KenwardRoger.WaldTest(hypothesis);
            return (adjusted.Statistic, adjusted.DenominatorDegreesOfFreedom);
        }

        var test = fit.WaldTest(hypothesis);
        return (test.Statistic, test.DenominatorDegreesOfFreedom);
    }

    private static (double Error, double Degrees) TestMean(MixedModelFit fit, bool kenwardRoger, double time)
    {
        var hypothesis = Stack(fit, Mean(1, time));
        if (kenwardRoger)
        {
            var adjusted = fit.KenwardRoger.TTest(hypothesis);
            return (adjusted.StandardError, adjusted.DegreesOfFreedom);
        }

        var test = fit.TTest(hypothesis);
        return (test.StandardError, test.DegreesOfFreedom);
    }

    private static MixedModelFit Fit(int turn, double origin, double step)
    {
        const int Subjects = 4 * Treatments;
        const int Visits = 5;
        int[] rows = [.. Enumerable.Range(0, Subjects * Visits).Where(row => row % 7 != 3)];
        int[] subjects = Array.ConvertAll(rows, row => row / Visits);
        double[] response = [.. rows.Select(row => 10 + s_subjects[row / Visits % s_subjects.Length] + 0.3 * (row % Visits)
            + s_errors[(row + turn) % s_errors.Length])];
        var design = new DesignMatrixBuilder().Intercept()
            .Categorical<int>("treatment", Array.ConvertAll(subjects, subject => subject % Treatments), [.. Enumerable.Range(0, Treatments)])
            .Continuous<double>("time", Array.ConvertAll(rows, row => origin + step * (row % Visits))).Build();
        var specification = new RegressionSpec(design, Response.Gaussian(response), Link.Identity)
            .WithVarying(GroupIndex.Create(Series.Create<int>(subjects, name: "subject"), [.. Enumerable.Range(0, Subjects)]),
                new DesignMatrixBuilder(rows.Length).Intercept().Build());
        return GeneralizedLinearMixedModel.Fit(specification).GetFitOrThrow();
    }

    // The first treatment has no column of its own.
    private static double[] Mean(int treatment, double time)
    {
        var weights = new double[Treatments + 1];
        weights[0] = 1;
        weights[treatment] = 1;
        weights[^1] = time;
        return weights;
    }

    private static LinearHypothesis Stack(MixedModelFit fit, params double[][] rows) =>
        Contrast.Stack([.. rows.Select(row => Contrast.Linear(fit.Schema, row))]).EqualTo();
}
