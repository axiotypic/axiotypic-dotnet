// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.CategoricalWlsTests;
using static Axiotypic.Statistics.Categorical.Tests.GskTransformTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class EmpiricalLogitsTests
{
    [Fact]
    public void C37ObservedProportionsGiveTheWeights()
    {
        // Two effects and no interaction leave one contrast of the four log odds, so each value has a closed form.
        var fit = EmpiricalLogits.Fit(Severity([9, 29, 19, 37])).GetFitOrThrow();
        Near([-1.6314168191528756, -0.15906469462968736, -0.52129692363328609, 0.27871340246902052], fit.Response);
        Near([7.5272727272727273, 15.650793650793651, 11.92156862745098, 15.938461538461538], fit.Weights);
        Near([-1.3712852411930614, -0.28417536799033416, -0.68554387749224298, 0.40156599571048422], fit.FittedValues);
        Near([1.3164999243990401, 0.25122117214639579], [fit.SumOfSquares, fit.PValue]);
        Assert.Equal((3, 1), (fit.Rank, fit.DegreesOfFreedom));
        Assert.Equal(WlsReference.ObservedCounts, fit.Reference);
        CheckCoefficients(fit, [-1.3712852411930614, 0.68574136370081838, 1.0871098732027272],
            [0.28539443226061817, 0.28272223033912047, 0.28984965683901203]);
        for (var row = 0; row < 4; row++)
            LogLinearTests.Near((fit.Response[row] - fit.FittedValues[row]) * Math.Sqrt(fit.Weights[row]), fit.Residuals[row]);
    }

    [Fact]
    public void C37AnAddedCountChangesTheResponseAndTheWeights()
    {
        var fit = EmpiricalLogits.Fit(Severity([9, 29, 19, 37]), 0.5).GetFitOrThrow();
        Near([-1.5881605139868155, -0.15656906069153993, -0.51082562376599068, 0.27443684570176029], fit.Response);
        Near([7.8883928571428571, 15.90234375, 12.1875, 16.193181818181818], fit.Weights);
        Near([1.2527548808625456, 0.26302696154863052], [fit.SumOfSquares, fit.PValue]);
        Assert.Equal(WlsReference.AdjustedCounts, fit.Reference);
        CheckCoefficients(fit, [-1.3424498867656554, 0.67258738450157325, 1.0639955249407219],
            [0.28031371108069696, 0.27937713275342859, 0.28598715815961864]);
    }

    [Fact]
    public void C37TheTableWithoutAThreeFactorTermIsTheSameModel()
    {
        var (table, a, b, c) = TableComparisonTests.Injuries();
        var terms = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c));
        var logs = CategoricalWls.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, b))).GetFitOrThrow();
        var logits = EmpiricalLogits.Fit(Severity([9, 29, 19, 37])).GetFitOrThrow();
        LogLinearTests.Near(logits.SumOfSquares, logs.SumOfSquares);
        var effect = logs.Estimate(logs.Basis.CreateContrast([0, 1, 4, 5], [1, -1, -1, 1]))[0];
        CheckCoefficients(logits, [-1.3712852411930614, effect.Estimate, 1.0871098732027272],
            [0.28539443226061817, effect.StandardError, 0.28984965683901203]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(63)]
    public void C37ARowWithOneOutcomeNeedsAChoice(int successes)
    {
        var spec = Severity([9, successes, 19, 37]);
        Refuse("spec", "All trials of row 1 have the same outcome, so it has no log odds.", () => EmpiricalLogits.Fit(spec));
        var fit = EmpiricalLogits.Fit(spec, 0.5).GetFitOrThrow();
        LogLinearTests.Near((successes == 0 ? -1 : 1) * Math.Log(127), fit.Response[1]);
        LogLinearTests.Near(63.5 / 128, fit.Weights[1]);
    }

    [Fact]
    public void NearlyEqualCountsKeepTheSignAndSizeOfTheLogOdds()
    {
        // The first row has one more success than failure and the second has one fewer.
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Binomial([1_000_000_001, 1_000_000_000], 2_000_000_001), Link.Logit);
        foreach (var added in new[] { 0d, 0.5, 1e20 })
        {
            // For x <= 1e-9, log(1 + x) differs from x - x²/2 by at most x³/3.
            var x = 1 / (1_000_000_000 + added);
            var expected = x - x * x / 2;
            var fit = EmpiricalLogits.Fit(spec, added).GetFitOrThrow();
            Assert.Equal(expected, fit.Response[0], 1e-14 * expected);
            Assert.Equal(-expected, fit.Response[1], 1e-14 * expected);
        }
    }

    [Fact]
    public void AnOffsetEntersOnce()
    {
        var spec = Severity([9, 29, 19, 37]);
        var plain = EmpiricalLogits.Fit(spec).GetFitOrThrow();
        var moved = EmpiricalLogits.Fit(new RegressionSpec(spec.Design, spec.Response, Link.Logit,
            Offset.Fixed([2, 2, 2, 2]))).GetFitOrThrow();
        Near(plain.Response, moved.Response);
        Near(plain.FittedValues, moved.FittedValues);
        CheckCoefficients(moved, [-3.3712852411930614, 0.68574136370081838, 1.0871098732027272],
            [0.28539443226061817, 0.28272223033912047, 0.28984965683901203]);

        // The two fits have the same response and weights but not the same model.
        var level = new RegressionSpec(new DesignMatrixBuilder(4).Intercept().Build(), spec.Response, Link.Logit);
        Refuse("reduced", "The two fits do not have the same offsets.",
            () => CategoricalWls.Compare(EmpiricalLogits.Fit(level).GetFitOrThrow(), moved));
    }

    [Fact]
    public void AComparisonNeedsOneResponseAndOneAddedCount()
    {
        // 19 + 1 of 98 + 2 trials and 20 of 100 trials give equal log odds and weights, but they are two samples.
        var level = new DesignMatrixBuilder(4).Intercept().Build();
        var first = new RegressionSpec(level, Response.Binomial([19, 79, 19, 79], [98, 98, 98, 98]), Link.Logit);
        var second = new RegressionSpec(Design(4, "x", [0, 1, 0, 1]), Response.Binomial([20, 80, 20, 80], [100, 100, 100, 100]),
            Link.Logit);
        var full = EmpiricalLogits.Fit(second).GetFitOrThrow();
        var other = EmpiricalLogits.Fit(first, 1).GetFitOrThrow();
        Assert.True(other.Response.SequenceEqual(full.Response) && other.Weights.SequenceEqual(full.Weights));
        CategoricalWlsFit[] wrong = [other,
            EmpiricalLogits.Fit(new RegressionSpec(level, second.Response, Link.Logit), 1e-20).GetFitOrThrow(),
            EmpiricalLogits.Fit(new RegressionSpec(level, Response.Binomial([20, 80, 20, 80], [100, 100, 100, 100]),
                Link.Logit)).GetFitOrThrow()];
        foreach (var fit in wrong)
            Refuse("reduced", "The two fits do not have the same source.", () => CategoricalWls.Compare(fit, full));

        var small = second.Without(second.Design.Schema.Terms[1]);
        Refuse("reduced", "The two fits do not have the same source.", () => CategoricalWls.Compare(
            EmpiricalLogits.Fit(small, 0.5).GetFitOrThrow(), EmpiricalLogits.Fit(second, 1).GetFitOrThrow()));
        var same = EmpiricalLogits.Fit(small).GetFitOrThrow();
        Check(CategoricalWls.Compare(same, full), 1, 64 * Math.Log(4) * Math.Log(4), null);
    }

    [Theory]
    [InlineData(1e-308, 709.88935582272602, 9.9999999999999991e-309, 0.5)]
    [InlineData(1e308, 0, 5e307, 5e307)]
    [InlineData(double.MaxValue, 0, double.MaxValue / 2, double.MaxValue / 2)]
    public void AnyFiniteAddedCountGivesFiniteLogOdds(double added, double response, double first, double second)
    {
        // Both trials of the first row are successes and both of the last are failures.
        var spec = new RegressionSpec(Design(4, "x", [0, 1, 2, 3]), Response.Binomial([2, 1, 1, 0], [2, 2, 2, 2]), Link.Logit);
        var fit = EmpiricalLogits.Fit(spec, added).GetFitOrThrow();
        Near([response, 0, 0, -response], fit.Response);
        double[] weights = [first, second, second, first];
        for (var row = 0; row < 4; row++)
            Assert.Equal(1, fit.Weights[row] / weights[row], 1e-12);
        LogLinearTests.Near(0, fit.SumOfSquares);
    }

    [Fact]
    public void AModelWithoutAPredictorFitsTheOffset()
    {
        var spec = Severity([9, 29, 19, 37]);
        var none = new DesignMatrixBuilder(4).Continuous<double>("zero", [0, 0, 0, 0]).Build();
        var fit = EmpiricalLogits.Fit(new RegressionSpec(none, spec.Response, Link.Logit)).GetFitOrThrow();
        Near([24.907793197500519, 5.2503652218692133e-5], [fit.SumOfSquares, fit.PValue]);
        Assert.Equal((0, 4), (fit.Rank, fit.DegreesOfFreedom));
        Near([0, 0, 0, 0], fit.FittedValues);
        Refuse("contrast", "The design cannot determine row 0 of the contrast.", () => Coefficients(fit));

        var level = new DesignMatrixBuilder(4).Intercept().Build();
        var mean = EmpiricalLogits.Fit(new RegressionSpec(level, spec.Response, Link.Logit)).GetFitOrThrow();
        Check(CategoricalWls.Compare(fit, mean), 1, 5.3614558253217986, null);

        var known = Offset.Fixed([.. fit.Response]);
        var exact = EmpiricalLogits.Fit(new RegressionSpec(none, spec.Response, Link.Logit, known)).GetFitOrThrow();
        Near(fit.Response, exact.FittedValues);
        Assert.Equal((0, 1), (exact.SumOfSquares, exact.PValue));
    }

    [Fact]
    public void ArgumentsAreChecked()
    {
        var spec = Severity([9, 29, 19, 37]);
        Assert.Throws<ArgumentNullException>("spec", () => EmpiricalLogits.Fit(null!));
        foreach (var added in new[] { -0.5, double.NaN, double.PositiveInfinity })
            Assert.Throws<ArgumentOutOfRangeException>("added", () => EmpiricalLogits.Fit(spec, added));
        Refuse("spec", "Expected a binomial response.", () => EmpiricalLogits.Fit(new RegressionSpec(spec.Design,
            Response.Poisson([1, 2, 3, 4]), Link.Log)));
        Refuse("spec", "Row 2 has no trials.", () => EmpiricalLogits.Fit(new RegressionSpec(spec.Design,
            Response.Binomial([1, 2, 0, 4], [5, 5, 0, 5]), Link.Logit), 0.5));
        Refuse("spec", "Row 3 has a missing value.", () => EmpiricalLogits.Fit(new RegressionSpec(
            Design(4, "x", [1, 2, 3, double.NaN]), spec.Response, Link.Logit)));
        var groups = spec.WithVarying(GroupIndex.Create(Series.Create([0, 0, 1, 1], name: "group"), [0, 1]),
            new DesignMatrixBuilder(4).Intercept().Build());
        Refuse("spec", "This fit has no group effects.", () => EmpiricalLogits.Fit(groups));
    }

    internal static void CheckCoefficients(CategoricalWlsFit fit, double[] values, double[] errors)
    {
        var estimates = Coefficients(fit);
        Near(values, estimates.Values);
        for (var i = 0; i < errors.Length; i++)
            LogLinearTests.Near(errors[i], estimates[i].StandardError);
    }

    internal static TableEstimate Coefficients(CategoricalWlsFit fit) =>
        fit.Estimate(Contrast.Stack([.. fit.ColumnRank.Schema.Columns.Select(Contrast.ForColumn)]));

    // The severe counts among the 55, 63, 51 and 65 people of the four injury profiles.
    private static RegressionSpec Severity(int[] severe)
    {
        var design = new DesignMatrixBuilder(4).Intercept().Continuous<double>("rollover", [0, 0, 1, 1])
            .Continuous<double>("ejection", [0, 1, 0, 1]).Build();
        return new RegressionSpec(design, Response.Binomial(severe, [55, 63, 51, 65]), Link.Logit);
    }
}
