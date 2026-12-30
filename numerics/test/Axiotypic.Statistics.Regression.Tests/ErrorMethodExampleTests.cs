// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Regression;

/// <summary>Runs the C# examples of the README for other standard errors.</summary>
public sealed class ErrorMethodExampleTests
{
    private static GaussianFit Line()
    {
        var ages = Series.Create([-3d, -1, 0, 2, 5, 1, -2, 4, 3, -4], name: "age");
        var scores = Series.Create([-2d, 1, 3, 6, 14, 2, -4, 9, 11, -9], name: "score");
        return GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + ages)).GetFitOrThrow();
    }

    [Fact]
    public void AnotherMethodChangesTheErrorAndNotTheEstimate()
    {
        var line = Line();
        var usual = line.GetCoefficientTest(1);
        var schools = Series.Create(["A", "A", "B", "B", "C", "C", "D", "D", "E", "E"], name: "school");
        var ageTest = line.WithErrors(ErrorMethod.UnequalVariance()).GetCoefficientTest(1);
        var (low, high) = ageTest.GetConfidenceInterval(level: 0.95);
        Assert.Equal("HC3", ageTest.Method);
        Assert.Equal(usual.Estimate, ageTest.Estimate);
        Assert.NotEqual(usual.StandardError, ageTest.StandardError);
        Assert.InRange(ageTest.Estimate, low, high);

        var table = line.WithErrors(ErrorMethod.Groups(schools)).ToDataFrame();
        Assert.Equal(["Groups", "Groups"], ((IReadOnlySeries<string>)table["method"]!).AsReadOnlySpan().ToArray());

        // The centered sums of products and squares are 186.5 and 82.5. The critical values are the 97.5th percentiles of
        // Student's t with eight degrees of freedom for the ten rows, and four for the five schools.
        Check(usual.Estimate, usual.StandardError, usual.GetConfidenceInterval(0.95), 0.217760536, 2.306004135);
        Check(ageTest.Estimate, ageTest.StandardError, (low, high), 0.279899103, 2.306004135);
        var schoolTest = line.WithErrors(ErrorMethod.Groups(schools)).GetCoefficientTest(1);
        Assert.Equal(4, schoolTest.DegreesOfFreedom);
        Check(schoolTest.Estimate, schoolTest.StandardError, schoolTest.GetConfidenceInterval(0.95), 0.273099240, 2.776445105);

        // Another method leaves the fit with the errors that it had.
        Assert.Equal(usual, line.GetCoefficientTest(1));

        static void Check(double slope, double error, (double Lower, double Upper) limits, double expectedError, double critical)
        {
            const double Slope = 186.5 / 82.5;
            const double Tolerance = 5e-7;
            Assert.Equal(Slope, slope, Tolerance);
            Assert.Equal(expectedError, error, Tolerance);
            Assert.Equal(Slope - (critical * expectedError), limits.Lower, Tolerance);
            Assert.Equal(Slope + (critical * expectedError), limits.Upper, Tolerance);
        }
    }

    [Fact]
    public void MonthsGiveTheCosineMethod()
    {
        DateTime[] dates = [.. Enumerable.Range(0, 10).Select(i => new DateTime(2024, 1, 1).AddMonths(i))];
        var months = PeriodSequence.Create(dates, ResamplingFrequency.Monthly);
        Assert.Equal("Equal-weighted cosine", Line().WithErrors(ErrorMethod.NearbyPeriods(months)).GetCoefficientTest(1).Method);
    }

    [Fact]
    public void BlocksOfMonthsGiveIntervals()
    {
        var months = CosineErrorTests.Months(10);
        var line = Line();
        var blocks = BlockBootstrap.ConfidenceIntervals(line, months, blockLength: 3, replicates: 1999, seed: 236,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(line.Coefficients[1], blocks.Intervals[1].Estimate);
        Assert.True(blocks.Intervals[1].Lower < blocks.Intervals[1].Upper);
        Assert.Equal(0, blocks.Failed);
    }
}
