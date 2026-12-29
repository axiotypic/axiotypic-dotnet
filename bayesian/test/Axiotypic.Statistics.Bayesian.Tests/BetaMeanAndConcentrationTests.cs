// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class BetaMeanAndConcentrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DensityAndGradientsMatchTheShapesWithEitherInputShared(bool commonMean)
    {
        var pair = new Dimension("row", 2);
        var actual = Build(true);
        var expected = Build(false);
        double[] point = commonMean ? [0.25, 8, 4, -0.7, 0.4] : [0.25, 0.75, 8, -0.7, 0.4];
        var gradient = new double[point.Length];
        var reference = new double[point.Length];
        Assert.Equal(expected.Evaluate(point, reference), actual.Evaluate(point, gradient));
        Assert.Equal(reference, gradient);
        GraphTests.CheckGradient(actual, point);

        CompiledModel Build(bool useMean)
        {
            var model = new Model();
            var m = model.FreeParameter("mean", commonMean ? null : pair);
            var k = model.FreeParameter("size", commonMean ? pair : null);
            var shares = useMean ? Beta.FromMeanAndConcentration(m, k) : new Beta(m * k, (1 - m) * k);
            var counts = useMean ? BetaBinomial.FromMeanAndConcentration(m, k) : new BetaBinomial(m * k, (1 - m) * k);
            model.Parameter("rate", shares, pair);
            model.Observe("shares", shares, [0.2, 0.6]);
            model.Observe("hits", counts, Response.Binomial([2, 5], [6, 7]));
            return model.Compile();
        }
    }

    [Fact]
    public void AUniformConcentrationAndALogisticMeanKeepTheirOwnGradients()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Uniform(0, 1));
        var size = model.Parameter("size", new Uniform(1, 3));
        model.Observe("share", Beta.FromMeanAndConcentration(mean, size), [0.2]);
        var target = model.Compile();
        // At the midpoints the shapes are both one. Only the two uniform priors on logit coordinates contribute.
        Assert.Equal(-2 * Math.Log(4), target.Evaluate([0, 0], new double[2]), 12);
        GraphTests.CheckGradient(target, [-0.7, 0.4]);
    }

    [Fact]
    public void PointwiseLogProbabilitiesAndUpdatesMatchTheShapes()
    {
        var token = TestContext.Current.CancellationToken;
        var counts = Response.Binomial([2, 0, 7], [6, 0, 9]);
        var mean = Expr.Constant([0.25, 0.5, 0.75]);
        var model = new Model();
        var k = model.Parameter("size", new LogNormal(2, 0.5));
        model.Observe("hits", BetaBinomial.FromMeanAndConcentration(mean, k), counts);
        model.Observe("shapes", new BetaBinomial(mean * k, (1 - mean) * k), counts);
        var fit = model.Sample(new NutsOptions(27) { Chains = 1, Warmup = 50, Draws = 20 }, cancellationToken: token);
        var actual = model.LogLikelihood(fit, "hits", token);
        var expected = model.LogLikelihood(fit, "shapes", token);
        Assert.Equal("BetaBinomial", actual.Distribution);
        Assert.Equal(LikelihoodKind.Probability, actual.Kind);
        for (var i = 0; i < fit.Draws; i++)
        {
            for (var row = 0; row < counts.Count; row++)
            {
                Assert.Equal(expected.AsTensorSpan()[0, i, row], actual.AsTensorSpan()[0, i, row]);
            }
        }

        Assert.Equal(Weights(false), Weights(true));

        double[] Weights(bool useMean)
        {
            var batch = fit.BeginUpdate();
            var size = batch.Retain("size");
            var distribution = useMean ? BetaBinomial.FromMeanAndConcentration(mean, size)
                : new BetaBinomial(mean * size, (1 - mean) * size);
            batch.Observe("more", distribution, counts);
            return batch.Update(smooth: false, cancellationToken: token).Weights();
        }
    }

    [Fact]
    public void AComplementAndALookupKeepBothTailsForABetaPriorAndData()
    {
        var model = new Model();
        var pair = new Dimension("row", 2);
        var logits = model.FreeParameter("logits", pair);
        var mean = Functions.Gather(1 - Functions.Logistic(logits), [1, 0]);
        var shares = Beta.FromMeanAndConcentration(mean, Expr.Constant([4, 8]));
        model.Parameter("rate", shares, pair);
        model.Observe("values", shares, [0.7, 0.2]);
        var reference = new Model();
        var small = Math.Exp(-200);
        var shapes = new Beta(Expr.Constant([4, 8 * small]), Expr.Constant([4 * small, 8]));
        reference.Parameter("rate", shapes, pair);
        reference.Observe("values", shapes, [0.7, 0.2]);
        var expected = reference.Compile().Evaluate([0.5, -0.4], new double[2]);
        double[] point = [200, -200, 0.5, -0.4];
        Assert.Equal(expected, model.Compile().Evaluate(point, new double[4]), 10);
        GraphTests.CheckGradient(model.Compile(), point);
    }

    [Theory]
    [InlineData(-800, 1)]
    [InlineData(800, 0)]
    public void ARepresentableShapeSurvivesAProbabilityThatRoundsToZero(double logit, int successes)
    {
        var model = new Model();
        var mean = Functions.Logistic(model.FreeParameter("logit"));
        var size = model.FreeParameter("size");
        model.Observe("hit", BetaBinomial.FromMeanAndConcentration(mean, size), Response.Binomial([successes], 1));
        // With one trial the rare outcome has log probability −800 and its slope is ±1 to double precision.
        var gradient = new double[2];
        var target = model.Compile();
        Assert.Equal(-800, target.Evaluate([logit, 1e100], gradient), 1e-10);
        Assert.Equal(successes == 1 ? 1 : -1, gradient[0], 1e-12);
        Assert.InRange(Math.Abs(gradient[1]), 0, 1e-112);
        // At unit concentration the small shape itself rounds to zero.
        Assert.Equal(double.NegativeInfinity, target.Evaluate([logit, 1], gradient));
    }

    [Fact]
    public void InvalidConstantsNameTheFactoryArgument()
    {
        Check((m, k) => Beta.FromMeanAndConcentration(m, k));
        Check((m, k) => BetaBinomial.FromMeanAndConcentration(m, k));

        static void Check(Action<DistributionInput, DistributionInput> create)
        {
            var x = new Model().FreeParameter("x");
            Assert.Throws<ArgumentNullException>("mean", () => create(null!, 8));
            Assert.Throws<ArgumentNullException>("concentration", () => create(0.25, null!));
            foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1, 0 })
            {
                Assert.Throws<ArgumentOutOfRangeException>("mean", () => create(bad, x));
                Assert.Throws<ArgumentOutOfRangeException>("concentration", () => create(x, bad));
            }

            Assert.Throws<ArgumentOutOfRangeException>("mean", () => create(Expr.Constant([0.5, 1]), 8));
            Assert.Throws<ArgumentOutOfRangeException>("concentration", () => create(0.5, Expr.Constant([8, 0])));
            Assert.Throws<ArgumentOutOfRangeException>("concentration", () => create(0.25, double.Epsilon));
            Assert.Throws<ArgumentException>("concentration",
                () => create(Expr.Constant([0.25, 0.75]), Expr.Constant([1, 2, 3])));
        }
    }

    [Fact]
    public void TheOriginalInputsMustHaveTheSameElementOrder()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Beta(2, 6), new Dimension("row", ["A", "B"]));
        var size = model.Parameter("size", new HalfNormal(1), new Dimension("row", ["B", "A"]));
        var prior = Beta.FromMeanAndConcentration(mean, size);
        var counts = BetaBinomial.FromMeanAndConcentration(mean, size);
        Assert.Throws<ArgumentException>("prior", () => model.Parameter("rates", prior, new Dimension("row", 2)));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("hits", counts, [10, 10]));
    }

    [Theory]
    [InlineData(0, 8)]
    [InlineData(1, 8)]
    [InlineData(0.5, 0)]
    [InlineData(0.5, -1)]
    [InlineData(0.25, double.Epsilon)]
    public void InvalidExpressionsRejectThePosition(double mean, double concentration)
    {
        var model = new Model();
        var m = model.FreeParameter("mean");
        var k = model.FreeParameter("size");
        model.Observe("share", Beta.FromMeanAndConcentration(m, k), [0.5]);
        Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([mean, concentration], new double[2]));
    }
}
