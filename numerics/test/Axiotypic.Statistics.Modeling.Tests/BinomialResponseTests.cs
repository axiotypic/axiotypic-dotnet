// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Modeling;

public sealed class BinomialResponseTests
{
    [Fact]
    public void BuilderDirectAndReusableFormulasPreserveCountsAndOffsets()
    {
        var age = Series.Create([8d, 10, 12], name: "age");
        var y = Series.Create([1, 2, 4], name: "hits");
        var n = Series.Create([2, 5, 9], name: "n");
        var baseline = Series.Create([1d, 0, -1], name: "base");
        DataFrame frame = [age, y, n, baseline];
        var direct = Binomial(y, n).On(Intercept + Continuous(age, Center.Mean), offset: Offset.Fixed(baseline));
        var recipe = Formula.Binomial("hits", "n").On(Formula.Intercept + Formula.Continuous<double>("age", Center.Mean),
            offset: Formula.FixedOffset("base"));
        var design = new DesignMatrixBuilder().Intercept().Continuous(age, Center.Mean).Build();
        var built = new RegressionSpec(design, Response.Binomial(y, n), Link.Logit, Offset.Fixed(baseline));
        var bound = recipe.Bind(frame);
        y[0] = 0;
        n[2] = 10;
        foreach (var spec in new[] { built, direct, bound })
        {
            var counts = Assert.IsType<BinomialResponse>(spec.Response);
            Assert.Equal([1, 2, 4], counts.Successes.ToArray());
            Assert.Equal([2, 5, 9], counts.Trials.ToArray());
            Assert.Equal(3, counts.Count);
            Assert.Equal(Family.Binomial, counts.Family);
            Assert.Equal(Math.Log(126), counts.LogCombinations(2), 12);
            var p = spec.PredictMean(spec.Design.Schema.BindCoefficients([0, 1]));
            Assert.Equal(1 / (1 + Math.E), p[0], 12);
            Assert.Equal(0.5, p[1]);
            Assert.Equal(1 / (1 + Math.Exp(-1)), p[2], 12);
            Assert.Same(counts, spec.Without(spec.Design.Schema.Term("age")).Response);
        }

        Assert.Equal(0, ((BinomialResponse)recipe.Bind(frame).Response).Successes[0]);
    }

    [Fact]
    public void MissingCountsRemainDistinctFromZerosAndFromMissingDenominators()
    {
        var y = Series.Create<NaInt<int>>([0, NaInt<int>.Na, 2], name: "hits");
        var n = Series.Create<NaInt<int>>([1, 3, NaInt<int>.Na], name: "total");
        var spec = Binomial(y, n).On(Intercept);
        var response = Assert.IsType<BinomialResponse>(spec.Response);
        Assert.Equal([false, true, false], response.MissingSuccesses.ToArray());
        Assert.Equal([false, false, true], response.MissingTrials.ToArray());
        Assert.Equal([new MissingObservation("hits", 1), new MissingObservation("total", 2)], spec.Missing);
        Assert.True(double.IsNaN(response.LogCombinations(1)));
        DataFrame frame = [y, n];
        Assert.Equal(spec.Missing, Formula.Binomial<NaInt<int>, NaInt<int>>("hits", "total")
            .On(Formula.Intercept).Bind(frame).Missing);
    }

    [Fact]
    public void ARowCanHaveNoTrials()
    {
        var y = Series.Create<NaInt<int>>([0, 2, 0], name: "hits");
        var n = Series.Create<NaInt<int>>([0, 5, NaInt<int>.Na], name: "total");
        DataFrame frame = [y, n];
        foreach (var spec in new[] { Binomial(y, n).On(Intercept),
            Formula.Binomial<NaInt<int>, NaInt<int>>("hits", "total").On(Formula.Intercept).Bind(frame) })
        {
            // Zero is a known number of trials, so it differs from a missing one.
            Assert.Equal([new MissingObservation("total", 2)], spec.Missing);
            var response = Assert.IsType<BinomialResponse>(spec.Response);
            Assert.Equal([false, false, true], response.MissingTrials.ToArray());
            Assert.Equal(0, response.Trials[0]);
            Assert.Equal(0, response.LogCombinations(0));
        }

        var complete = Binomial(Series.Create([0, 2], name: "hits"), Series.Create([0, 5], name: "total")).On(Intercept);
        Assert.Equal([5, 0], Assert.IsType<BinomialResponse>(complete.SelectRows([1, 0]).Response).Trials.ToArray());
    }

