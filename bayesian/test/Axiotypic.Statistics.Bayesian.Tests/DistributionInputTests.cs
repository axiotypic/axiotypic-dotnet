// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class DistributionInputTests
{
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ADistributionNamesEachInvalidNumberEvenBesideAnExpression(double bad)
    {
        var x = Expr.Constant(1);
        Assert.Throws<ArgumentOutOfRangeException>("mean", () => new Normal(bad, 1));
        Assert.Throws<ArgumentOutOfRangeException>("mean", () => new Normal(bad, x));
        Assert.Throws<ArgumentOutOfRangeException>("standardDeviation", () => new Normal(0, bad));
        Assert.Throws<ArgumentOutOfRangeException>("standardDeviation", () => new Normal(x, bad));
        Assert.Throws<ArgumentOutOfRangeException>("logMean", () => new LogNormal(bad, 1));
        Assert.Throws<ArgumentOutOfRangeException>("logMean", () => new LogNormal(bad, x));
        Assert.Throws<ArgumentOutOfRangeException>("logStandardDeviation", () => new LogNormal(0, bad));
        Assert.Throws<ArgumentOutOfRangeException>("logStandardDeviation", () => new LogNormal(x, bad));
        Assert.Throws<ArgumentOutOfRangeException>("alpha", () => new Beta(bad, 1));
        Assert.Throws<ArgumentOutOfRangeException>("alpha", () => new Beta(bad, x));
        Assert.Throws<ArgumentOutOfRangeException>("beta", () => new Beta(1, bad));
        Assert.Throws<ArgumentOutOfRangeException>("beta", () => new Beta(x, bad));
        Assert.Throws<ArgumentOutOfRangeException>("alpha", () => new BetaBinomial(bad, 1));
        Assert.Throws<ArgumentOutOfRangeException>("alpha", () => new BetaBinomial(bad, x));
        Assert.Throws<ArgumentOutOfRangeException>("beta", () => new BetaBinomial(1, bad));
        Assert.Throws<ArgumentOutOfRangeException>("beta", () => new BetaBinomial(x, bad));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => new HalfNormal(bad));
        Assert.Throws<ArgumentOutOfRangeException>("probability", () => new Binomial(bad));
        Assert.Throws<ArgumentOutOfRangeException>("rate", () => new Poisson(bad));
    }

    [Fact]
    public void NullExpressionsAndMissingInputsNameTheArgument()
    {
        Expr missing = null!;
        Assert.Throws<ArgumentNullException>("mean", () => new Normal(missing, 1));
        Assert.Throws<ArgumentNullException>("standardDeviation", () => new Normal(1, missing));
        Assert.Throws<ArgumentNullException>("logMean", () => new LogNormal(missing, 1));
        Assert.Throws<ArgumentNullException>("logStandardDeviation", () => new LogNormal(1, missing));
        Assert.Throws<ArgumentNullException>("alpha", () => new Beta(missing, 1));
        Assert.Throws<ArgumentNullException>("beta", () => new Beta(1, missing));
        Assert.Throws<ArgumentNullException>("alpha", () => new BetaBinomial(missing, 1));
        Assert.Throws<ArgumentNullException>("beta", () => new BetaBinomial(1, missing));
        Assert.Throws<ArgumentNullException>("scale", () => new HalfNormal(missing));
        Assert.Throws<ArgumentNullException>("probability", () => new Binomial(missing));
        Assert.Throws<ArgumentNullException>("rate", () => new Poisson(missing));
        Assert.Throws<ArgumentNullException>("rate", () => new Poisson(default));
    }

    [Fact]
    public void MixedAndExplicitInputsGiveTheSameTargetAndSavedPriorDraws()
    {
        static Model Build(bool mixed)
        {
            var model = new Model();
            var scale = model.Parameter("scale", new HalfNormal(1));
            var mu = model.Parameter("mu", mixed ? new Normal(0, scale) : new Normal(Expr.Constant(0), scale));
            var shape = model.Parameter("shape",
                mixed ? new LogNormal(mu, 0.5) : new LogNormal(mu, Expr.Constant(0.5)));
            var rate = model.Parameter("rate", mixed ? new Beta(shape, 8) : new Beta(shape, Expr.Constant(8)));
            model.Observe("y", new Normal(rate, scale), [0.25]);
            return model;
        }

        var expected = Build(false);
        var actual = Build(true);
        double[] point = [0.3, 0.25, -0.5, 1.5];
        var left = new double[point.Length];
        var right = new double[point.Length];
        Assert.Equal(expected.Compile().Evaluate(point, left), actual.Compile().Evaluate(point, right));
        Assert.Equal(left, right);

        using var first = new MemoryStream();
        using var second = new MemoryStream();
        var token = TestContext.Current.CancellationToken;
        expected.SamplePrior(32, 13, token).Save(first);
        actual.SamplePrior(32, 13, token).Save(second);
        Assert.Equal(first.ToArray(), second.ToArray());
    }
}
