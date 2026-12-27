// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed class DirichletMultinomialTests
{
    private static readonly string[] s_names = ["sign", "speech", "both"];

    // Every category has a zero, and one row has nothing to divide.
    private static readonly CountTable s_words = CountTable.FromColumns(s_names, [4, 0, 9, 0, 1, 0], [1, 7, 0, 0, 2, 3],
        [2, 0, 1, 0, 8, 0]);

    [Fact]
    public void TwoCategoriesGiveTheResultsOfABetaBinomial()
    {
        var token = TestContext.Current.CancellationToken;
        int[] hits = [2, 0, 5, 0, 30];
        int[] trials = [9, 4, 5, 0, 71];
        var table = CountTable.FromColumns(["hit", "miss"], hits, [.. trials.Zip(hits, (n, k) => n - k)]);
        var (first, second) = (Build(true), Build(false));
        double[] point = [0.3, -0.4, 1.2, 0.1, -2, 0.8];
        var (actual, expected) = (new double[6], new double[6]);
        Assert.Equal(second.Compile().Evaluate(point, expected), first.Compile().Evaluate(point, actual));
        Assert.Equal(expected, actual);
        GraphTests.CheckGradient(first.Compile(), point);

        var options = new NutsOptions(3) { Chains = 2, Warmup = 100, Draws = 50 };
        var (one, two) = (first.Sample(options, cancellationToken: token), second.Sample(options, cancellationToken: token));
        var (terms, pairs) = (first.LogLikelihood(one, "y", token), second.LogLikelihood(two, "y", token));
        Assert.Equal("DirichletMultinomial", terms.Distribution);
        Assert.Equal(LikelihoodKind.Probability, terms.Kind);
        Assert.Equal([0, 1, 2, 3, 4], terms.Units);
        var (left, right) = (new double[500], new double[500]);
        terms.CopyTo(new(left, [2, 50, 5]));
        pairs.CopyTo(new(right, [2, 50, 5]));
        Assert.Equal(right, left);
        Assert.Equal(pairs.Loo(token).Elpd, terms.Loo(token).Elpd);
        // The data have different forms, so a comparison refuses even these equal models.
        Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(pairs.Loo(token), terms.Loo(token)));

        Same(first.PredictExpectedResponse(one, token), second.PredictExpectedResponse(two, token), 1e-13);
        // The same seed gives the same random numbers, so even simulated counts agree.
        Same(first.Simulate(one, 5, token), second.Simulate(two, 5, token), 0);

        Model Build(bool categories)
        {
            var model = new Model();
            var a = model.Parameter("a", new LogNormal(0, 1));
            var b = model.Parameter("b", new LogNormal(0, 1), new Dimension("row", 5));
            if (categories)
            {
                model.Observe("y", new DirichletMultinomial(a, b), table);
                model.Outcome("next", new DirichletMultinomial(b, 2), trials, table.Categories);
            }
            else
            {
                model.Observe("y", new BetaBinomial(a, b), Response.Binomial(hits, trials));
                model.Outcome("next", new BetaBinomial(b, 2), trials);
            }

            return model;
        }

        void Same(Predictions divided, Predictions counted, double tolerance)
        {
            foreach (var name in new[] { "y", "next" })
            {
                for (var i = 0; i < trials.Length; i++)
                {
                    var (hit, miss) = (divided[name + ".hit"].Draws(i), divided[name + ".miss"].Draws(i));
                    var count = counted[name].Draws(i);
                    for (var d = 0; d < count.Length; d++)
                    {
                        Assert.Equal(count[d], hit[d], tolerance);
                        Assert.Equal(trials[i], hit[d] + miss[d], tolerance * 100);
                    }
                }
            }
        }
    }

    [Fact]
    public void ADensityAddsUpTheRowsWithCommonAndSeparateShapes()
    {
        var model = new Model();
        var a = model.Parameter("a", new LogNormal(0, 1));
        var b = model.Parameter("b", new LogNormal(0, 1), new Dimension("row", 6));
        model.Observe("words", new DirichletMultinomial(a, b, 2.5), s_words);
        // One expression can supply every shape.
        model.Observe("same", new DirichletMultinomial([a, a, a]), s_words);
        double[] point = [0.3, -0.2, 0.8, 1.4, -1, 0.5, 0.1];
        var expected = point.Sum(u => (-0.5 * u * u) - (0.5 * Math.Log(2 * Math.PI)));
        for (var i = 0; i < 6; i++)
        {
            expected += LogProbability(Row(i), [Math.Exp(0.3), Math.Exp(point[i + 1]), 2.5]);
            expected += LogProbability(Row(i), [Math.Exp(0.3), Math.Exp(0.3), Math.Exp(0.3)]);
        }

        Assert.Equal(expected, model.Compile().Evaluate(point, new double[7]), 1e-11);
        GraphTests.CheckGradient(model.Compile(), point);
    }

    [Fact]
    public void TheOrderOfTheCategoriesDoesNotChangeTheDensity()
    {
        double[] point = [0.4, 1.9, 0.02];
        var expected = Evaluate([0, 1, 2]);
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
            var shapes = s_names.Select(name => model.FreeParameter(name)).ToArray();
            model.Observe("words", new DirichletMultinomial([.. order.Select(j => shapes[j])]), CountTable.FromColumns(
                [.. order.Select(j => s_names[j])], [.. order.Select(j => s_words.Column(j).ToArray())]));
            var gradient = new double[3];
            return (model.Compile().Evaluate(point, gradient), gradient);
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
        model.Outcome("next", new DirichletMultinomial(first, second, third), [total], s_names);
        var draws = model.SamplePrior(50_000, 41, token);
        var (expected, simulated) = (model.PredictExpectedResponse(draws, token), model.Simulate(draws, 42, token));
        var counts = s_names.Select(name => simulated["next." + name].Draws()).ToArray();
        for (var j = 0; j < 3; j++)
        {
            Assert.All(counts[j], k => Assert.True(k >= 0 && k <= total && k == Math.Floor(k)));
            Assert.Equal(total * shapes[j] / shapes.Sum(), expected["next." + s_names[j]].Draws()[7], 1e-12);
            // One category against the rest is beta-binomial. So are two against the third, which tests a covariance.
            Check(counts[j], shapes[j]);
            var other = (j + 1) % 3;
            Check([.. counts[j].Zip(counts[other], (x, y) => x + y)], shapes[j] + shapes[other]);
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
    public void EverySimulatedRowAddsUpToItsTotal()
    {
        var token = TestContext.Current.CancellationToken;
        int[] totals = [0, 1, 40, int.MaxValue, 0, 7];
        var model = new Model();
        var x = model.Parameter("x", new LogNormal(0, 2), new Dimension("row", totals.Length));
        // The shapes of the last rows are so small that one category usually takes the whole total.
        var small = Expr.Constant([1, 1, 1, 1, 1e-300, 1e-300]);
        model.Observe("words", new DirichletMultinomial(x, 1, Expr.Constant([2, 0.1, 30, 1e9, 1, 1])), s_words);
        model.Outcome("next", new DirichletMultinomial([x * small, small, 3 * small, small]), totals, ["a", "b", "c", "d"]);
        var draws = model.SamplePrior(400, 9, token);
        var simulated = model.Simulate(draws, 10, token);
        Assert.Equal(["words.sign", "words.speech", "words.both", "next.a", "next.b", "next.c", "next.d"],
            simulated.Variables.Select(v => v.Name));
        Assert.All(simulated.Variables, v => Assert.Equal(6, v.Length));
        CheckTotals("words", s_names, s_words.Totals.ToArray());
        CheckTotals("next", ["a", "b", "c", "d"], totals);

        void CheckTotals(string name, string[] categories, int[] expected)
        {
            for (var i = 0; i < expected.Length; i++)
            {
                var counts = categories.Select(category => simulated[$"{name}.{category}"].Draws(i)).ToArray();
                for (var d = 0; d < 400; d++)
                {
                    Assert.All(counts, column => Assert.True(column[d] >= 0 && column[d] == Math.Floor(column[d])));
                    Assert.Equal(expected[i], counts.Sum(column => column[d]));
                }

                // More than one category gets a count, unless there is none.
                Assert.Equal(expected[i] == 0 ? 0 : categories.Length, counts.Count(column => column.Any(k => k > 0)));
            }
        }
    }

    [Fact]
    public void OtherOutcomesKeepTheirNamesAndValues()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new LogNormal(0, 0.5));
        model.Deterministic("double", 2 * x);
        model.Outcome("before", new Normal(100, x), 2);
        model.Outcome("next", new DirichletMultinomial(x, 1, 3 * x), [10, 20, 30], s_names);
        model.Outcome("after", new Poisson(1000 * x), 1);
        var draws = model.SamplePrior(20, 5, token);
        var expected = model.PredictExpectedResponse(draws, token);
        Assert.Equal(["double", "before", "next.sign", "next.speech", "next.both", "after"],
            expected.Variables.Select(v => v.Name));
        for (var d = 0; d < 20; d++)
        {
            var value = draws["x"].Draws()[d];
            var sum = (4 * value) + 1;
            Assert.Equal(2 * value, expected["double"].Draws()[d]);
            Assert.Equal(100, expected["before"].Draws(1)[d]);
            Assert.Equal(20 * value / sum, expected["next.sign"].Draws(1)[d], 1e-12);
            Assert.Equal(30 / sum, expected["next.speech"].Draws(2)[d], 1e-12);
            Assert.Equal(30 * value / sum, expected["next.both"].Draws(0)[d], 1e-12);
            Assert.Equal(1000 * value, expected["after"].Draws()[d], 1e-9);
        }

        var simulated = model.Simulate(draws, 6, token);
        Assert.All(simulated["before"].Draws(1), y => Assert.InRange(y, 50, 150));
        Assert.All(simulated["next.both"].Draws(0), k => Assert.InRange(k, 0, 10));
        Assert.All(simulated["after"].Draws().Zip(draws["x"].Draws()), pair => Assert.InRange(pair.First / pair.Second, 500, 2000));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void LeaveOneOutLeavesOutWholeRowsAndAgreesWithIntegration()
    {
        const int Draws = 12_000;
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var size = model.Parameter("size", new LogNormal(1, 1));
        model.Observe("words", new DirichletMultinomial([0.5 * size, 0.3 * size, 0.2 * size]), s_words);
        var fit = model.Sample(new NutsOptions(29) { Chains = 4, Draws = Draws / 4 }, cancellationToken: token);
        var loo = model.LogLikelihood(fit, "words", token).Loo(token);
        Assert.Equal(6, loo.Pointwise.Count);
        Assert.Equal(0, loo.WarningCount);
        for (var i = 0; i < 6; i++)
        {
            var score = loo.Pointwise[i];
            if (s_words.Totals[i] == 0)
            {
                Assert.Equal(new PointwiseScore(i, 0, 0, double.NegativeInfinity, false), score);
                continue;
            }

            // The score is minus the log of the mean of w = 1 / P(row | size). Allow five standard errors of that mean,
            // with one effective draw for every four, which is less than these chains of one parameter give.
            var (mean, square) = (Integrate(i, 1), Integrate(i, 2));
            var error = 5 * Math.Sqrt(((square / (mean * mean)) - 1) / (Draws / 4));
            Assert.InRange(score.Elpd, -Math.Log(mean) - error, -Math.Log(mean) + error);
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
                var log = -0.5 * (v - 1) * (v - 1);
                for (var i = 0; i < 6; i++)
                {
                    log += LogProbability(Row(i), shapes);
                }

                mass += Math.Exp(log);
                sum += Math.Exp(log - (power * LogProbability(Row(row), shapes)));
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
        Refused("observed values", CountTable.FromColumns(s_names, [4, 0, 9, 0, 1, 0], [2, 7, 0, 0, 2, 3], [1, 0, 1, 0, 8, 0]));
        // The same eighteen numbers can describe three rows of six categories.
        Refused("trial counts", CountTable.FromColumns(["a", "b", "c", "d", "e", "f"],
            [4, 0, 9], [0, 1, 0], [1, 7, 0], [0, 2, 3], [2, 0, 1], [0, 8, 0]));

        void Refused(string reason, CountTable table)
        {
            var error = Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(reference, Score(table, 1)));
            Assert.Contains(reason, error.Message, StringComparison.Ordinal);
        }

        PredictiveScore Score(CountTable table, double second)
        {
            var model = new Model();
            var x = model.Parameter("x", new LogNormal(0, 1));
            DistributionInput[] shapes = [x, second, .. Enumerable.Repeat<DistributionInput>(1, table.Categories.Count - 2)];
            model.Observe("words", new DirichletMultinomial(shapes), table);
            var fit = model.Sample(new NutsOptions(91) { Chains = 2, Warmup = 200, Draws = 300 }, cancellationToken: token);
            return model.LogLikelihood(fit, "words", token).Loo(token);
        }
    }

    [Fact]
    public void AnUpdateWeightsDrawsByTheNewRowsAndPredictsMore()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("shape", new LogNormal(0, 0.5));
        var source = model.SamplePrior(500, 3, token);
        var batch = source.BeginUpdate();
        var shape = batch.Retain("shape");
        batch.Observe("words", new DirichletMultinomial(shape, 2, 1), s_words);
        batch.Outcome("next", new DirichletMultinomial(shape, 2, 1), [20], s_names);
        var updated = batch.Update(smooth: false, cancellationToken: token);
        var draws = source["shape"].Draws();
        var weights = Array.ConvertAll(draws, a => Math.Exp(Enumerable.Range(0, 6).Sum(i => LogProbability(Row(i), [a, 2, 1]))));
        Assert.Equal(draws.Zip(weights, (x, w) => x * w).Sum() / weights.Sum(), updated["shape"].Summary().Mean, 1e-11);
        var expected = batch.PredictExpectedResponse(updated, token);
        Assert.Equal(20 * draws[9] / (draws[9] + 3), expected["next.sign"].Draws()[9], 1e-12);
        Assert.Equal(7 * draws[9] / (draws[9] + 3), expected["words.sign"].Draws()[9], 1e-12);
        var simulated = batch.Simulate(updated, 4, token);
        for (var d = 0; d < 500; d++)
        {
            Assert.Equal(20, s_names.Sum(name => simulated["next." + name].Draws()[d]));
        }
    }

    [Fact]
    public void AScopeNamesEachCategoryAndACollisionLeavesEveryNameFree()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new LogNormal(0, 1));
        var shapes = new DirichletMultinomial(x, 1, 2);
        var child = model.Scope("child");
        child.Observe("words", shapes, s_words);
        child.Outcome("next", shapes, [5], s_names);
        model.Deterministic("words.both", x);
        var before = model.Compile().Evaluate([0.2], new double[1]);
        // The last of the four names is taken.
        Duplicate("words.both", () => model.Observe("words", shapes, s_words));
        Duplicate("words.both", () => model.Outcome("words", shapes, [5], s_names));
        Duplicate("child.words", () => child.Observe("words", shapes, s_words));
        Duplicate("child.next.sign", () => model.Parameter("child.next.sign", new Normal(0, 1)));
        Assert.Equal(before, model.Compile().Evaluate([0.2], new double[1]));
        model.Deterministic("words", x);
        model.Deterministic("words.sign", x);
        var simulated = model.Simulate(model.SamplePrior(5, 1, token), 2, token);
        Assert.Equal(["child.words.sign", "child.words.speech", "child.words.both", "child.next.sign", "child.next.speech",
            "child.next.both"], simulated.Variables.Select(v => v.Name));

        static void Duplicate(string name, Action declare)
        {
            var error = Assert.ThrowsAny<ArgumentException>(declare);
            Assert.Contains($"'{name}'", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AFailedDeclarationLeavesTheModelUnchanged()
    {
        var model = new Model();
        var x = model.Parameter("x", new LogNormal(0, 1));
        var before = model.Compile().Evaluate([0.2], new double[1]);
        Assert.Throws<ArgumentException>("shapes", () => new DirichletMultinomial(x));
        Assert.Throws<ArgumentException>("shapes", () => new DirichletMultinomial());
        Assert.Throws<ArgumentException>("shapes", () => new DirichletMultinomial(new List<Expr> { x }));
        Assert.Throws<ArgumentNullException>("shapes", () => new DirichletMultinomial((DistributionInput[])null!));
        Assert.Throws<ArgumentNullException>("shapes", () => new DirichletMultinomial((IReadOnlyList<Expr>)null!));
        Assert.Throws<ArgumentNullException>("shapes[1]", () => new DirichletMultinomial(x, default));
        Assert.Throws<ArgumentNullException>("shapes[2]", () => new DirichletMultinomial(new List<Expr> { x, x, null! }));
        Assert.Throws<ArgumentOutOfRangeException>("shapes[0]", () => new DirichletMultinomial(0, x));
        Assert.Throws<ArgumentOutOfRangeException>("shapes[2]", () => new DirichletMultinomial(1, x, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("shapes[1]", () => new DirichletMultinomial(1, Expr.Constant([1, -1])));

        var good = new DirichletMultinomial(x, 1, 2);
        var foreign = new DirichletMultinomial(new Model().Parameter("x", new LogNormal(0, 1)), 1, 2);
        var mixed = new DirichletMultinomial(x, new Model().Parameter("x", new LogNormal(0, 1)), 2);
        var five = new DirichletMultinomial(x, 1, Expr.Constant([1, 2, 3, 4, 5]));
        Assert.Throws<ArgumentNullException>("distribution", () => model.Observe("words", (DirichletMultinomial)null!, s_words));
        Assert.Throws<ArgumentNullException>("counts", () => model.Observe("words", good, null!));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("words", foreign, s_words));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("words", mixed, s_words));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("words", five, s_words));
        var error = Assert.Throws<ArgumentException>("distribution",
            () => model.Observe("words", new DirichletMultinomial(x, 1), s_words));
        Assert.Contains("describes 2 categories, but there are 3", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("name", () => model.Observe(" ", good, s_words));

        Assert.Throws<ArgumentNullException>("distribution", () => model.Outcome("words", (DirichletMultinomial)null!, [3], s_names));
        Assert.Throws<ArgumentNullException>("categories", () => model.Outcome("words", good, [3], null!));
        Assert.Throws<ArgumentException>("totals", () => model.Outcome("words", good, [], s_names));
        Assert.Throws<ArgumentException>("totals", () => model.Outcome("words", good, [3, -1], s_names));
        Assert.Throws<ArgumentException>("categories", () => model.Outcome("words", good, [3], ["a", "b", " "]));
        Assert.Throws<ArgumentException>("categories", () => model.Outcome("words", good, [3], ["a", "b", "a"]));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("words", good, [3], ["a", "b"]));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("words", foreign, [3], s_names));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("words", five, [3, 4], s_names));
        Assert.Throws<ArgumentException>("name", () => model.Outcome(" ", good, [3], s_names));
        Assert.Equal(before, model.Compile().Evaluate([0.2], new double[1]));
        model.Observe("words", good, s_words);
    }

    [Fact]
    public void ShapesWithTheSameElementNamesInAnotherOrderAreRefused()
    {
        var model = new Model();
        var a = model.Parameter("a", new LogNormal(0, 1), new Dimension("town", ["Leeds", "York"]));
        var b = model.Parameter("b", new LogNormal(0, 1), new Dimension("town", ["York", "Leeds"]));
        var table = CountTable.FromColumns(s_names, [1, 2], [3, 4], [5, 6]);
        var error = Assert.Throws<ArgumentException>(() => model.Observe("words", new DirichletMultinomial(a, 1, b), table));
        Assert.Contains("'shapes[0]' and 'shapes[2]'", error.Message, StringComparison.Ordinal);
        model.Observe("words", new DirichletMultinomial(a, 1, Functions.Gather(b, [1, 0])), table);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AShapeThatIsNotPositiveIsRejectedInAnyPlaceAndWithoutCounts(int place)
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var table in new[] { s_words, CountTable.FromColumns(s_names, [0], [0], [0]) })
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(0, 1));
            model.Observe("words", Shapes(x), table);
            var gradient = new double[1];
            Assert.True(double.IsFinite(model.Compile().Evaluate([0.1], gradient)));
            Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([-0.1], gradient));
            Assert.True(double.IsNaN(gradient[0]));
            var draws = model.SamplePrior(50, 3, token);
            var error = Assert.Throws<ArithmeticException>(() => model.Simulate(draws, 4, token));
            Assert.Contains("Invalid shape for 'words'", error.Message, StringComparison.Ordinal);
            Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(draws, token));
            var batch = draws.BeginUpdate();
            batch.Observe("more", Shapes(batch.Retain("x")), table);
            Assert.Throws<ArithmeticException>(() => batch.Update(cancellationToken: token));
        }

        DirichletMultinomial Shapes(Expr x)
        {
            Expr[] shapes = [1, 2, 3];
            shapes[place] = x;
            return new DirichletMultinomial(shapes);
        }
    }

    private static int[] Row(int row) => [s_words.Column(0)[row], s_words.Column(1)[row], s_words.Column(2)[row]];

    // The probability of a row is n! / (A)ₙ times the product of (αⱼ)ₖ / k!, where (x)ₙ is x (x + 1) … (x + n − 1).
    private static double LogProbability(int[] counts, double[] shapes)
    {
        return LogRising(1, counts.Sum()) - LogRising(shapes.Sum(), counts.Sum())
            + counts.Zip(shapes, (count, shape) => LogRising(shape, count) - LogRising(1, count)).Sum();

        static double LogRising(double x, int count) => Enumerable.Range(0, count).Sum(i => Math.Log(x + i));
    }
}
