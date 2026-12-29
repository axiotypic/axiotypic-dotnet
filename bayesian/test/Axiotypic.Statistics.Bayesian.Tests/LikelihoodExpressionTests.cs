// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class LikelihoodExpressionTests
{
    [Fact]
    public void OnlyTheSelectedTermsContributeAndTheObservationsAreCopied()
    {
        var model = new Model();
        var mean = model.FreeParameter("mean");
        double[] values = [1, 4];
        var normal = new Normal(mean, 2);
        var terms = normal.LogDensities(values);
        Array.Fill(values, double.NaN);
        var converted = normal.LogDensities<decimal>([1, 4]);
        model.AddLogDensity(Gather(terms, [1]) + Gather(converted, [0]));
        var gradient = new double[1];
        var actual = model.Compile().Evaluate([2], gradient);
        Assert.Equal(-Math.Log(8 * Math.PI) - 5.0 / 8, actual, 1e-12);
        Assert.Equal(0.25, gradient[0], 1e-12);
    }

    [Fact]
    public void CountAndCategoryTermsIncludeTheCombinatorialFactors()
    {
        var model = new Model();
        var p = model.FreeParameter("p");
        var successes = new Binomial(p).LogProbabilities(Response.Binomial([0, 2], [0, 3]));
        var categories = new DirichletMultinomial(1, 1).LogProbabilities(Response.Multinomial([[1, 2], [0, 0]]));
        CountRange[] counts = [new(0, 1), new(2)];
        var ranges = new Poisson(1).LogProbabilities(counts);
        Array.Clear(counts);
        model.AddLogDensity(Sum(successes + categories + ranges));
        var gradient = new double[1];
        var actual = model.Compile().Evaluate([0.5], gradient);

        // Two successes among three, a uniform split of three, then P(0 or 1) and P(2).
        Assert.Equal(Math.Log(3.0 / 8 * 0.25) - 2, actual, 1e-12);
        Assert.Equal(2, gradient[0], 1e-12);
    }

    [Fact]
    public void AJointNormalTermIncludesOnlyTheObservedColumnsOfOneRow()
    {
        var model = new Model();
        var mean = model.FreeParameter("mean");
        var distribution = MultivariateNormal.FromFactors(mean, [[0], [0]], 1);
        double[] data = [0, 1, double.NaN, 4];
        var terms = distribution.LogDensities(new ReadOnlyTensorSpan<double>(data, [2, 2]));
        Assert.Equal(2, terms.Length);
        Array.Clear(data);
        model.AddLogDensity(Gather(terms, [1]));
        var gradient = new double[1];
        var actual = model.Compile().Evaluate([2], gradient);
        Assert.Equal(-2 - 0.5 * Math.Log(2 * Math.PI), actual, 1e-12);
        Assert.Equal(2, gradient[0], 1e-12);
    }

    [Fact]
    public void AnImpossibleComponentHasNoShareEvenWhenTheOtherProbabilityUnderflows()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        var counts = Response.Poisson([1, 2]);
        var impossible = new Poisson(0).LogProbabilities(counts);
        var possible = new Poisson(Exp(x)).LogProbabilities(counts);
        model.AddLogDensity(Sum(LogAddExp(impossible, possible) - Math.Log(2)));
        var gradient = new double[1];
        var actual = model.Compile().Evaluate([-800], gradient);
        Assert.Equal(-2400 - 3 * Math.Log(2), actual, 1e-10);
        Assert.Equal(3, gradient[0], 1e-12);
    }

    [Fact]
    public void TermsRequireCompatibleInputsAndCompleteData()
    {
        var one = new Model().FreeParameter("x");
        var other = new Model().FreeParameter("x");
        Assert.Throws<ArgumentException>(() => new Normal(one, other).LogDensities([0.0]));
        Assert.Throws<ArgumentException>(() => new Model().AddLogDensity(new Normal(one, 1).LogDensities([0.0])));
        Assert.Throws<ArgumentException>("observed", () => new Beta(1, 1).LogDensities([0.0]));
        Assert.Throws<ArgumentException>("observed", () => new Normal(0, 1).LogDensities([double.NaN]));
        var poisson = new Poisson(Expr.Constant([1, 2]));
        Assert.Throws<ArgumentException>("counts", () => poisson.LogProbabilities(Response.Poisson([1])));
        Assert.Throws<ArgumentException>("counts", () => poisson.LogProbabilities(Response.Poisson<double>([1, double.NaN])));
        Assert.Throws<ArgumentException>("counts", () => new Binomial(0.5).LogProbabilities(Response.Binomial<double>([double.NaN], 2)));
        var negativeBinomial = new NegativeBinomial(Expr.Constant([1, 2]), 2);
        Assert.Throws<ArgumentException>("counts", () => negativeBinomial.LogProbabilities([new CountRange(0, 1)]));
        Assert.Throws<ArgumentOutOfRangeException>("counts", () => poisson.LogProbabilities(Array.Empty<CountRange>()));
        var split = new DirichletMultinomial(1, 2);
        Assert.Throws<ArgumentException>("counts", () => split.LogProbabilities(Response.Multinomial([[1, 2, 3]])));
    }
}
