// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.CategoricalWlsTests;
using static Axiotypic.Statistics.Categorical.Tests.EmpiricalLogitsTests;
using static Axiotypic.Statistics.Categorical.Tests.GskTransformTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class OneStepTests
{
    [Fact]
    public void C13OneStepFromALargerModelIsCloseToAnotherFit()
    {
        var full = Binomial(true);
        var fit = Fit(full);
        var small = full.Without(full.Design.Schema.Terms[3]);
        var step = CategoricalWls.OneStep(fit, small).GetFitOrThrow();
        CheckCoefficients(step, [-0.81765840437690021, 0.71935287232212009, 0.38915897324670238],
            [0.2238401060657078, 0.14459072671348422, 0.31344694566840246]);
        Near([-1.9119673904056574, -1.2192726336771156, -1.0291083204187244, -0.28759734357113477, -0.52296346810787659,
            0.0021802839320448585, 0.86318829058080219, 0.40374008120406737], step.Response);
        Near([3.3048593721414734, 4.8118908389479555, 3.6038291040376341, 6.8228808033309565, 8.4895566857701714,
            5.4245003212580042, 5.8475659861473868, 7.0054948294948374], step.Weights);
        Near([2.0569159775455037, 0.84121491218245825], [step.SumOfSquares, step.PValue]);
        Assert.Equal((3, 5, WlsReference.OneStep), (step.Rank, step.DegreesOfFreedom, step.Reference));

        // The estimates by maximum likelihood differ from the third digit on. The step must not be mistaken for them.
        var refit = Fit(small);
        Near([-0.82040774756714104, 0.72192434407623602, 0.38786089851917757], refit.Coefficients.AsReadOnlySpan());

        // The sum of squares is the Pearson statistic of the larger model plus the Wald statistic of the term.
        var pearson = 0.0;
        foreach (var residual in fit.PearsonResiduals)
            pearson += residual * residual;
        var wald = fit.WaldTest(Contrast.ForColumn(full.Design.Schema.Columns[3]).EqualTo());
        LogLinearTests.Near(1.2413610910034057, pearson);
        LogLinearTests.Near(pearson + wald.Statistic, step.SumOfSquares);

        // One step to the larger model itself changes nothing, and the difference is the same Wald statistic.
        var same = CategoricalWls.OneStep(fit, full).GetFitOrThrow();
        Near(fit.Coefficients.AsReadOnlySpan(), Coefficients(same).Values);
        LogLinearTests.Near(pearson, same.SumOfSquares);
        Check(CategoricalWls.Compare(step, same), 1, 0.81555488654209801, wald.PValue);
    }

    [Fact]
    public void OneStepFromASmallerModelGivesItsScoreStatistic()
    {
        var full = Binomial(true);
        var small = Fit(full.Without(full.Design.Schema.Terms[3]));
        var step = CategoricalWls.OneStep(small, full).GetFitOrThrow();
        Near([-1.0949031617173173, 0.65265571460125286, 0.25139193728860654, 0.10483995558283548], Coefficients(step).Values);
        Near([1.2453319652192593, 0.87058009147558986], [step.SumOfSquares, step.PValue]);

        var same = CategoricalWls.OneStep(small, small.Specification).GetFitOrThrow();
        Check(CategoricalWls.Compare(same, step), 1, 0.81834228120176852, null);
    }

    [Fact]
    public void C38OneStepForCountsKeepsTheExposure()
    {
        foreach (var factor in new[] { 1.0, 5 })
        {
            double[] exposure = [2.5, 4, 1.5, 5, 4.5, 2];
            var design = new DesignMatrixBuilder(6).Intercept().Continuous<double>("x", [0, 1, 2, 3, 4, 5])
                .Continuous<double>("g", [0, 1, 1, 0, 0, 1]).Build();
            var full = new RegressionSpec(design, Response.Poisson([12, 18, 9, 25, 31, 14]), Link.Log,
                Offset.LogExposure([.. exposure.Select(time => factor * time)]));
            var fit = GeneralizedLinearModel.FitPoisson(full, tolerance: 1e-12).GetFitOrThrow();
            var step = CategoricalWls.OneStep(fit, full.Without(design.Schema.Terms[2])).GetFitOrThrow();
            CheckCoefficients(step, [1.4652111700686626 - Math.Log(factor), 0.095350197037031768],
                [0.19778425394500958, 0.061842029733504506]);
            Near([2.3815019019428177, 2.946855728225585, 2.0613766722508906, 3.3606996736138583, 3.3506893549930638,
                2.6351093358137668], step.FittedValues);
            Near([1.0724921637565307, 0.89861171055716819], [step.SumOfSquares, step.PValue]);
            Near(fit.FittedValues, step.Weights);
        }
    }

    [Fact]
    public void ACountWithoutVarianceHasNoWeight()
    {
        // The mean of the first count is near e⁻⁸⁰⁰, which is below the smallest double.
        var spec = new RegressionSpec(Design(4, "x", [0, 1, 2, 3]), Response.Poisson([0, 7, 5, 12]), Link.Log,
            Offset.Fixed([-800, 0, 0, 0]));
        var fit = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
        Refuse("reference", "The reference gives row 0 a variance of zero.", () => CategoricalWls.OneStep(fit, spec));
    }

    [Fact]
    public void ArgumentsAreChecked()
    {
        var spec = Binomial(true);
        var fit = Fit(spec);
        Assert.Throws<ArgumentNullException>("reference", () => CategoricalWls.OneStep(null!, spec));
        Assert.Throws<ArgumentNullException>("spec", () => CategoricalWls.OneStep(fit, null!));

        // Equal values are not enough, because another object can have the same counts for other people.
        Refuse("spec", "Use the response and offset objects of the reference.", () => CategoricalWls.OneStep(fit, Binomial(true)));
        Refuse("spec", "Use the response and offset objects of the reference.", () => CategoricalWls.OneStep(fit,
            new RegressionSpec(spec.Design, spec.Response, Link.Logit, Offset.Fixed(new double[8]))));
        Refuse("spec", "Row 0 has a missing value.", () => CategoricalWls.OneStep(fit, new RegressionSpec(
            Design(8, "x", [double.NaN, 1, 2, 3, 4, 5, 6, 7]), spec.Response, Link.Logit)));
        Refuse("spec", "This fit has no group effects.", () => CategoricalWls.OneStep(fit, spec.WithVarying(
            GroupIndex.Create(Series.Create([0, 0, 1, 1, 2, 2, 3, 3], name: "group"), [0, 1, 2, 3]),
            new DesignMatrixBuilder(8).Intercept().Build())));

        // A comparison needs the steps of one reference. A second fit to other people can have the same numbers.
        var step = CategoricalWls.OneStep(fit, spec).GetFitOrThrow();
        foreach (var other in new[] { Binomial(false), Binomial(true) })
        {
            var small = CategoricalWls.OneStep(Fit(other), other.Without(other.Design.Schema.Terms[^1])).GetFitOrThrow();
            Refuse("reduced", "The two fits do not have the same source.", () => CategoricalWls.Compare(small, step));
        }
    }

    // Eight groups with three predictors.
    private static RegressionSpec Binomial(bool third)
    {
        var builder = new DesignMatrixBuilder(8).Intercept()
            .Continuous<double>("x1", [-1.5, -1, -0.5, 0, 0.5, 1, 1.5, 2])
            .Continuous<double>("x2", [1, 0, 1, 1, 0, 0, 1, 0]);
        if (third)
            builder.Continuous<double>("x3", [2, 3, 1, 5, 4, 2, 6, 3]);
        return new RegressionSpec(builder.Build(), Response.Binomial([3, 7, 5, 12, 13, 11, 19, 18],
            [24, 31, 19, 28, 35, 22, 27, 30]), Link.Logit);
    }

    // The references come from a solution to 50 digits, so stop later than the default does.
    private static BinomialFit Fit(RegressionSpec spec) =>
        GeneralizedLinearModel.FitBinomial(spec, tolerance: 1e-12).GetFitOrThrow();
}
