// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Regression;

/// <summary>The examples in the Modeling guide of what an intercept and a reference level do to the coefficients.</summary>
/// <remarks>
/// R 4.3.3 (<c>lm</c>) and Patsy with NumPy gave the same coefficients for the formulas in the comments. The sums of
/// three or six small integers also give them by hand.
/// </remarks>
public sealed class InterceptChoiceTests
{
    private const double Tolerance = 1e-14;

    private static readonly Series<double> s_x = Series.Create([1d, 2, 3], name: "x");
    private static readonly Series<double> s_y = Series.Create([3d, 4, 5], name: "y");
    private static readonly Series<double> s_points = Series.Create([2d, 4, 5, 7, 8, 10], name: "points");

    [Fact]
    public void AFormulaHasAnInterceptOnlyIfItNamesOne()
    {
        // y ~ x gives 2 and 1. y ~ 0 + x gives (3 + 8 + 15) / (1 + 4 + 9).
        AssertClose([2, 1], Fit(Gaussian(s_y).On(Intercept + s_x)));
        AssertClose([13d / 7], Fit(Gaussian(s_y).On(s_x)));

        var x = Formula.Continuous<double>("x");
        DataFrame frame = [s_x, s_y];
        AssertClose([2, 1], Fit(Formula.Gaussian("y").On(Formula.Intercept + x).Bind(frame)));
        AssertClose([13d / 7], Fit(Formula.Gaussian("y").On(x).Bind(frame)));

        // The function in Numerics has an intercept unless the caller turns it off.
        double[] predictor = [1, 2, 3];
        double[] response = [3, 4, 5];
        var line = LinearRegression.Fit<double, double>(predictor, response);
        Assert.Equal((2, 1), (line.Intercept, line.Slope));
        Assert.Equal(13d / 7, LinearRegression.Fit<double, double>(predictor, response, includeIntercept: false).Slope, Tolerance);
    }

    [Fact]
    public void TheCodingDecidesWhatEachCoefficientCompares()
    {
        // The means are 3, 6 and 9.
        var team = Teams(new CategorySet<string>(["A", "B", "C"]));
        Check([3, 3, 6], Intercept + team);                                       // points ~ team
        Check([6, -3, 3], Intercept + Categorical(team, Coding.Treatment("B")));  // points ~ relevel(team, ref = "B")
        Check([6, -3, 0], Intercept + Categorical(team, Coding.Sum()));           // contrasts = list(team = "contr.sum")
        Check([3, 6, 9], Categorical(team, Coding.Indicators()));                 // points ~ 0 + team

        void Check(double[] expected, Modeling.Formulas.SeriesTerms terms)
        {
            var fit = GeneralizedLinearModel.FitGaussian(Gaussian(s_points).On(terms)).GetFitOrThrow();
            AssertClose(expected, fit);
            Assert.All(fit.FittedValues.ToArray().Zip([3d, 3, 6, 6, 9, 9]), pair => Assert.Equal(pair.Second, pair.First, Tolerance));
        }
    }

    [Fact]
    public void TheDefaultReferenceIsTheFirstLevelAfterAnySorting()
    {
        // Without a declared order, the order in which the set lists its levels has no effect.
        var unordered = Teams(new CategorySet<string>(["C", "A", "B"]));
        AssertClose([3, 3, 6], Fit(Gaussian(s_points).On(Intercept + unordered)));

        // Each of these makes C the reference: factor(team, levels = c("C", "A", "B")) in R.
        AssertClose([9, -6, -3], Fit(Gaussian(s_points).On(Intercept + Categorical(unordered, levels: ["C", "A", "B"]))));
        AssertClose([9, -6, -3], Fit(Gaussian(s_points).On(Intercept + Teams(new CategorySet<string>(["C", "A", "B"], ordered: true)))));

        // Text is sorted by character code. In an English locale R puts a first, and gives 3, 3 and 6.
        var mixed = Series.Create(["a", "a", "B", "B", "C", "C"], name: "team", categories: new CategorySet<string>(["a", "B", "C"]));
        AssertClose([6, 3, -3], Fit(Gaussian(s_points).On(Intercept + mixed)));
        AssertClose([3, 3, 6], Fit(Gaussian(s_points).On(Intercept + Categorical(mixed, Coding.Treatment("a")))));
    }

    private static Series<string> Teams(CategorySet<string> categories) =>
        Series.Create(["A", "A", "B", "B", "C", "C"], name: "team", categories: categories);

    private static GaussianFit Fit(RegressionSpec spec) => GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();

    private static void AssertClose(double[] expected, GaussianFit fit)
    {
        Assert.Equal(expected.Length, fit.Rank);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], fit.Coefficients[i], Tolerance);
        }
    }
}
