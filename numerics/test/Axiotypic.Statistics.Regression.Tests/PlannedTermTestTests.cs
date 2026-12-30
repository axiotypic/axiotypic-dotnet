// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>
/// Checks planned tests of a term against exact calculations, planned t-tests, and the regression that they plan for.
/// </summary>
public class PlannedTermTestTests
{
    // Three groups in the ratio 2 : 1 : 1.5 whose earlier scores differ, so the group and the score overlap.
    private static readonly string[] s_groups = ["a", "a", "a", "b", "b", "c", "c", "c", "c"];
    private static readonly string[] s_levels = ["a", "b", "c"];
    private static readonly double[] s_scores = [1, 2, 4, 3, 6, 5, 7, 8, 11];

    [Fact]
    public void Power_MatchesThePublishedExample_ForFourEqualGroups()
    {
        // Four groups of 45 people, with means that differ by half a standard deviation in pairs. Cohen's f is 0.25. The value
        // is from mpmath 1.4.1. The pwr package for R and statsmodels 0.15.0 give 0.80399.
        var design = new DesignMatrixBuilder().Intercept().Categorical("group", ["a", "b", "c", "d"], ["a", "b", "c", "d"]).Build();
        var plan = new RegressionSpec(design, Response.Gaussian([0.0, 0, 0.5, 0.5]), Link.Identity);
        var result = PlannedTermTest.Create(plan, design.Schema.Term("group"), 1).GetResult(45);

        Assert.Equal(0.80398691286517571, result.Power, 1e-13);
        Assert.Equal(11.25, result.Noncentrality, 1e-13);
        Assert.Equal(0.25 * 0.25, result.ExplainedShare / (1 - result.ExplainedShare), 1e-15);
        Assert.Equal((3, 176L, 180L), (result.NumeratorDegreesOfFreedom, result.DenominatorDegreesOfFreedom, result.RowCount));
        Assert.Equal((double.NaN, double.NaN), (result.WrongSignRate, result.Exaggeration));
    }

    [Theory]
    [InlineData("group", 2, 0.05, 1, 2.4689245810055866, 0.21527080098639145, 0.16847380692271594)]
    [InlineData("group", 2, 0.05, 7, 17.282472067039105, 0.21527080098639145, 0.96111160715134347)]
    [InlineData("score", 4, 0.05, 1, 3.92578125, 0.30371713508612874, 0.36261333023253555)]
    [InlineData("score", 4, 0.001, 3, 11.77734375, 0.30371713508612874, 0.39912101887693473)]
    [InlineData("Intercept", 3, 0.05, 2, 3.785310734463277, 0.1737551867219917, 0.44125428616797813)]
    public void Result_MatchesTheReference_ForGroupsThatDifferInSizeAndScore(
        string term, double standardDeviation, double level, int size, double noncentrality, double share, double power)
    {
        // The noncentrality is from exact fractions, and the power from a series with 50 digits in mpmath 1.4.1. SciPy 1.18.1
        // agrees with the power.
        var plan = CreatePlan([3, 1.5, 2, -1]);
        var result = Create(plan, term, standardDeviation, level).GetResult(size);

        Assert.Equal(noncentrality, result.Noncentrality, 1e-13 * noncentrality);
        Assert.Equal(share, result.ExplainedShare, 1e-13);
        Assert.Equal(power, result.Power, 1e-13);
    }

    [Theory]
    [InlineData(1, 1, 2.0840485074626867, 0.11959377479907381)]
    [InlineData(2, 6, 3.1260727611940298, 0.31549729119684606)]
    public void Result_MatchesTheReference_ForAnInteraction(
        double standardDeviation, int size, double noncentrality, double power)
    {
        // The sources are the same as for the groups.
        var design = new DesignMatrixBuilder().Intercept().Continuous("score", s_scores).Categorical("group", s_groups, s_levels)
            .Interaction("score", "group").Build();
        var plan = CreatePlan(design, [3, 1.5, 2, -1, 0.5, -0.25]);
        var test = PlannedTermTest.Create(plan, design.Schema.Interaction("score", "group"), standardDeviation);

        Assert.Equal(noncentrality, test.GetResult(size).Noncentrality, 1e-12 * noncentrality);
        Assert.Equal(power, test.GetPower(size), 1e-12);
    }

