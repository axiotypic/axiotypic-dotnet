// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class DirichletMultinomialTests
{
    private static readonly int[][] s_words = [[4, 2, 1], [0, 7, 0], [9, 0, 1], [0, 0, 0], [1, 2, 8], [0, 3, 0]];

    [Fact]
    public void TwoCategoriesGiveTheBetaBinomialDensityAndGradient()
    {
        var model = new Model();
        var a = model.FreeParameter("a");
        var b = model.FreeParameter("b", new Dimension("row", 4));
        var table = Response.Multinomial([[0, 0], [4, 0], [0, 5], [3, 7]]);
        model.Observe("counts", new DirichletMultinomial(a, b), table);

        var other = new Model();
        var beta = new BetaBinomial(other.FreeParameter("a"), other.FreeParameter("b", new Dimension("row", 4)));
        other.Observe("counts", beta, Response.Binomial([0, 4, 0, 3], table.Trials));
        double[] position = [0.8, 1e-300, 1, 2, 3];
        var expected = new double[position.Length];
        var gradient = new double[position.Length];
        Assert.Equal(other.Compile().Evaluate(position, expected), model.Compile().Evaluate(position, gradient));
        Assert.Equal(expected, gradient);
        Assert.Equal(0, gradient[1]);
    }

    [Fact]
    public void ShapesCanVaryByRowAndShareParameters()
    {
        var model = new Model();
        var size = model.FreeParameter("size");
        var share = model.FreeParameter("p", new Dimension("row", 3));
        var distribution = new DirichletMultinomial(share * size, 0.2 * size, 1, (0.8 - share) * size);
        model.Observe("counts", distribution, Response.Multinomial([[0, 0, 0, 0], [5, 0, 0, 0], [1, 3, 0, 2]]));
        GraphTests.CheckGradient(model.Compile(), [4, 0.4, 0.3, 0.6]);
    }

    [Fact]
    public void EachRowHasOneJointLogProbabilityAndOneScore()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var a = model.Parameter("a", new LogNormal(0, 0.3));
        var distribution = new DirichletMultinomial(a, 2, 3);
        model.Observe("counts", distribution, Response.Multinomial([[1, 0, 1], [0, 0, 0], [0, 2, 0]]));
        var fit = model.Sample(new NutsOptions(13) { Chains = 2, Warmup = 100, Draws = 100 }, cancellationToken: token);
        var likelihood = model.LogLikelihood(fit, "counts", token);
        Assert.Equal("DirichletMultinomial", likelihood.Distribution);
        Assert.Equal(LikelihoodKind.Probability, likelihood.Kind);
        Assert.Equal([0, 1, 2], likelihood.Units);
        var values = likelihood.AsTensorSpan();
        for (var c = 0; c < fit.Chains; c++)
        {
            for (var d = 0; d < fit.Draws; d++)
            {
                var shape = fit.GetDraw(c, d)["a"];
                // Two orders give the first row. The last row draws the second category twice.
                var denominator = (shape + 5) * (shape + 6);
                Assert.Equal(Math.Log(6 * shape / denominator), values[c, d, 0], 1e-13);
                Assert.Equal(0, values[c, d, 1]);
                Assert.Equal(Math.Log(6 / denominator), values[c, d, 2], 1e-13);
            }
        }

        var loo = likelihood.Loo(token);
        Assert.Equal(3, loo.Pointwise.Count);
        Assert.Equal(new PointwiseScore(1, 0, 0, double.NegativeInfinity, false), loo.Pointwise[1]);
        Assert.Equal(loo.Pointwise[0].Elpd + loo.Pointwise[2].Elpd, loo.Elpd, 1e-13);
        Assert.Equal(2, likelihood.ByGroup([0, 0, 1]).Waic(token).Pointwise.Count);
        // Each row is a vector of category counts. A scalar percentile has no ordering for it.
        Assert.Throws<InvalidOperationException>(() => likelihood.LooPit(likelihood.AsTensorSpan(), [0.2, 0.5, 0.8], token));
    }

    [Fact]
    public void SimulationDividesTheSimulatedRemainderAndKeepsEveryTotal()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var scope = model.Scope("words");
        var distribution = new DirichletMultinomial(1, 1, 1);
        scope.Observe("counts", distribution, Response.Multinomial([[4, 0, 0], [0, 0, 0], [1, 2, 3]]));
        int[] trials = [0, 7];
        scope.Outcome("next", distribution, trials);
        trials[1] = 0;
        var draws = model.SamplePrior(4096, 16, token);
        var simulated = model.Simulate(draws, 17, token);
        CheckTotals(simulated["words.counts"], [4, 0, 6], 3);
        CheckTotals(simulated["words.next"], [0, 7], 3);

        // Unit shapes make the 15 ways of splitting four trials equally likely. Allow six standard errors.
        var allLast = simulated.Probability(draw => draw["words.counts", 2] == 4);
        const double Probability = 1.0 / 15;
        Assert.Equal(Probability, allLast, 6 * Math.Sqrt(Probability * (1 - Probability) / draws.Draws));
    }

    [Fact]
    public void PredictionsAndUpdatesUseTheShapesOfEachRow()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("a", new LogNormal(0, 0.2));
        var draws = model.SamplePrior(100, 18, token);
        var update = draws.BeginUpdate();
        var a = update.Retain("a");
        DistributionInput[] shapes = [a, Expr.Constant([1, 2]), 3];
        var distribution = new DirichletMultinomial(shapes);
        shapes[2] = 10;
        update.Observe("counts", distribution, Response.Multinomial([[2, 0, 1], [0, 1, 3]]));
        update.Outcome("next", distribution, [0, 10]);
        var fit = update.Update(cancellationToken: token);
        var expected = update.PredictExpectedResponse(fit, token);
        for (var d = 0; d < fit.Draws; d++)
        {
            var draw = expected.GetDraw(0, d);
            var alpha = fit.GetDraw(0, d)["a"];
            Assert.Equal(3 * alpha / (alpha + 4), draw["counts", 0], 1e-13);
            Assert.Equal(8 / (alpha + 5), draw["counts", 4], 1e-13);
            Assert.Equal(0, draw["next", 0]);
            Assert.Equal(30 / (alpha + 5), draw["next", 5], 1e-13);
        }

        var simulated = update.Simulate(fit, 19, token);
        CheckTotals(simulated["counts"], [3, 4], 3);
        CheckTotals(simulated["next"], [0, 10], 3);
    }

    private static void CheckTotals(VariableDraws counts, int[] trials, int categories)
    {
        Assert.Equal(trials.Length * categories, counts.Length);
        for (var d = 0; d < counts.DrawsPerChain; d++)
        {
            var values = counts.Row(0, d);
            for (var i = 0; i < trials.Length; i++)
            {
                var total = 0.0;
                foreach (var count in values.Slice(i * categories, categories))
                {
                    Assert.InRange(count, 0, trials[i]);
                    Assert.Equal(Math.Truncate(count), count);
                    total += count;
                }

                Assert.Equal(trials[i], total);
            }
        }
    }

    [Fact]
    public void ASummaryOfPredictionsShowsTheRowAndTheCategory()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var a = model.Parameter("a", new LogNormal(0, 1));
        model.Observe("words", new DirichletMultinomial(a, 2, 3), Response.Multinomial([[3, 4, 3], [7, 0, 0]]));
        model.Outcome("next", new DirichletMultinomial(a, 2), [5]);
        model.Outcome("share", new Beta(a, 2), 2);
        var draws = model.SamplePrior(20, 3, token);
        foreach (var predictions in new[] { model.Simulate(draws, 4, token), model.PredictExpectedResponse(draws, token) })
        {
            Assert.Equal(
                ["words[0, 0]", "words[0, 1]", "words[0, 2]", "words[1, 0]", "words[1, 1]", "words[1, 2]", "next[0, 0]",
                    "next[0, 1]", "share[0]", "share[1]"],
                predictions.Summary(token).Select(element => element.Name));
            Assert.Equal(("cell", 6), (predictions["words"].Dimension!.Name, predictions["words"].Dimension!.Length));
            // One value for each row.
            Assert.Equal("observation", predictions["share"].Dimension!.Name);
        }
    }

    [Theory]
    [InlineData(2, 3, 0.5, 12)]
    [InlineData(0.3, 0.1, 0.2, 12)]
    [InlineData(0.05, 0.9, 0.05, 40)]
    [InlineData(500, 900, 100, 60)]
    public void SimulatedCountsHaveTheExpectedMeansVariancesAndCovariances(double first, double second, double third,
        int total)
    {
        var token = TestContext.Current.CancellationToken;
        double[] shapes = [first, second, third];
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        model.Outcome("next", new DirichletMultinomial(first, second, third), [total]);
        var draws = model.SamplePrior(50_000, 41, token);
        var expected = model.PredictExpectedResponse(draws, token)["next"];
        var simulated = model.Simulate(draws, 42, token)["next"];
        for (var j = 0; j < 3; j++)
        {
            Assert.Equal(total * shapes[j] / shapes.Sum(), expected.Draws(j)[7], 1e-12);
            // One category against the rest is beta-binomial. So are two against the third, which tests a covariance.
            var counts = simulated.Draws(j).ToArray();
            Check(counts, shapes[j]);
            var other = (j + 1) % 3;
            Check([.. counts.Zip(simulated.Draws(other).ToArray(), (x, y) => x + y)], shapes[j] + shapes[other]);
        }

        void Check(double[] values, double shape)
        {
            var rest = shapes.Sum() - shape;
            var mean = total * shape / (shape + rest);
            var variance = mean * (rest / (shape + rest)) * ((shape + rest + total) / (shape + rest + 1));
            var fourth = Enumerable.Range(0, total + 1)
                .Sum(k => Math.Exp(LogProbability([k, total - k], [shape, rest])) * Math.Pow(k - mean, 4));
            PositiveAndUnitPriorTests.CheckMoments(values, mean, variance, fourth);
        }
    }

    [Fact]
    public void TheOrderOfTheCategoriesDoesNotChangeTheDensity()
    {
        double[] point = [0.4, 1.9, 0.02];
        var expected = Evaluate([0, 1, 2]);
        Assert.Equal(s_words.Sum(row => LogProbability(row, point)), expected.Density, 1e-12);
        foreach (var order in new int[][] { [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0] })
        {
            var (density, gradient) = Evaluate(order);
            Assert.Equal(expected.Density, density, 1e-12);
            for (var j = 0; j < 3; j++)
            {
                Assert.InRange(gradient[j] / expected.Gradient[j], 1 - 1e-12, 1 + 1e-12);
            }
        }

        (double Density, double[] Gradient) Evaluate(int[] order)
        {
            var model = new Model();
            DistributionInput[] shapes = [.. point.Select((_, j) => DistributionInput.FromExpr(model.FreeParameter($"a{j}")))];
            int[][] rows = [.. s_words.Select(row => order.Select(j => row[j]).ToArray())];
            model.Observe("words", new DirichletMultinomial([.. order.Select(j => shapes[j])]), Response.Multinomial(rows));
            var gradient = new double[3];
            return (model.Compile().Evaluate(point, gradient), gradient);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void LeaveOneOutLeavesOutWholeRowsAndAgreesWithIntegration()
    {
        const int Draws = 12_000;
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var size = model.Parameter("size", new LogNormal(1, 1));
        model.Observe("words", new DirichletMultinomial(0.5 * size, 0.3 * size, 0.2 * size), Response.Multinomial(s_words));
        var fit = model.Sample(new NutsOptions(29) { Chains = 4, Draws = Draws / 4 }, cancellationToken: token);
        var loo = model.LogLikelihood(fit, "words", token).Loo(token);
        Assert.Equal(6, loo.Pointwise.Count);
        Assert.Equal(0, loo.WarningCount);
        for (var i = 0; i < 6; i++)
        {
            if (s_words[i].Sum() == 0)
            {
                Assert.Equal(new PointwiseScore(i, 0, 0, double.NegativeInfinity, false), loo.Pointwise[i]);
                continue;
            }

            // The score is minus the log of the mean of w = 1 / P(row | size). Allow five standard errors of that mean,
            // with one effective draw for every four, which is less than these chains of one parameter give.
            var (mean, square) = (Integrate(i, 1), Integrate(i, 2));
            var error = 5 * Math.Sqrt(((square / (mean * mean)) - 1) / (Draws / 4));
            Assert.InRange(loo.Pointwise[i].Elpd, -Math.Log(mean) - error, -Math.Log(mean) + error);
            // A score that keeps the row in the posterior is 0.33 and 0.45 higher for the first two rows. The bound must
            // be well below that.
            Assert.InRange(error, 0, 0.1);
        }

        // The posterior mean of a power of w, over the log of the size.
        static double Integrate(int row, int power)
        {
            double mass = 0, sum = 0;
            for (var v = -8.0; v <= 10; v += 0.01)
            {
                double[] shapes = [0.5 * Math.Exp(v), 0.3 * Math.Exp(v), 0.2 * Math.Exp(v)];
                var log = (-0.5 * (v - 1) * (v - 1)) + s_words.Sum(counts => LogProbability(counts, shapes));
                mass += Math.Exp(log);
                sum += Math.Exp(log - (power * LogProbability(s_words[row], shapes)));
            }

            return sum / mass;
        }
    }

    [Fact]
    public void AComparisonNeedsTheSameTable()
    {
        var token = TestContext.Current.CancellationToken;
        var reference = Score(s_words, 1);
        Assert.Equal(6, ModelComparison.Compare(reference, Score(s_words, 5)).PointwiseDifferences.Count);
        // The totals stay the same.
        Refused("observed values", [[4, 1, 2], .. s_words[1..]]);
        // The same eighteen numbers can describe three rows of six categories.
        Refused("trial counts", [.. s_words.SelectMany(row => row).Chunk(6)]);

        void Refused(string reason, int[][] rows)
        {
            var error = Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(reference, Score(rows, 1)));
            Assert.Contains(reason, error.Message, StringComparison.Ordinal);
        }

        PredictiveScore Score(int[][] rows, double second)
        {
            var model = new Model();
            var x = model.Parameter("x", new LogNormal(0, 1));
            DistributionInput[] shapes = [x, second, .. Enumerable.Repeat<DistributionInput>(1, rows[0].Length - 2)];
            model.Observe("words", new DirichletMultinomial(shapes), Response.Multinomial(rows));
            var fit = model.Sample(new NutsOptions(91) { Chains = 2, Warmup = 200, Draws = 300 }, cancellationToken: token);
            return model.LogLikelihood(fit, "words", token).Loo(token);
        }
    }

    // The probability of a row is n! / (A)ₙ times the product of (αⱼ)ₖ / k!, where (x)ₙ is x (x + 1) … (x + n − 1).
    private static double LogProbability(int[] counts, double[] shapes)
    {
        return LogRising(1, counts.Sum()) - LogRising(shapes.Sum(), counts.Sum())
            + counts.Zip(shapes, (count, shape) => LogRising(shape, count) - LogRising(1, count)).Sum();

        static double LogRising(double x, int count) => Enumerable.Range(0, count).Sum(i => Math.Log(x + i));
    }

    [Fact]
    public void AFailedDeclarationLeavesTheNameFree()
    {
        Assert.Throws<ArgumentException>("shapes", () => new DirichletMultinomial(1));
        Assert.Throws<ArgumentNullException>("shapes", () => new DirichletMultinomial(1, default));
        Assert.Throws<ArgumentOutOfRangeException>("shapes", () => new DirichletMultinomial(1, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("shapes", () => new DirichletMultinomial(1, Expr.Constant([1, 0])));
        var model = new Model();
        var rows = Response.Multinomial([[1, 0, 2], [0, 0, 0]]);
        var other = new Model().FreeParameter("a");
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("y", new DirichletMultinomial(1, 2), rows));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("y", new DirichletMultinomial(1, 2, other), rows));
        var wrong = new DirichletMultinomial(1, 2, Expr.Constant([1, 2, 3]));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("y", wrong, rows));
        var law = new DirichletMultinomial(1, 2, 3);
        Assert.Throws<ArgumentException>("trials", () => model.Outcome("y", law, [1, -1]));
        model.Observe("y", law, rows);
    }

    [Fact]
    public void ExpectedCountsCanFitWhenAShareOrAProductDoesNot()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Outcome("counts", new DirichletMultinomial(1e-20, 5e307, 5e307), [1_000_000_000]);
        var draws = model.SamplePrior(1, 15, token);
        var expected = model.PredictExpectedResponse(draws, token)["counts"];
        Assert.Equal(1e-319, expected.Draws(0)[0]);
        Assert.Equal(5e8, expected.Draws(1)[0]);
    }

    [Fact]
    public void PositiveTrialsCanBeDividedEvenWhenBothLogGammaDrawsOverflow()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Outcome("tiny", new DirichletMultinomial(1e-310, 1e-310, 1e-310), [10, 1]);
        var draws = model.SamplePrior(100, 20, token);
        var counts = model.Simulate(draws, 21, token)["tiny"];
        CheckTotals(counts, [10, 1], 3);
        for (var j = 0; j < 3; j++)
        {
            Assert.Contains(10, counts.Draws(j));
        }
    }

    [Fact]
    public void ARowWithoutTrialsStillNeedsPositiveShapesButNoRandomDraw()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.FreeParameter("x");
        model.Observe("y", new DirichletMultinomial(2, x, 3), Response.Multinomial([[0, 0, 0]]));
        Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([-1], new double[1]));

        var other = new Model();
        var a = other.Parameter("a", new LogNormal(0, 0.1));
        other.Outcome("tiny", new DirichletMultinomial(1e-310, 1e-310, 1e-310), [0]);
        var draws = other.SamplePrior(3, 20, token);
        CheckTotals(other.Simulate(draws, 21, token)["tiny"], [0], 3);
        other.Outcome("bad", new DirichletMultinomial(1, -a, 2), [0]);
        Assert.Throws<ArithmeticException>(() => other.Simulate(draws, 21, token));
        Assert.Throws<ArithmeticException>(() => other.PredictExpectedResponse(draws, token));
    }
}
