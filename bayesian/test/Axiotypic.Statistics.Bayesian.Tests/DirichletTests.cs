// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

public sealed class DirichletTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(30)]
    public void EachDrawAllocatesOneTotalUsingOneFewerCoordinate(int categories)
    {
        var model = new Model();
        var prior = new Dirichlet([.. Enumerable.Repeat<DistributionInput>(0.05, categories)]);
        var p = model.Proportions("p", prior);
        model.Deterministic("log", Functions.Log(p));
        Assert.Equal(categories - 1, model.Compile().CoordinateCount);
        var priorDraws = model.SamplePrior(1000, 1690, Token);
        model.Observe("words", new Multinomial(p), Response.Multinomial([[.. Enumerable.Repeat(1, categories)]]));
        var posterior = model.Sample(new NutsOptions(1690) { Chains = 1, Warmup = 50, Draws = 100 }, cancellationToken: Token);
        CheckDraws(priorDraws, categories);
        CheckDraws(posterior, categories);
    }

    private static void CheckDraws(ParameterDraws draws, int categories)
    {
        Assert.Equal(categories, draws["p"].Length);
        Assert.False(draws["p"].IsDeterministic);
        for (var i = 0; i < draws.Draws; i++)
        {
            var total = 0.0;
            for (var j = 0; j < categories; j++)
            {
                var value = draws["p"].Row(0, i)[j];
                Assert.InRange(value, 0, 1);
                Assert.Equal(value, Math.Exp(draws["log"].Row(0, i)[j]), 1e-14);
                total += value;
            }

            Assert.Equal(1, total, 1e-12);
        }
    }

    [Theory]
    [InlineData(-1000)]
    [InlineData(0.75)]
    [InlineData(800)]
    public void TwoCategoriesGiveTheBetaDensityAndGradient(double logOdds)
    {
        var model = new Model();
        var size = model.FreeParameter("size");
        model.Proportions("p", new Dirichlet(size, 2 * size));
        var other = new Model();
        var a = other.FreeParameter("size");
        other.Parameter("p", new Beta(a, 2 * a));
        var gradient = new double[2];
        var expected = new double[2];
        double[] point = [0.3, logOdds];
        Assert.Equal(other.Compile().Evaluate(point, expected), model.Compile().Evaluate(point, gradient), 1e-12);
        Assert.Equal(expected[0], gradient[0], 1e-12);
        Assert.Equal(expected[1], gradient[1], 1e-12);
    }

    [Fact]
    public void TheGuideFitsTheThreeSharesAndPredictsAfterReloading()
    {
        var model = new Model();
        var mode = new Dimension("mode", ["sign", "speech", "both"]);
        var p = model.Proportions("p", new Dirichlet(2, 3, 4), mode);
        var counts = Response.Multinomial([[10, 20, 30]]);
        model.Observe("words", new Multinomial(p), counts);
        model.Outcome("next", new Multinomial(p), [20]);
        var fit = model.Sample(new NutsOptions(1690), cancellationToken: Token);
        Assert.Equal(["p[sign]", "p[speech]", "p[both]"], fit.Summary(Token).Select(row => row.Name));
        double[] means = [12.0 / 69, 23.0 / 69, 34.0 / 69];
        for (var j = 0; j < means.Length; j++)
        {
            var mean = means[j];
            var summary = fit["p"].Summary(j, 0.9, Token);
            Assert.Equal(mean, summary.Mean, 5 * summary.MonteCarloStandardError);
            // Use the known mean. The mean squared deviation estimates the variance and has its own autocorrelation.
            var squares = fit["p"].ByChain(j).Select(chain => chain.Select(x => (x - mean) * (x - mean)).ToArray()).ToArray();
            CheckMean(squares.SelectMany(x => x).ToArray(), mean * (1 - mean) / 70, ChainDiagnostics.EffectiveSampleSize(squares));
        }

        var loaded = Load<Posterior>(Save(fit));
        Assert.Equal(mode.ElementNames, loaded["p"].Dimension!.ElementNames);
        var again = new Model();
        var shares = again.Proportions("p", new Dirichlet(2, 3, 4), mode);
        again.Outcome("next", new Multinomial(shares), [20]);
        var expected = again.PredictExpectedResponse(loaded, Token)["next"];
        for (var j = 0; j < means.Length; j++)
        {
            Assert.Equal(fit["p"].Draws(j).Select(x => 20 * x), expected.Draws(j));
        }
    }

    [Fact]
    public void FortyThousandDrawsHaveTheDirichletMomentsAndTheIntegratedCountProbabilities()
    {
        const int Draws = 40_000;
        var model = new Model();
        DistributionInput[] shapes = [2, 3, 4];
        var prior = new Dirichlet(shapes);
        shapes[0] = 200;
        var p = model.Proportions("p", prior);
        model.Outcome("words", new Multinomial(p), [6]);
        var draws = model.SamplePrior(Draws, 1690, Token);
        var simulated = model.Simulate(draws, 1691, Token)["words"];
        double[] means = [2.0 / 9, 3.0 / 9, 4.0 / 9];
        for (var j = 0; j < means.Length; j++)
        {
            var x = draws["p"].Draws(j);
            CheckMean(x, means[j], Draws);
            for (var k = 0; k <= j; k++)
            {
                var y = draws["p"].Draws(k);
                var products = x.Zip(y, (u, v) => (u - means[j]) * (v - means[k])).ToArray();
                var covariance = means[j] * ((j == k ? 1 : 0) - means[k]) / 10;
                CheckMean(products, covariance, Draws);
            }
        }

        var frequencies = new int[7 * 7];
        for (var i = 0; i < Draws; i++)
        {
            var row = simulated.Row(0, i);
            Assert.Equal(6, row[0] + row[1] + row[2]);
            frequencies[7 * (int)row[0] + (int)row[1]]++;
        }

        var rows = new List<int[]>();
        for (var i = 0; i <= 6; i++)
        {
            for (var j = 0; j <= 6 - i; j++)
            {
                rows.Add([i, j, 6 - i - j]);
            }
        }

        var integrated = new DirichletMultinomial(2, 3, 4);
        model.Deterministic("reference", integrated.LogProbabilities(Response.Multinomial(rows.ToArray())));
        var terms = model.SamplePrior(1, 42, Token)["reference"].Row(0, 0);
        for (var i = 0; i < rows.Count; i++)
        {
            var probability = Math.Exp(terms[i]);
            var frequency = frequencies[7 * rows[i][0] + rows[i][1]] / (double)Draws;
            Assert.Equal(probability, frequency, 5 * Math.Sqrt(probability * (1 - probability) / Draws));
        }
    }

    [Fact]
    public void EveryRowHasOneJointScoreAndThePriorUsesTheReportedScale()
    {
        var model = new Model();
        var scope = model.Scope("child");
        var p = scope.Proportions("p", new Dirichlet(2, 3, 1));
        var distribution = new Multinomial(p);
        scope.Observe("words", distribution, Response.Multinomial([[2, 0, 1], [0, 0, 0], [1, 1, 1]]));
        scope.Outcome("next", distribution, [0, 5]);
        GraphTests.CheckGradient(model.Compile(), [-1, 1.5]);
        var fit = model.Sample(new NutsOptions(1690) { Chains = 1, Warmup = 100, Draws = 100 }, cancellationToken: Token);
        var scores = model.LogLikelihood(fit, "child.words", Token);
        Assert.Equal("Multinomial", scores.Distribution);
        Assert.Equal(LikelihoodKind.Probability, scores.Kind);
        Assert.Equal([0, 1, 2], scores.Units);
        var terms = scores.AsTensorSpan();
        var prior = model.LogPrior(fit, Token)["child.p"];
        var expected = model.PredictExpectedResponse(fit, Token)["child.next"];
        for (var i = 0; i < fit.Draws; i++)
        {
            var row = fit["child.p"].Row(0, i);
            Assert.Equal(Math.Log(3 * row[0] * row[0] * row[2]), terms[0, i, 0], 1e-12);
            Assert.Equal(0, terms[0, i, 1]);
            Assert.Equal(Math.Log(6 * row[0] * row[1] * row[2]), terms[0, i, 2], 1e-12);
            // The prior density on the shares is 5! / (1! 2! 0!) times p[0] p[1]^2.
            Assert.Equal(Math.Log(60 * row[0] * row[1] * row[1]), prior[0, i], 1e-12);
            Assert.Equal(0, expected.Row(0, i)[0]);
            Assert.Equal(5 * row[1], expected.Row(0, i)[4]);
        }
    }

    [Fact]
    public void BestFitReportsEachShareAndItsStandardError()
    {
        var model = new Model();
        var p = model.Proportions("p", new Dirichlet(2, 3, 4));
        model.Observe("words", new Multinomial(p), Response.Multinomial([[10, 20, 30]]));
        var fit = model.FitMaximumLikelihood(new BestFitOptions(1690), cancellationToken: Token).GetFitOrThrow();
        Assert.Equal(3, fit.Estimates.Count);
        Assert.Equal(2, fit.ParameterCount);
        Assert.Equal(12.31, 2 * fit.ParameterCount - 2 * fit.LogLikelihood, 0.005);
        for (var j = 0; j < 3; j++)
        {
            var expected = (j + 1.0) / 6;
            var estimate = fit[$"p[{j}]"];
            Assert.Equal(expected, estimate.Value, 1e-6);
            Assert.Equal(Math.Sqrt(expected * (1 - expected) / 60), estimate.StandardError!.Value, 1e-6);
        }
    }

    [Theory]
    [InlineData(10, 0, 0)]
    [InlineData(0, 10, 0)]
    [InlineData(0, 0, 10)]
    public void AnEmptyRemainderHasNoFurtherSplits(int a, int b, int c)
    {
        var model = new Model();
        var p = model.Proportions("p", new Dirichlet(1, 1, 1));
        int[] counts = [a, b, c];
        model.Observe("y", new Multinomial(p), Response.Multinomial([counts]));
        var fit = model.FitMaximumLikelihood(new BestFitOptions(1690), cancellationToken: Token).GetFitOrThrow();
        Assert.Equal(0, fit.LogLikelihood, 1e-10);
        for (var i = 0; i < counts.Length; i++)
        {
            var estimate = fit.Estimates[i];
            Assert.Equal(counts[i] / 10.0, estimate.Value);
            Assert.Equal(RangePosition.AtEdge, estimate.Position);
            Assert.Null(estimate.StandardError);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void AnUnidentifiedSplitIsFlatWhenItStillDividesAPositiveTotal(int trials)
    {
        var model = new Model();
        var p = model.Proportions("p", new Dirichlet(1, 1, 1));
        if (trials == 0)
        {
            model.Observe("y", new Multinomial(p), Response.Multinomial([[0, 0, 0]]));
        }
        else
        {
            model.Observe("y", new Binomial(p[0]), Response.Binomial([1], trials));
        }

        Assert.IsType<FlatLikelihood>(model.FitMaximumLikelihood(new BestFitOptions(1690), cancellationToken: Token).Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AShareNearZeroAndItsComplementKeepTheirStandardErrors(int category)
    {
        var model = new Model();
        var p = model.Proportions("p", new Dirichlet(1, 1));
        model.Observe("y", new Normal(Functions.Log(p[category]), 1), [-40.0]);
        var fit = model.FitMaximumLikelihood(new BestFitOptions(1690), cancellationToken: Token).GetFitOrThrow();
        var small = Math.Exp(-40);
        Assert.Equal(small, fit.Estimates[category].Value, small * 1e-6);
        foreach (var estimate in fit.Estimates)
        {
            Assert.Equal(small, estimate.StandardError!.Value, small * 1e-6);
            Assert.Equal(RangePosition.NearEdge, estimate.Position);
        }
    }

    [Fact]
    public void UniformSharesGiveConstantWeightsUnderEitherPriorPower()
    {
        var model = new Model();
        var p = model.Proportions("p", new Dirichlet([.. Enumerable.Repeat<DistributionInput>(1, 10)]));
        model.Observe("y", new Multinomial(p), Response.Multinomial([[.. Enumerable.Repeat(1, 10)]]));
        var fit = model.Sample(new NutsOptions(1690) { Chains = 1, Warmup = 200, Draws = 1000 }, cancellationToken: Token);
        var density = model.LogPrior(fit, Token)["p"];
        Assert.Equal(Math.Log(362880), density[0, 0], 1e-12);
        for (var i = 1; i < fit.Draws; i++)
        {
            Assert.Equal(density[0, 0], density[0, i]);
        }

        var result = model.Sensitivity(fit, cancellationToken: Token);
        Assert.Equal(double.NegativeInfinity, result.WeakerPrior.UpdateDiagnostics.WeightCheck.ParetoK);
        Assert.Equal(double.NegativeInfinity, result.StrongerPrior.UpdateDiagnostics.WeightCheck.ParetoK);
    }

    [Fact]
    public void AnUpdateKeepsTheCoordinatesAndAddsAnotherSet()
    {
        var model = new Model();
        model.Proportions("p", new Dirichlet(1, 2, 3));
        var prior = model.SamplePrior(150, 1690, Token);
        var update = prior.BeginUpdate();
        var p = update.Retain("p");
        var q = update.Proportions("q", new Dirichlet(p[0] + 1, 1, 1));
        update.Observe("more", new Multinomial(p), Response.Multinomial([[1, 2, 1]]));
        update.Outcome("future", new Multinomial(q), [7]);
        var fit = update.Update(cancellationToken: Token);
        var next = update.PredictExpectedResponse(fit, Token);
        Assert.Equal(fit["q"].Draws(1).Select(x => 7 * x), next["future"].Draws(1));
        var moved = update.ResampleAndMove(fit, 1, stepSize: 0.3, cancellationToken: Token);
        Assert.Equal(moved["q"].Draws(0).Select(x => 7 * x), update.PredictExpectedResponse(moved, Token)["future"].Draws(0));
        var resampled = fit.Resample(12, Token);
        Assert.Equal(resampled["q"].Draws(2).Select(x => 7 * x), update.PredictExpectedResponse(resampled, Token)["future"].Draws(2));
    }

    [Fact]
    public void AnInvalidDeclarationDoesNotReserveItsName()
    {
        Assert.Throws<ArgumentNullException>("shapes", () => new Dirichlet(1, default));
        Assert.Throws<ArgumentException>("shapes", () => new Dirichlet(1));
        Assert.Throws<ArgumentOutOfRangeException>("shapes", () => new Dirichlet(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>("shapes", () => new Dirichlet(1, double.NaN));
        Assert.Throws<ArgumentException>("probabilities", () => new Multinomial(Expr.Constant([0.2, 0.3])));
        var model = new Model();
        var other = new Model();
        var foreign = other.Proportions("p", new Dirichlet(1, 2));
        var prior = new Dirichlet(1, 2);
        Assert.Throws<ArgumentException>("dimension", () => model.Proportions("p", prior, new Dimension("mode", 3)));
        Assert.Throws<ArgumentException>("prior", () => model.Proportions("p", new Dirichlet(1, foreign[0])));
        Assert.Throws<ArgumentException>("prior", () => model.Proportions("p", new Dirichlet(1, Expr.Constant([1, 2]))));
        var p = model.Proportions("p", prior);
        var counts = Response.Multinomial([[1, 2]]);
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("y", new Multinomial(foreign), counts));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("y", new Multinomial(p), Response.Multinomial([[1, 2, 3]])));
        model.Observe("y", new Multinomial(p), counts);
        Assert.Equal(1, model.Compile().CoordinateCount);
    }

    [Fact]
    public void AFileMustHaveTheRightNumberOfCoordinatesAndValidProportions()
    {
        var model = new Model();
        model.Proportions("p", new Dirichlet(1, 2, 3));
        var bytes = Save(model.SamplePrior(3, 1, Token));
        Assert.Throws<FormatException>(Change(bytes, (manifest, _) => manifest["content"]!["version"] = 3));
        Assert.Throws<FormatException>(Change(bytes, (manifest, _) => manifest["content"]!["parameters"]![0]!["length"] = 3));
        Assert.Throws<FormatException>(Change(bytes, (_, arrays) => Array.Clear(arrays["values.0"].Bytes)));
    }

    [Fact]
    public void AGeneralProbabilityVectorCanIncludeAZeroAndMustSumToOne()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        var law = new Multinomial(Functions.Concat(x, 0, 1 - x));
        model.Observe("counts", law, Response.Multinomial([[1, 0, 2], [0, 0, 0]]));
        var gradient = new double[1];
        Assert.Equal(Math.Log(3 * 0.2 * 0.8 * 0.8), model.Compile().Evaluate([0.2], gradient), 1e-13);
        Assert.Equal(1 / 0.2 - 2 / 0.8, gradient[0], 1e-13);

        var invalid = new Multinomial(Functions.Concat(x, 0.3));
        model.Observe("invalid", invalid, Response.Multinomial([[0, 0]]));
        Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([0.2], gradient));
    }

    private static void CheckMean(double[] values, double expected, double effective)
    {
        var average = values.Average();
        var variance = values.Sum(x => (x - average) * (x - average)) / (values.Length - 1);
        Assert.Equal(expected, average, 5 * Math.Sqrt(variance / effective));
    }

    // mpmath 1.4.1, 80 decimal places. Differentiate loggamma(3a) - 3 loggamma(a) + a sum(log(p))
    // with a = 1/20 and p = (sigmoid(x), sigmoid(-x) sigmoid(y), sigmoid(-x) sigmoid(-y)).
    [Theory]
    [InlineData(-1000, 1.25, -57.16651673507489534516335818286167864615756, 0.05, -0.02772998611746911469995195476615417980290)]
    [InlineData(800, -2.5, -87.21171280036961301860242070191201547708217, -0.1, 0.04241418199787564488066938233537522268693)]
    public void SmallShapesKeepFiniteLogarithmsWhenSharesRoundToZero(double x, double y, double density, double dx, double dy)
    {
        var model = new Model();
        var p = model.Proportions("p", new Dirichlet(0.05, 0.05, 0.05));
        double[] point = [x, y];
        var gradient = new double[2];
        Assert.Equal(density, model.Compile().Evaluate(point, gradient), 1e-12);
        Assert.Equal(dx, gradient[0], 1e-14);
        Assert.Equal(dy, gradient[1], 1e-14);
        // One count in each category adds log(3!) + sum(log(p)).
        model.Observe("words", new Multinomial(p), Response.Multinomial([[1, 1, 1]]));
        var joint = model.Compile().Evaluate(point, gradient);
        Assert.Equal(density + Math.Log(6) + (2 * Math.Min(-x, 0)) + Math.Min(x, 0) - Math.Abs(y)
            - 2 * Math.Log(1 + Math.Exp(-Math.Abs(y))), joint, 1e-12);
        Assert.Equal(21 * dx, gradient[0], 1e-13);
        Assert.Equal(21 * dy, gradient[1], 1e-13);
    }
}