    [Fact]
    public void ChangingTheNumberOfTrialsLeavesTheLogOddsAndProbabilityAlone()
    {
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Binomial([6, 1], [20, 5]), Link.Logit);
        var logOdds = Math.Log(3d / 7);
        var beta = design.Schema.BindCoefficients([logOdds]);
        var eta = spec.LinearPredictor(beta);

        Assert.Equal([logOdds, logOdds], eta);
        Assert.Equal(0.3, spec.InverseLink(eta[0]), 1e-12);
        Assert.Equal(spec.PredictMean(beta), Array.ConvertAll(eta, spec.InverseLink));
    }

    [Fact]
    public void BernoulliIsOneTrialAndLogitIsStableInBothTails()
    {
        var y = Series.Create([0, 1], name: "y");
        var x = Series.Create([-1000d, 1000], name: "x");
        DataFrame frame = [y, x];
        foreach (var spec in new[] { Bernoulli(y).On(x), Binomial(y, 1).On(x),
            Formula.Bernoulli("y").On(Formula.Continuous<double>("x")).Bind(frame) })
        {
            Assert.Equal([1, 1], ((BinomialResponse)spec.Response).Trials.ToArray());
            var beta = spec.Design.Schema.BindCoefficients([1]);
            var eta = spec.LinearPredictor(beta);
            Assert.Equal([-1000, 1000], eta);
            Assert.Equal([0, 1], Array.ConvertAll(eta, spec.InverseLink));
            Assert.Equal([0, 1], spec.PredictMean(beta));
        }
    }

    [Fact]
    public void LargeCountsRetainTheLogBinomialConstant()
    {
        var counts = Response.Binomial([32, 50], [int.MaxValue, 100]);
        Assert.Equal(Enumerable.Range(1, 32).Sum(i => Math.Log((int.MaxValue - 32d + i) / i)), counts.LogCombinations(0), 10);
        Assert.Equal(66.78384165201743, counts.LogCombinations(1), 11);
        Assert.Equal(0, Response.Bernoulli<double>([-0d]).Successes[0]);
    }

    [Fact]
    public void InvalidCountsLinksAndDuplicateInputRolesAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Response.Binomial([0], 0));
        Assert.Throws<ArgumentException>(() => Response.Bernoulli([2]));
        Assert.Throws<ArgumentException>(() => Response.Binomial([-1], 1));
        Assert.Throws<ArgumentException>(() => Response.Binomial([2], [1]));
        Assert.Contains("0 ≤ 'successes' ≤ 'trials' at row 1",
            Assert.Throws<ArgumentException>(() => Response.Binomial([0, 1], [0, 0])).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => Response.Binomial([0], [-1]));
        Assert.Throws<ArgumentException>(() => Response.Binomial([0, 1], [1]));
        Assert.Throws<ArgumentException>(() => Response.Binomial<double>([1.5], 2));
        Assert.Throws<ArgumentException>(() => Response.Binomial<long>([2147483648L], 2));
        var y = Formula.Binomial("hits", "n");
        Assert.Throws<ArgumentException>(() => y.On(Formula.Intercept, Link.Identity));
        Assert.Throws<ArgumentException>(() => y.On(Formula.Continuous<int>("n")));
        Assert.Throws<ArgumentException>(() => y.On(Formula.Intercept, offset: Formula.FixedOffset("n")));
        Assert.Throws<ArgumentException>(() => Formula.Binomial("n", "n").On(Formula.Intercept));
        var design = new DesignMatrixBuilder(1).Intercept().Build();
        Assert.Throws<ArgumentException>(() => new RegressionSpec(design, Response.Bernoulli([1]), Link.Identity));
        Assert.Throws<ArgumentException>(() => new RegressionSpec(design, Response.Gaussian([1]), Link.Logit));
    }
}
