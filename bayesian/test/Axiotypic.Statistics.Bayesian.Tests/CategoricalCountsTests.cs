// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class CategoricalCountsTests
{
    private static readonly string[] s_labels = ["home", "school", "clinic"];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void GroupingAnswersAddsOnlyTheLogOfTheNumberOfArrangements()
    {
        var individual = new Model();
        var answers = new UnorderedAnswers(s_labels,
            [.. Enumerable.Repeat("home", 50), .. Enumerable.Repeat("school", 30), .. Enumerable.Repeat("clinic", 20)]);
        individual.Observe("place", new Categorical(individual.FreeParameter("a"), individual.FreeParameter("b")), answers);
        var grouped = new Model();
        var law = new Categorical(grouped.FreeParameter("a"), grouped.FreeParameter("b"));
        grouped.Observe("place", law, s_labels, Response.Multinomial([[50, 30, 20]]));

        // 100! / (50! 30! 20!). All four factorials fit in a double.
        var constant = Math.Log(Factorial(100) / (Factorial(50) * Factorial(30) * Factorial(20)));
        foreach (var position in (double[][])[[0, 0], [1.25, -2.5], [-800, 800], [800, 800], [40, 0]])
        {
            var expected = Density.Evaluate(individual, position);
            var actual = Density.Evaluate(grouped, position);
            Assert.Equal(expected[0] + constant, actual[0], 1e-10);
            Assert.Equal(expected[1], actual[1], 1e-12);
            Assert.Equal(expected[2], actual[2], 1e-12);
        }

        static double Factorial(int n) => Enumerable.Range(1, n).Aggregate(1.0, (product, next) => product * next);
    }

    [Fact]
    public void UnlabeledCountsCannotHideConflictingColumnNames()
    {
        var table = Response.Multinomial([[2, 0], [0, 2]]);
        var unlabeled = new Model();
        unlabeled.Observe("place", new DirichletMultinomial(1, 1), table);
        CategoricalTests.CheckLabelOrder(unlabeled, Counts(["a", "b"]), Counts(["b", "a"]), ["first", "second"]);

        Model Counts(string[] labels)
        {
            var model = new Model();
            model.Observe("place", new Categorical(0), labels, table);
            return model;
        }
    }

    [Fact]
    public void ChangingTheReferenceKeepsTheLogProbabilityOfALargeRow()
    {
        var original = Value(["a", "b", "c"], [20000, 19999, 20001]);
        Assert.Equal(original, Value(["b", "c", "a"], [19999, 20001, 20000]), 1e-12);
        Assert.Equal(original, Value(["c", "a", "b"], [20001, 20000, 19999]), 1e-12);

        static double Value(string[] labels, int[] counts)
        {
            var model = new Model();
            var law = new Categorical(model.FreeParameter("a"), model.FreeParameter("b"));
            model.Observe("place", law, labels, Response.Multinomial([counts]));
            return Density.Evaluate(model, 0, 0)[0];
        }
    }

    [Fact]
    public void TwoColumnsMatchBinomialNearTheFittedProbability()
    {
        var binary = new Model();
        binary.Observe("yes", new Binomial(Logistic(binary.FreeParameter("x"))), Response.Binomial([731059], 1000000));
        var grouped = new Model();
        grouped.Observe("yes", new Categorical(grouped.FreeParameter("x")), ["no", "yes"],
            Response.Multinomial([[268941, 731059]]));
        var expected = Density.Evaluate(binary, 1);
        var actual = Density.Evaluate(grouped, 1);
        Assert.Equal(expected[0], actual[0], 1e-12 * Math.Abs(expected[0]));
        Assert.Equal(expected[1], actual[1], 1e-12 * Math.Abs(expected[1]));
    }

    [Fact]
    public void TwoColumnsMatchBinomialCountsIncludingZeroTrials()
    {
        var table = Response.Multinomial([[3, 4], [0, 0], [1, 9], [6, 0], [0, 7], [100, 20]]);
        var dim = new Dimension("row", table.Count);
        var binary = new Model();
        binary.Observe("yes", new Binomial(Logistic(binary.FreeParameter("x", dim))),
            Response.Binomial([4, 0, 9, 0, 7, 20], table.Trials));
        var grouped = new Model();
        var law = new Categorical(grouped.FreeParameter("x", dim));
        grouped.AddLogDensity(Sum(law.LogProbabilities(table)));
        double[] x = [-800, 800, 0.5, -40, 40, 2];
        var expected = Density.Evaluate(binary, x);
        var actual = Density.Evaluate(grouped, x);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 1e-12 * Math.Abs(expected[i]));
        }
    }

    [Fact]
    public void LargeCountsKeepARepresentableTailWhenTheProbabilityUnderflows()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.Observe("y", new Categorical(x), ["no", "yes"], Response.Multinomial([[0, int.MaxValue]]));
        // At x = 750 both log(1 + exp(-x)) and 1 / (1 + exp(x)) round to exp(-x).
        var expected = Math.Exp(Math.Log(int.MaxValue) - 750);
        Assert.True(expected > 0);
        var values = Density.Evaluate(model, 750);
        Assert.Equal(-expected, values[0], 2 * double.Epsilon);
        Assert.Equal(expected, values[1], 2 * double.Epsilon);
    }

    [Fact]
    public void TinyWeightsAreSummedBeforeScalingByTheNumberOfTrials()
    {
        var model = new Model();
        var p = model.FreeParameter("p");
        var inputs = new DistributionInput[16];
        Array.Fill<DistributionInput>(inputs, 0);
        inputs[0] = Math.Log(4) - Log(p);
        var labels = Enumerable.Range(0, 17).Select(i => $"answer{i}").ToArray();
        var counts = new int[labels.Length];
        counts[1] = 3;
        model.Observe("y", new Categorical(inputs), labels, Response.Multinomial([counts]));

        // Three observations contribute -3 log(1 + 4p). Each of the 16 other weights is p / 4.
        var result = Density.Evaluate(model, double.Epsilon);
        Assert.Equal(-12 * double.Epsilon, result[0]);
        Assert.Equal(-12, result[1]);
    }

    [Fact]
    public void EachRowHasItsOwnPredictorsAndOneJointScore()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var law = new Categorical(x, Expr.Constant([Math.Log(2), 800, 0]));
        var counts = Response.Multinomial([[1, 1, 1], [0, 0, 0], [2, 0, 0]]);
        model.Observe("place", law, s_labels, counts);
        var options = new NutsOptions(1691) { Chains = 2, Warmup = 200, Draws = 200 };
        var fit = model.Sample(options, cancellationToken: Token);
        var terms = model.LogLikelihood(fit, "place", Token);
        var scores = terms.AsTensorSpan();
        for (var c = 0; c < fit.Chains; c++)
        {
            for (var d = 0; d < fit.Draws; d++)
            {
                var weight = Math.Exp(fit.GetDraw(c, d)["x"]);
                // The first row can occur in six orders. The last has only one order.
                Assert.Equal(Math.Log(12 * weight / Math.Pow(3 + weight, 3)), scores[c, d, 0], 1e-13);
                Assert.Equal(0, scores[c, d, 1]);
                Assert.Equal(-2 * Math.Log(2 + weight), scores[c, d, 2], 1e-13);
            }
        }

        var loo = terms.Loo(Token);
        Assert.Equal(3, loo.Pointwise.Count);
        Assert.Equal(0, loo.Pointwise[1].Elpd);
        Assert.Throws<InvalidOperationException>(() => loo.LeaveOut(0));
        Assert.Throws<InvalidOperationException>(() => model.CrossValidate("place", [0, 1, 0], options, cancellationToken: Token));
    }

    [Fact]
    public void SimulatedCountsKeepEveryTotalAndExpectedCountsKeepTheLabels()
    {
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        string[] labels = [.. s_labels];
        int[] totals = [6, 0, 9];
        var law = new Categorical(Expr.Constant([Math.Log(2), 0, 800]), Expr.Constant([Math.Log(3), 0, -800]));
        model.Scope("survey").Outcome("next", law, labels, totals);
        labels[0] = "edited";
        totals[0] = 0;
        var prior = model.SamplePrior(5000, 1691, Token);
        var expected = model.PredictExpectedResponse(prior, Token)["survey.next"];
        var actual = model.Simulate(prior, 1692, Token)["survey.next"];
        double[] means = [1, 2, 3, 0, 0, 0, 0, 9, 0];
        for (var k = 0; k < means.Length; k++)
        {
            var label = $"{k / 3}, {s_labels[k % 3]}";
            Assert.Equal(label, expected.Dimension!.ElementLabel(k));
            Assert.Equal(label, actual.Dimension!.ElementLabel(k));
            Assert.Equal(means[k], expected.Row(0, 0)[k], 1e-14);
            // A count in six trials has variance at most 1.5. Allow five standard errors of its mean.
            Assert.Equal(means[k], actual.Draws(k).Average(), 5 * Math.Sqrt(1.5 / prior.Draws));
        }

        for (var i = 0; i < prior.Draws; i++)
        {
            var row = actual.Row(0, i);
            Assert.Equal(6, row[0] + row[1] + row[2]);
            Assert.Equal(means[3..], row[3..].ToArray());
        }
    }

    [Fact]
    public void TheGuidePredictsTenMoreAnswers()
    {
        var counts = Response.Multinomial([[3, 2, 1], [1, 4, 0]]);
        var grouped = new Model();
        var a = grouped.Parameter("school", new Normal(0, 1));
        var b = grouped.Parameter("clinic", new Normal(0, 1));
        double[] miles = [-1, 1];
        grouped.Observe("place", new Categorical(a * miles, b * miles), s_labels, counts);
        grouped.Outcome("next", new Categorical(a, b), s_labels, trials: [10]);
        var options = new NutsOptions(1691) { Chains = 2, Warmup = 200, Draws = 200 };
        var draws = grouped.Sample(options, cancellationToken: Token);
        var expected = grouped.PredictExpectedResponse(draws, Token)["next"];
        var totals = grouped.Simulate(draws, 1692, Token)["next"];
        for (var c = 0; c < draws.Chains; c++)
        {
            for (var d = 0; d < draws.Draws; d++)
            {
                var draw = draws.GetDraw(c, d);
                var home = 10 / (1 + Math.Exp(draw["school"]) + Math.Exp(draw["clinic"]));
                Assert.Equal(home, expected.Row(c, d)[0], 1e-13);
                var row = totals.Row(c, d);
                Assert.Equal(10, row[0] + row[1] + row[2]);
            }
        }
    }

    [Fact]
    public void AnUpdateUsesTheSuppliedCountsAndTrialTotals()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var update = model.SamplePrior(500, 1691, Token).BeginUpdate();
        var law = new Categorical(update.Retain("x"), 0);
        update.Observe("place", law, s_labels, Response.Multinomial([[1, 1, 2]]));
        update.Outcome("next", law, s_labels, [7]);
        var fit = update.Update(cancellationToken: Token);
        var chance = update.PredictExpectedResponse(fit, Token)["next"];
        Assert.Equal(7 / (2 + Math.Exp(fit.GetDraw(0, 0)["x"])), chance.Row(0, 0)[0], 1e-14);
        Assert.Equal(4, update.Simulate(fit, 1692, Token)["place"].Row(0, 0).ToArray().Sum());
    }

    [Fact]
    public void InvalidCountsAndLabelsLeaveTheModelUnchanged()
    {
        var model = new Model();
        var law = new Categorical(model.FreeParameter("x"), 0);
        var counts = Response.Multinomial([[2, 1]]);
        Assert.Throws<ArgumentException>("labels", () => model.Observe("place", law, s_labels, counts));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("place", law, ["a", "b"], counts));
        Assert.Throws<ArgumentException>("counts", () => law.LogProbabilities(counts));
        Assert.Throws<ArgumentException>("trials", () => model.Outcome("place", law, s_labels, [-1]));
        Assert.Throws<ArgumentException>("trials", () => model.Outcome("place", law, s_labels, []));
        model.Scope("survey").Observe("place", law, s_labels, Response.Multinomial([[1, 1, 1]]));
        model.Outcome("place", law, s_labels, [3]);
        Assert.Equal(Math.Log(6.0 / 27), Density.Evaluate(model, 0)[0], 1e-14);
    }
}