    [Fact]
    public void TwoGroups_GiveTheResultsOfATTest()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("treated", [0.0, 1]).Build();
        foreach (var level in new[] { 1e-12, 0.001, 0.05, 0.4 })
        {
            foreach (var effect in new[] { 0.001, 0.3, -2, 9.0 })
            {
                var plan = CreatePlan(design, [7, effect]);
                var test = PlannedTermTest.Create(plan, design.Schema.Term("treated"), 1.5, level);
                var expected = PlannedTTest.TwoSample(1.5, level: level);
                foreach (var size in new[] { 2, 3, 20, 1000, 1_000_000 })
                {
                    var (term, difference) = (test.GetResult(size), expected.GetResult(size, effect));
                    AssertRelative(difference.Power, term.Power, 1e-10);
                    AssertRelative(difference.WrongSignRate, term.WrongSignRate, 1e-10);
                    AssertRelative(difference.Exaggeration, term.Exaggeration, 1e-10);
                    Assert.Equal(difference.DegreesOfFreedom, term.DenominatorDegreesOfFreedom);
                }
            }

            var target = Math.Max(0.8, level);
            var found = PlannedTermTest.Create(CreatePlan(design, [7, 0.6]), design.Schema.Term("treated"), 1.5, level).FindSize(target);
            Assert.Equal(PlannedTTest.TwoSample(1.5, level: level).FindSize(target, 0.6).Size, found.Size);
        }
    }

    [Theory]
    [InlineData("group", 2, 2)]
    [InlineData("score", 4, 1)]
    public void Power_IsHowOftenTheRegressionFindsTheTerm(string term, double standardDeviation, int size)
    {
        const int Studies = 10_000;
        var plan = CreatePlan([3, 1.5, 2, -1], size);
        var selected = plan.Design.Schema.Term(term);
        var expected = PlannedTermTest.Create(plan, selected, standardDeviation).GetResult();
        var means = ((GaussianResponse)plan.Response).Values.ToArray();
        var restriction = Contrast.ForTerm(selected).EqualTo();
        var random = new Pcg64Dxsm(29);
        var noise = new double[means.Length];
        var (significant, wrong, sum) = (0, 0, 0.0);

        for (var i = 0; i < Studies; i++)
        {
            NormalDistribution.Standard.Sample(noise, random);
            var observed = Response.Gaussian(means.Zip(noise, (mean, z) => mean + (standardDeviation * z)).ToArray());
            var spec = plan.WithResponse(observed);
            var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
            var pValue = fit.WaldTest(restriction).PValue;
            if (i < 200)
            {
                var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(selected)).GetFitOrThrow();
                Assert.Equal(pValue, fit.CompareNested(reduced).PValue, 1e-9);
            }

            if (pValue <= 0.05)
            {
                var estimate = fit.Coefficients[selected.ColumnIndices[0]];
                significant++;
                wrong += estimate < 0 ? 1 : 0;
                sum += Math.Abs(estimate) / 1.5;
            }
        }

        AssertShare(expected.Power, significant, Studies);
        if (selected.ColumnIndices.Count == 1)
        {
            AssertShare(expected.WrongSignRate, wrong, significant);
            Assert.Equal(expected.Exaggeration, sum / significant, 0.05);
        }
    }

    [Fact]
    public void Noncentrality_IsTheStatisticOfTheRegression_IfItsEstimatesAreRight()
    {
        // If the means are the fitted values and the noise is as estimated, the noncentrality is the F statistic times the
        // number of coefficients. This only checks the arithmetic. A plan should not use the estimates of its own study.
        double[] observed = [3, 7, 11, 8, 19, 9, 14, 12, 23];
        var spec = CreatePlan([0, 0, 0, 0]).WithResponse(Response.Gaussian(observed));
        var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        var plan = spec.WithResponse(Response.Gaussian(fit.FittedValues.ToArray()));

        foreach (var name in new[] { "group", "score", "Intercept" })
        {
            var term = GetTerm(spec, name);
            var test = fit.WaldTest(Contrast.ForTerm(term).EqualTo());
            var result = PlannedTermTest.Create(plan, term, fit.ResidualStandardDeviation).GetResult();
            AssertRelative(test.Statistic * test.NumeratorDegreesOfFreedom, result.Noncentrality, 1e-11);
            Assert.Equal(test.NumeratorDegreesOfFreedom, result.NumeratorDegreesOfFreedom);
            Assert.Equal((long?)test.DenominatorDegreesOfFreedom, result.DenominatorDegreesOfFreedom);
        }
    }

    [Fact]
    public void Copies_GiveTheSameResultAsAPlanWithAllTheRows()
    {
        foreach (var size in new[] { 1, 2, 5, 40 })
        {
            var one = Create(CreatePlan([3, 1.5, 2, -1]), "group", 3).GetResult(size);
            var all = Create(CreatePlan([3, 1.5, 2, -1], size), "group", 3).GetResult();
            AssertRelative(all.Power, one.Power, 1e-12);
            AssertRelative(all.ExplainedShare, one.ExplainedShare, 1e-12);
            Assert.Equal((all.RowCount, all.DenominatorDegreesOfFreedom), (one.RowCount, one.DenominatorDegreesOfFreedom));
        }
    }

    [Fact]
    public void Power_DoesNotDependOnCodingUnitsOrOffsets()
    {
        var plan = CreatePlan([3, 1.5, 2, -1]);
        var means = ((GaussianResponse)plan.Response).Values.ToArray();
        var expected = Create(plan, "group", 2).GetPower(3);

        // The same groups against their average, and a score in other units.
        var design = new DesignMatrixBuilder().Intercept().Continuous("score", s_scores.Select(x => 40 - (x / 12)).ToArray())
            .Categorical("group", s_groups, s_levels, Coding.Sum()).Build();
        Assert.Equal(expected, Create(new RegressionSpec(design, Response.Gaussian(means), Link.Identity), "group", 2).GetPower(3), 1e-12);

        // The same outcome in other units, down to the smallest and up to the largest that a double holds in full.
        foreach (var unit in new[] { 1e-300, 1e-9, 1e9, 1e300 })
        {
            var scaled = plan.WithResponse(Response.Gaussian(means.Select(mean => mean * unit).ToArray()));
            Assert.Equal(expected, Create(scaled, "group", 2 * unit).GetPower(3), 1e-12);
        }

        // Known amounts that are added to each mean.
        double[] known = [5, -3, 0, 8, 1, -7, 2, 2, 4];
        var shifted = new RegressionSpec(plan.Design, Response.Gaussian(means.Zip(known, (mean, amount) => mean + amount).ToArray()),
            Link.Identity, Offset.Fixed(known));
        Assert.Equal(expected, Create(shifted, "group", 2).GetPower(3), 1e-12);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1e6)]
    [InlineData(1e10)]
    public void Power_IsTheLevel_WithNoEffect(double origin)
    {
        // With 0.1 for each point, the means are rounded. That must not look like an effect.
        var plan = CreatePlan([origin, 0.1, 0, 0]);
        foreach (var level in new[] { 1e-12, 0.001, 0.05, 0.49 })
        {
            var test = Create(plan, "group", 1, level);
            foreach (var size in new[] { 1, 2, 1000, int.MaxValue })
            {
                AssertRelative(level, test.GetPower(size), 1e-10);
            }

            var result = test.GetResult();
            Assert.Equal((0.0, 0.0), (result.Noncentrality, result.ExplainedShare));

            var found = test.FindSize(0.8);
            Assert.Equal((PlannedSizeStatus.OutOfReach, level), (found.Status, found.Ceiling));
            Assert.Null(found.Size);
            AssertRelative(level, found.Probability, 1e-10);
        }

        var slope = Create(CreatePlan([origin, 0, 1, 2]), "score", 1).GetResult();
        Assert.Equal((double.NaN, double.NaN, 0.0), (slope.WrongSignRate, slope.Exaggeration, slope.Noncentrality));
    }

    [Fact]
    public void Power_ReachesItsLimits_ForExtremeEffects()
    {
        var plan = CreatePlan([3, 1.5, 2, -1]);

        var certain = Create(plan, "score", double.Epsilon).GetResult(int.MaxValue);
        Assert.Equal((1.0, 1.0, 0.0, 1.0), (certain.Power, certain.ExplainedShare, certain.WrongSignRate, certain.Exaggeration));
        Assert.Equal(9L * int.MaxValue, certain.RowCount);

        var hopeless = Create(plan, "score", 1e300).GetResult(1000);
        Assert.Equal(0.05, hopeless.Power, 1e-13);
        Assert.Equal(0.5, hopeless.WrongSignRate, 1e-12);
    }

    [Theory]
    [InlineData(1e14, 6.2665706865131382e-6)]
    [InlineData(1e16, 6.266570680134942e-5)]
    [InlineData(1e20, 0.0062665062615760818)]
    [InlineData(1e24, 0.56777984274682536)]
    [InlineData(3e25, 0.99998305860252855)]
    public void Power_RisesPastTheLimitOfTheDistribution(double noncentrality, double expected)
    {
        // With one degree of freedom for the noise and a tiny level, even such effects can be missed. The values are integrals
        // with 50 digits from mpmath 1.4.1. The squared distances of these means from their average add up to 0.8.
        var design = new DesignMatrixBuilder().Intercept()
            .Categorical("group", ["a", "a", "b", "c", "d"], ["a", "b", "c", "d"]).Build();
        var plan = new RegressionSpec(design, Response.Gaussian([0.0, 0, 1, 0, 0]), Link.Identity);
        var test = PlannedTermTest.Create(plan, design.Schema.Term("group"), Math.Sqrt(0.8 / noncentrality), 1e-12);

        AssertRelative(noncentrality, test.GetResult().Noncentrality, 1e-12);
        AssertRelative(expected, test.GetPower(), 1e-11);
    }

    [Fact]
    public void HugeEffects_GiveTheResultsOfATTest()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [-1.0, 0, 1]).Build();
        var plan = new RegressionSpec(design, Response.Gaussian([-1.0, 0, 1]), Link.Identity);
        foreach (var level in new[] { 1e-12, 1e-10, 1e-8, 0.05 })
        {
            for (var exponent = 12.0; exponent < 33; exponent += 0.5)
            {
                // One standard error of the slope is the standard deviation over the root of two.
                var effect = Math.Pow(10, exponent / 2);
                var test = PlannedTermTest.Create(plan, design.Schema.Term("x"), Math.Sqrt(2) / effect, level);
                foreach (var size in new[] { 1, 2, 3 })
                {
                    var expected = PlannedTTest.FromStandardError(effect * Math.Sqrt(size), 1, (3 * size) - 2, level: level);
                    var result = test.GetResult(size);
                    AssertRelative(expected.Power, result.Power, 1e-11);
                    AssertRelative(expected.Exaggeration, result.Exaggeration, 1e-9);
                    Assert.Equal(expected.WrongSignRate, result.WrongSignRate, 1e-12);
                }
            }
        }

        // One copy has a power of 0.0125.
        Assert.Equal(1, PlannedTermTest.Create(plan, design.Schema.Term("x"), Math.Sqrt(2) / 1e10, 1e-12).FindSize(0.01).Size);
    }

    [Theory]
    [InlineData(1e6, false)]
    [InlineData(1e12, false)]
    [InlineData(-1e14, false)]
    [InlineData(1e6, true)]
    [InlineData(1e12, true)]
    [InlineData(-1e14, true)]
    public void ALargeBaselineOrOffset_ChangesNothing(double shift, bool isOffset)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("z", [0.0, 1, 2, 4, 1])
            .Continuous("x", [0.0, 1, 0, 1, 1]).Build();
        double[] means = [0, 1, 1, 2.5, 1];
        var offset = isOffset ? Offset.Fixed([shift, shift, shift, shift, shift]) : null;
        var plain = CreatePlan(means, null);
        var shifted = CreatePlan([.. means.Select(mean => mean + shift)], offset);

        Assert.Equal(plain.GetPower(20), shifted.GetPower(20));
        Assert.Equal(plain.FindSize(0.8), shifted.FindSize(0.8) with { Test = plain.ToString() });

        PlannedTermTest CreatePlan(double[] response, Offset? offset)
        {
            var plan = new RegressionSpec(design, Response.Gaussian(response), Link.Identity, offset);
            return PlannedTermTest.Create(plan, design.Schema.Term("x"), 1);
        }
    }

    [Fact]
    public void ALargeBaseline_KeepsASmallEffectWithoutAnIntercept()
    {
        // The groups have their own columns, so nothing can be subtracted from all the means.
        var design = new DesignMatrixBuilder().Continuous("a", [1.0, 1, 0, 0]).Continuous("b", [0.0, 0, 1, 1])
            .Continuous("x", [0.0, 1, 0, 1]).Build();
        var plan = new RegressionSpec(design, Response.Gaussian([1e12, 1e12 + 1, 1e12, 1e12 + 1]), Link.Identity);

        // One copy of the two pairs has a squared distance of one.
        AssertRelative(5.0, PlannedTermTest.Create(plan, design.Schema.Term("x"), 1).GetResult(5).Noncentrality, 1e-3);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1e-300)]
    [InlineData(double.Epsilon)]
    public void MeansThatTheModelMisses_AreRefusedInAnyUnits(double unit)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0.0, 0, 0, 1, 1, 1]).Build();
        var plan = new RegressionSpec(design, Response.Gaussian([0.0, 0, unit, unit, unit, unit]), Link.Identity);
        var error = Assert.Throws<ArgumentException>(() => PlannedTermTest.Create(plan, design.Schema.Term("x"), unit));
        Assert.Contains("cannot give the expected means", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FindSize_GivesTheFirstSizeThatIsLargeEnough()
    {
        foreach (var (term, standardDeviation) in new[] { ("group", 2.0), ("group", 9.0), ("score", 1.0), ("score", 30.0) })
        {
            foreach (var level in new[] { 0.001, 0.05, 0.4 })
            {
                var test = Create(CreatePlan([3, 1.5, 2, -1]), term, standardDeviation, level);
                var powers = Enumerable.Range(1, 150).Select(size => test.GetPower(size)).ToArray();
                for (var i = 1; i < powers.Length; i++)
                {
                    Assert.True(powers[i] >= powers[i - 1] - 1e-14, $"The power falls at size {i + 1}.");
                }

                foreach (var target in new[] { 0.41, 0.8, 0.9, 0.999 })
                {
                    var found = test.FindSize(target, largestSize: powers.Length);
                    var index = Array.FindIndex(powers, power => power >= target);
                    Assert.Equal(index < 0 ? (int?)null : index + 1, found.Size);
                    Assert.Equal(index < 0 ? PlannedSizeStatus.LargestSizeTooSmall : PlannedSizeStatus.Found, found.Status);
                    Assert.Equal(index < 0 ? powers[^1] : powers[index], found.Probability);
                    Assert.Equal((1.0, target, powers.Length), (found.Ceiling, found.Target, found.LargestSize));
                    Assert.Null(found.Effect);
                }
            }
        }
    }

    [Fact]
    public void AsManyCoefficientsAsRows_NeedTwoCopies()
    {
        var design = new DesignMatrixBuilder().Intercept().Categorical("group", ["a", "b", "c"], ["a", "b", "c"]).Build();
        var plan = new RegressionSpec(design, Response.Gaussian([0.0, 5, 9]), Link.Identity);
        var test = PlannedTermTest.Create(plan, design.Schema.Term("group"), 0.1);

        var error = Assert.Throws<ArgumentOutOfRangeException>(() => test.GetPower());
        Assert.Contains("as many coefficients as rows", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => test.GetResult());
        Assert.Throws<ArgumentOutOfRangeException>("largestSize", () => test.FindSize(0.8, largestSize: 1));
        Assert.Equal(3, test.GetResult(2).DenominatorDegreesOfFreedom);
        Assert.Equal(2, test.FindSize(0.8).Size);
    }

    [Fact]
    public void Result_HoldsEverythingItWasCalculatedFrom()
    {
        var test = Create(CreatePlan([3, 1.5, 2, -1]), "group", 2.5, 0.01);
        Assert.Equal(("group", 2.5, 0.01), (test.Term.Name, test.StandardDeviation, test.Level));

        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var result = test.GetResult(4);
            var share = result.ExplainedShare.ToString("R", CultureInfo.InvariantCulture);
            var text = $"F-test of the term 'group' with 2 of 4 coefficients, level 0.01, standard deviation 2.5, explained share {share} in copies of 9 rows";
            Assert.Equal((text, text, text), (test.ToString(), result.Test, test.FindSize(0.8).Test));
            Assert.Equal((4, 36L, 32L), (result.Size, result.RowCount, result.DenominatorDegreesOfFreedom));

            // The text is enough to calculate the power again.
            var noncentrality = 36 * result.ExplainedShare / (1 - result.ExplainedShare);
            AssertRelative(result.Noncentrality, noncentrality, 1e-13);
            var critical = new FDistribution(2, 32).UpperQuantile(0.01);
            AssertRelative(result.Power, new NoncentralFDistribution(2, 32, noncentrality).UpperProbability(critical), 1e-12);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void MeansThatTheModelCannotGive_AreRefused()
    {
        var plan = CreatePlan([3, 1.5, 2, -1]);
        var means = ((GaussianResponse)plan.Response).Values.ToArray();
        means[7] += 3;
        var error = Assert.Throws<ArgumentException>("plan", () => Create(plan.WithResponse(Response.Gaussian(means)), "score", 2));
        Assert.Contains("at row 7", error.Message, StringComparison.Ordinal);

        // Rounding to four digits after the point is not a missing term.
        means[7] -= 3;
        var rounded = plan.WithResponse(Response.Gaussian(means.Select((mean, i) => mean + (i % 2 == 0 ? 5e-5 : -5e-5)).ToArray()));
        Assert.Equal(Create(plan, "score", 2).GetPower(2), Create(rounded, "score", 2).GetPower(2), 1e-4);
    }

    [Fact]
    public void PlansWithoutASuitableTest_AreRefused()
    {
        var plan = CreatePlan([3, 1.5, 2, -1]);
        var schema = plan.Design.Schema;
        var term = schema.Term("group");

        Assert.Throws<ArgumentNullException>("plan", () => PlannedTermTest.Create(null!, term, 1));
        Assert.Throws<ArgumentNullException>("term", () => PlannedTermTest.Create(plan, null!, 1));
        foreach (var value in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("standardDeviation", () => PlannedTermTest.Create(plan, term, value));
        }

        foreach (var value in new[] { 0.0, 1e-13, 0.5, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => PlannedTermTest.Create(plan, term, 1, value));
        }

        // A term of another plan, the only term, and a term that an interaction needs.
        Assert.Throws<ArgumentException>("term", () => PlannedTermTest.Create(plan, CreatePlan([0, 0, 0, 0]).Design.Schema.Term("group"), 1));
        var single = new DesignMatrixBuilder(3).Intercept().Build();
        Assert.Throws<ArgumentException>("term", () => PlannedTermTest.Create(
            new RegressionSpec(single, Response.Gaussian([1.0, 1, 1]), Link.Identity), single.Schema.Terms[0], 1));
        var joint = new DesignMatrixBuilder().Intercept().Continuous("score", s_scores).Categorical("group", s_groups, s_levels)
            .Interaction("score", "group").Build();
        Assert.Throws<ArgumentException>("term", () => PlannedTermTest.Create(
            CreatePlan(joint, [3, 1.5, 2, -1, 0.5, -0.25]), joint.Schema.Term("score"), 1));

        // Other responses, missing values and columns that repeat each other.
        var counts = new RegressionSpec(plan.Design, Response.Poisson([1, 2, 3, 4, 5, 6, 7, 8, 9]), Link.Log);
        Assert.Throws<ArgumentException>("plan", () => PlannedTermTest.Create(counts, term, 1));
        double[] gaps = [1, 2, double.NaN, 4, 5, 6, 7, 8, 9];
        var error = Assert.Throws<ArgumentException>("plan", () => PlannedTermTest.Create(plan.WithResponse(Response.Gaussian(gaps)), term, 1));
        Assert.Contains("Missing", error.Message, StringComparison.Ordinal);
        var twice = new DesignMatrixBuilder().Intercept().Continuous("score", s_scores)
            .Continuous("again", s_scores.Select(x => 2 * x).ToArray()).Build();
        error = Assert.Throws<ArgumentException>("plan", () => PlannedTermTest.Create(
            new RegressionSpec(twice, Response.Gaussian(s_scores), Link.Identity), twice.Schema.Term("again"), 1));
        Assert.Contains("again", error.Message, StringComparison.Ordinal);

        var test = PlannedTermTest.Create(plan, term, 1);
        Assert.Throws<ArgumentOutOfRangeException>("size", () => test.GetPower(0));
        Assert.Throws<ArgumentOutOfRangeException>("size", () => test.GetResult(-1));
        Assert.Throws<ArgumentOutOfRangeException>("target", () => test.FindSize(0.05));
        Assert.Throws<ArgumentOutOfRangeException>("target", () => test.FindSize(1));
        Assert.Throws<ArgumentOutOfRangeException>("largestSize", () => test.FindSize(0.8, largestSize: 0));
    }

    private static RegressionSpec CreatePlan(double[] coefficients, int copies = 1)
    {
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("score", Enumerable.Repeat(s_scores, copies).SelectMany(x => x).ToArray())
            .Categorical("group", Enumerable.Repeat(s_groups, copies).SelectMany(x => x).ToArray(), s_levels).Build();
        return CreatePlan(design, coefficients);
    }

    private static RegressionSpec CreatePlan(DesignMatrix design, double[] coefficients)
    {
        var rows = new RegressionSpec(design, Response.Gaussian(new double[design.RowCount]), Link.Identity);
        return rows.WithResponse(Response.Gaussian(rows.PredictMean(design.Schema.BindCoefficients(coefficients))));
    }

    private static Term GetTerm(RegressionSpec plan, string name) => plan.Design.Schema.Terms.Single(term => term.Name == name);

    private static PlannedTermTest Create(RegressionSpec plan, string term, double standardDeviation, double level = 0.05) =>
        PlannedTermTest.Create(plan, GetTerm(plan, term), standardDeviation, level);

    private static void AssertRelative(double expected, double actual, double limit) =>
        Assert.True(Math.Abs(actual - expected) <= limit * Math.Abs(expected), $"Expected {expected:R}, got {actual:R}.");

    private static void AssertShare(double expected, int count, int total)
    {
        var error = 4 * Math.Sqrt(expected * (1 - expected) / total);
        Assert.InRange(count / (double)total, expected - error, expected + error);
    }
}
