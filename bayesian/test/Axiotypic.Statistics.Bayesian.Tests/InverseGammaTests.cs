// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Draws, means, fits and saved draws of the inverse gamma distribution.</summary>
/// <remarks><see cref="DistributionReferenceTests"/> checks its density.</remarks>
public sealed class InverseGammaTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void PriorDrawsHaveTheKnownMeanAndProbabilities()
    {
        const int Count = 40_000;
        var model = new Model();
        model.Parameter("x", new InverseGamma(shape: 3, scale: 1));
        var draws = model.SamplePrior(Count, 1597, Token)["x"].Draws();

        // The mean is 1 / (3 - 1), and the variance is 1 / ((3 - 1)² (3 - 2)).
        Assert.InRange(Math.Abs(draws.Average() - 0.5), 0, 5 * Math.Sqrt(0.25 / Count));

        // X is at most x where a gamma value of shape 3 is at least z = 1 / x. That has the probability that a Poisson
        // count with mean z is at most 2.
        foreach (var x in new[] { 0.15, 0.25, 0.4, 0.8, 2 })
        {
            var z = 1 / x;
            var p = Math.Exp(-z) * (1 + z + (z * z / 2));
            var error = Math.Abs(draws.Count(draw => draw <= x) - (p * Count));
            Assert.InRange(error, 0, 5 * Math.Sqrt(Count * p * (1 - p)));
        }
    }

    [Fact]
    public void ADrawIsTheReciprocalOfAGammaDrawForEachRow()
    {
        static double[] Draw(Func<Expr, RealDistribution> law)
        {
            var model = new Model();
            var scale = model.Parameter("scale", new LogNormal(0, 0.5), new Dimension("site", 3));
            model.Parameter("x", law(scale), new Dimension("site", 3));
            var draws = model.SamplePrior(50, 8, Token)["x"];
            return [.. Enumerable.Range(0, 3).SelectMany(site => draws.Draws(site))];
        }

        var shape = Expr.Constant([0.3, 1, 40]);
        var reciprocals = Draw(scale => new Gamma(shape, scale));
        foreach (var (i, x) in Draw(scale => new InverseGamma(shape, scale)).Index())
        {
            Assert.Equal(1, x * reciprocals[i], 1e-12);
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(0.4, false)]
    public void AShapeOfOneOrLessHasNoMean(double shape, bool parameter)
    {
        var model = new Model();
        var scale = model.Parameter("scale", new LogNormal(0, 1));
        DistributionInput input = parameter ? shape + (0 * scale) : shape;
        model.Outcome("y", new InverseGamma(input, scale), 1);
        var source = model.SamplePrior(50, 234, Token);
        var error = Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(source, Token));
        Assert.Equal("The mean of 'y' does not exist or is not finite at chain 0, draw 0. " +
            "An inverse gamma distribution has a mean only if its shape is more than 1.", error.Message);
        Assert.All(model.Simulate(source, 12, Token)["y"].Draws(), y => Assert.InRange(y, double.Epsilon, double.MaxValue));
    }

    // The mean exists here, but it is too large for a double. The shape is not the cause.
    [Fact]
    public void AMeanThatOverflowsDoesNotBlameTheShape()
    {
        var token = Token;
        string Message(double[] shapes, double[] scales)
        {
            var model = new Model();
            var unit = model.Parameter("unit", new Uniform(0.99, 1));
            model.Outcome("y", new InverseGamma(Expr.Constant(shapes), scales[0] == 0 ? unit : unit * Expr.Constant(scales)),
                shapes.Length);
            var source = model.SamplePrior(5, 3, token);
            return Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(source, token)).Message;
        }

        const string Condition = " An inverse gamma distribution has a mean only if its shape is more than 1.";
        const string Failure = "The mean of 'y' does not exist or is not finite at chain 0, draw 0.";
        Assert.Equal(Failure, Message([1.5], [1e308]));
        // The message explains the first row that fails.
        Assert.Equal(Failure, Message([3, 1.5, 1], [1, 1e308, 1]));
        Assert.Equal(Failure + Condition, Message([3, 1, 1.5], [1, 1, 1e308]));

        // A shape that is not a number does not say that it is too small.
        var invalid = new Model();
        var x = invalid.Parameter("x", new Uniform(1, 2));
        invalid.Outcome("y", new InverseGamma(Functions.Sqrt(-x), 1), 1);
        var draws = invalid.SamplePrior(5, 3, token);
        Assert.Equal(Failure, Assert.Throws<ArithmeticException>(() => invalid.PredictExpectedResponse(draws, token)).Message);
    }

    // The scale derivative here is too large for a double, so the reference file cannot hold this case. It would reject
    // the position, so only the shape is free.
    [Fact]
    public void ASubnormalObservationKeepsItsDensity()
    {
        // With a scale of 3x, the density at x is 3.3 ln 3 - 3 - ln Γ(3.3) - ln x.
        const double X = double.Epsilon;
        const double LogGamma = 0.98709857789473401;
        var model = new Model();
        model.AddLogDensity(new InverseGamma(model.FreeParameter("shape"), 3 * X).LogDensities([X]));
        var expected = (3.3 * Math.Log(3)) - 3 - LogGamma - Math.Log(X);
        Assert.Equal(expected, model.Compile().Evaluate([3.3], new double[1]), 1e-12 * expected);
    }

    // Almost half of this distribution lies above the largest double. Another draw in its place would bias the sample.
    [Fact]
    public void ADrawTooLargeForADoubleIsRefused()
    {
        var model = new Model();
        var law = new InverseGamma(0.001, 0.001);
        model.Outcome("y", law, 1);
        model.Parameter("unit", new Uniform(0, 1));
        var source = model.SamplePrior(50, 7, Token);
        Assert.Throws<ArithmeticException>(() => model.Simulate(source, 12, Token));

        var prior = new Model();
        prior.Parameter("x", law);
        Assert.Throws<ArithmeticException>(() => prior.SamplePrior(50, 7, Token));
    }

    [Fact]
    public void AMeanNeedsAShapeAboveOneInEveryRow()
    {
        var token = Token;
        Predictions Predict(double first)
        {
            var model = new Model();
            var scale = model.Parameter("scale", new LogNormal(0, 1));
            model.Outcome("y", new InverseGamma(Expr.Constant([first, 3]), scale), 2);
            var source = model.SamplePrior(20, 6, token);
            var predictions = model.PredictExpectedResponse(source, token);
            Assert.Equal(source["scale"].Draws().Select(x => x / (first - 1)), predictions["y"].Draws(0));
            Assert.Equal(source["scale"].Draws().Select(x => x / 2), predictions["y"].Draws(1));
            return predictions;
        }

        Predict(1.5);
        Predict(1 + 1e-9);
        Assert.Throws<ArithmeticException>(() => Predict(1));
    }

    // With normal observations around zero and an inverse gamma prior for their variance, the posterior is an inverse
    // gamma too. Its shape is larger by half the number of rows, and its scale by half the sum of squares.
    [Fact]
    public void AFitOfAVarianceMatchesTheKnownPosterior()
    {
        double[] y = [0.4, -1.9, 2.2, 0.7, -0.3, 1.5, -2.6, 0.9];
        var model = new Model();
        var variance = model.Parameter("variance", new InverseGamma(3, 4));
        model.Observe("y", new Normal(0, Functions.Sqrt(variance)), y);
        var fit = model.Sample(new NutsOptions(29) { Chains = 4, Warmup = 500, Draws = 1000 }, cancellationToken: Token);
        Assert.Equal(ParameterTransform.Log, Assert.Single(fit.Parameters).Transform);

        var (shape, scale) = (3 + (y.Length / 2.0), 4 + (y.Sum(value => value * value) / 2));
        var mean = scale / (shape - 1);
        var deviation = mean / Math.Sqrt(shape - 2);
        // Without the change of variables the shape is one larger, which moves the mean by 0.32 standard deviations.
        Assert.InRange(Math.Abs(fit["variance"].Draws().Average() - mean) / deviation, 0, 0.15);
    }

    [Fact]
    public void SavedDrawsGiveTheSamePredictionsAndUpdates()
    {
        var model = new Model();
        var scale = model.Parameter("scale", new InverseGamma(3, 1));
        var time = model.Parameter("time", new InverseGamma(4, scale), new Dimension("site", 2));
        model.Observe("y", new InverseGamma(5, time), [0.3, 0.1]);
        var fit = model.Sample(new NutsOptions(3) { Chains = 2, Warmup = 100, Draws = 50 }, cancellationToken: Token);
        Check(model.SamplePrior(40, 9, Token));
        Check(fit);

        void Check<TDraws>(TDraws draws) where TDraws : ParameterDraws
        {
            var reloaded = SavedPosteriorFiles.Reload(draws);
            SavedPosteriorFiles.AssertSame(draws, reloaded);
            Assert.Equal(model.Simulate(draws, 5, Token)["y"].Draws(1), model.Simulate(reloaded, 5, Token)["y"].Draws(1));
        }

        // The declared density at both sites, with Γ(4) = 6. Only the original fit has it.
        var prior = model.LogPrior(fit, Token)["time"];
        for (var i = 0; i < fit.Draws; i++)
        {
            var draw = fit.GetDraw(1, i);
            var expected = Enumerable.Range(0, 2).Sum(site => (4 * Math.Log(draw["scale"])) - Math.Log(6)
                - (5 * Math.Log(draw["time", site])) - (draw["scale"] / draw["time", site]));
            Assert.Equal(expected, prior[1, i], 1e-10);
        }

        var batch = SavedPosteriorFiles.Reload(fit).BeginUpdate();
        var added = batch.Parameter("added", new InverseGamma(6, batch.Retain("scale")));
        batch.Observe("later", new InverseGamma(3, added), [0.2]);
        var updated = batch.Update(cancellationToken: Token);
        Assert.Equal(updated["added"].Draws().Select(x => x / 2),
            batch.PredictExpectedResponse(updated, Token)["later"].Draws());
    }
}
