// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

public sealed class QuantityTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly Dictionary<string, Func<DrawSet>> s_kinds = new()
    {
        ["prior"] = () => Declare().SamplePrior(5, 1, Token),
        ["oneDraw"] = () => Declare().SamplePrior(1, 1, Token),
        ["posterior"] = Fit,
        ["kept"] = () => Fit().Keep("theta", "mu"),
        ["reloaded"] = () => Reload(Fit()),
        ["weighted"] = Weighted,
        ["equallyWeighted"] = () => Fit().Reweight(_ => 0, cancellationToken: Token),
        // All but two weights are too small for a double and round to zero.
        ["extremeWeights"] = () => Fit().Reweight(
            draw => draw is { Chain: 1, Draw: 2 } ? 0 : draw is { Chain: 1, Draw: 5 } ? -1 : -2000, smooth: false, Token),
        ["tiedWeights"] = () => TwoAndSix(0),
        ["nearlyTiedWeights"] = () => TwoAndSix(-2e-12),
        ["reloadedWeights"] = () => Reload(Weighted()),
        // The first draw has no weight, so it has no value for the new parameters.
        ["expanded"] = () => Expand(Weighted()).Updated,
        ["resampled"] = () => Weighted().Resample(5, Token),
        ["moved"] = () => Move(Expand(Weighted())),
        ["imported"] = () => NetMCImportTests.Import("weighted"),
        ["means"] = () => Predict((model, fit) => model.PredictExpectedResponse(fit, Token)),
        ["weightedMeans"] = () => Predict((model, fit) => model.PredictExpectedResponse(Weighted(fit), Token)),
        ["simulated"] = () => Predict((model, fit) => model.Simulate(Weighted(fit), 3, Token)),
    };

    private static readonly string[] s_weightedKinds =
    [
        "weighted", "equallyWeighted", "extremeWeights", "tiedWeights", "nearlyTiedWeights", "reloadedWeights", "expanded",
        "imported", "weightedMeans", "simulated",
    ];

    public static TheoryData<string> Kinds => [.. s_kinds.Keys];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void TablesKeepEveryBitOfTheIndividualSummaries(string kind)
    {
        var draws = s_kinds[kind]();
        var table = draws.Summary(Token);
        var selected = draws.Quantities.Summary(Token);
        var variables = draws.Variables.SelectMany(variable => variable.Summaries()).ToArray();
        var shortest = draws.Summary(new SummaryOptions(0.75, SummaryInterval.Shortest), Token);
        for (var i = 0; i < draws.Quantities.Count; i++)
        {
            var q = draws.Quantities[i];
            var expected = q.Variable.Summary(q.Element, 0.9, Token);
            Check(expected, table[i]);
            Check(expected, selected[i]);
            Check(expected, variables[i]);
            var interval = q.Variable.ShortestInterval(0.75, q.Element);
            Check(expected with { Lower = interval.Lower, Upper = interval.Upper }, shortest[i]);
        }

        static void Check(ElementSummary expected, ElementSummary actual)
        {
            Assert.Equal(expected.Name, actual.Name);
            Assert.Equal(Bits(expected), Bits(actual));
        }

        static long[] Bits(ElementSummary row)
        {
            double[] values = [row.Mean, row.StandardDeviation, row.Lower, row.Upper, row.MonteCarloStandardError,
                row.EffectiveSampleSize, row.RHat, row.RankNormalizedRHat, row.BulkEffectiveSampleSize, row.TailEffectiveSampleSize];
            return Array.ConvertAll(values, BitConverter.DoubleToInt64Bits);
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void SingleEstimatesKeepEveryBitOfTheSummary(string kind)
    {
        foreach (var q in s_kinds[kind]().Quantities)
        {
            var summary = q.Variable.Summary(q.Element, 0.9, Token);
            AssertBits(summary.Mean, q.Mean());
            AssertBits(summary.Mean, q.Variable.Mean(q.Element));
            AssertBits(summary.StandardDeviation, q.StandardDeviation());
            AssertBits(summary.StandardDeviation, q.Variable.StandardDeviation(q.Element));
            AssertBits(q.Variable.Quantile(0.5, q.Element), q.Median());
            AssertBits(q.Variable.Quantile(0.5, q.Element), q.Variable.Median(q.Element));
        }

        static void AssertBits(double expected, double actual) =>
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(actual));
    }

    // Works out each estimate again from the public values and weights, by the definitions in the documentation.
    [Theory]
    [MemberData(nameof(Kinds))]
    public void SingleEstimatesFollowFromTheExportedDrawsAndWeights(string kind)
    {
        var draws = s_kinds[kind]();
        var weighted = s_weightedKinds.Contains(kind);
        Assert.Equal(weighted, draws.HasImportanceWeights);
        foreach (var q in draws.Quantities)
        {
            var rows = q.Draws().Zip(draws.Weights(), (value, weight) => (Value: value, Weight: weight))
                .Where(row => row.Weight > 0).OrderBy(row => row.Value).ToArray();
            var tolerance = 1e-12 * (1 + rows.Max(row => Math.Abs(row.Value)));
            var mean = rows.Sum(row => row.Weight * row.Value);
            Assert.Equal(mean, q.Mean(), tolerance);

            var variance = rows.Sum(row => row.Weight * (row.Value - mean) * (row.Value - mean));
            if (rows.Length == 1)
            {
                Assert.Equal(double.NaN, q.StandardDeviation());
            }
            else
            {
                variance *= weighted ? 1 : rows.Length / (rows.Length - 1.0);
                Assert.Equal(variance, q.StandardDeviation() * q.StandardDeviation(), tolerance * (1 + Math.Sqrt(variance)));
            }

            // The weights are rounded, so their sum can fall one step short of a half.
            var total = new CompensatedSum();
            var median = weighted ? rows.First(row => Math.BitIncrement(Add(row.Weight)) >= 0.5).Value
                : (rows[(rows.Length - 1) / 2].Value + rows[rows.Length / 2].Value) / 2;
            Assert.Equal(median, q.Median(), tolerance);

            double Add(double weight)
            {
                total.Add(weight);
                return total.Value;
            }
        }
    }

    // With equal weights the value 2 already holds half of the total. In the second case it holds 0.4999999999995, so only
    // the value 6 takes the sum past a half.
    [Theory]
    [InlineData(0, 2)]
    [InlineData(-2e-12, 6)]
    public void TheWeightedMedianNeedsHalfOfTheWeight(double logWeightOfTwo, double expected)
    {
        var value = TwoAndSix(logWeightOfTwo)["value"];
        Assert.Equal(expected, value.Median());
        Assert.Equal(expected, value.Quantile(0.5));
    }

    // The mean is 0.75 * 2 + 0.25 * 6 = 3, and the variance is 0.75 * 1 + 0.25 * 9 = 3. The first value already holds more
    // than half of the weight. An average that ignored the weights would be 4. Each resampled row then counts equally.
    [Fact]
    public void ValuesTwoAndSixWithWeightsThreeAndOneHaveMeanThree()
    {
        var updated = TwoAndSix(Math.Log(3));
        var value = updated["value"];

        Assert.True(updated.HasImportanceWeights);
        Assert.Equal(3, value.Mean(), 1e-12);
        Assert.Equal(Math.Sqrt(3), value.StandardDeviation(), 1e-12);
        Assert.Equal(2, value.Median());
        Assert.Equal([2, 6], value.Draws());
        Assert.Equal([0.75, 0.25], updated.Weights(), (a, b) => Math.Abs(a - b) < 1e-12);

        var resampled = updated.Resample(3, Token);
        Assert.False(resampled.HasImportanceWeights);
        Assert.Equal(resampled["value"].Draws().Average(), resampled["value"].Mean(), 1e-12);
    }

    // The report of the fault gives both numbers. Averaging the values alone even has the wrong sign.
    [Fact]
    public void TheWeightedMeanHasTheSignThatAPlainAverageLoses()
    {
        var model = new Model();
        model.Parameter("theta", new Normal(0, 1));
        var theta = model.SamplePrior(40, 3, Token).Reweight(draw => draw["theta"], smooth: false, Token)["theta"];
        Assert.Equal(-0.1623, theta.Draws().Average(), 5e-5);
        Assert.Equal(0.6334, theta.Mean(), 5e-5);
    }

    [Fact]
    public void OneRemainingDrawHasNoSpread()
    {
        var fit = Fit();
        var mu = fit.Reweight(draw => draw is { Chain: 1, Draw: 3 } ? 0 : double.NegativeInfinity, cancellationToken: Token)["mu"];
        var expected = fit.GetDraw(1, 3)["mu"];
        Assert.Equal((expected, double.NaN, expected), (mu.Mean(), mu.StandardDeviation(), mu.Median()));
    }

    [Fact]
    public void AVectorNeedsAnElementForASingleEstimate()
    {
        var theta = Declare().SamplePrior(5, 1, Token)["theta"];
        foreach (var estimate in new Func<double>[] { theta.Mean, theta.StandardDeviation, theta.Median })
        {
            Assert.Equal("'theta' has 3 elements. Give the position of one.",
                Assert.Throws<InvalidOperationException>(() => estimate()).Message);
        }

        foreach (var estimate in new Func<int, double>[] { theta.Mean, theta.StandardDeviation, theta.Median })
        {
            Assert.Throws<ArgumentOutOfRangeException>("element", () => estimate(-1));
            Assert.Throws<ArgumentOutOfRangeException>("element", () => estimate(3));
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryKindOfDrawsListsItsElementsInTheOrderOfTheSummary(string kind)
    {
        var draws = s_kinds[kind]();
        var quantities = draws.Quantities;
        Assert.Equal(draws.Summary(Token).Select(summary => summary.Name), quantities.Select(quantity => quantity.Name));
        Assert.Equal(draws.Variables.SelectMany(variable => Enumerable.Range(0, variable.Length).Select(i => (variable, i))),
            quantities.Select(quantity => (quantity.Variable, quantity.Element)));
        foreach (var quantity in quantities)
        {
            Assert.Same(draws, quantity.Source);
            var chains = quantity.Variable.ByChain(quantity.Element);
            for (var chain = 0; chain < draws.Chains; chain++)
            {
                var values = quantity.ChainValues(chain);
                Assert.Equal([draws.Draws], values.Lengths.ToArray());
                var copy = new double[draws.Draws];
                values.FlattenTo(copy);
                Assert.Equal(chains[chain], copy);
                for (var draw = 0; draw < draws.Draws; draw++)
                {
                    Assert.Equal(draws.GetDraw(chain, draw)[quantity.Variable.Name, quantity.Element], values[draw]);
                }
            }

            Assert.Equal(quantity.Variable.Draws(quantity.Element), quantity.Draws());
        }
    }

    [Fact]
    public void NamesComeFromTheVariableAndTheElement()
    {
        string[] names = ["mu", "theta[A]", "theta[B]", "theta[C]", "shift[0]", "shift[1]", "double[A]", "double[B]", "double[C]"];
        Assert.Equal(names, Fit().Quantities.Select(quantity => quantity.Name));
        Assert.Equal([.. names[1..4], "mu"], Fit().Keep("theta", "mu").Quantities.Select(quantity => quantity.Name));
    }

    // QuantityTests.fs makes the same choices with Seq, and expects the same names and positions.
    [Fact]
    public void LinqChoosesQuantities()
    {
        var draws = Declare().SamplePrior(5, 1, Token);
        var chosen = draws.Quantities.Where(quantity => quantity.Variable.Name is "mu" or "theta");
        Assert.Equal([("mu", 0), ("theta[A]", 0), ("theta[B]", 1), ("theta[C]", 2)],
            chosen.Select(quantity => (quantity.Name, quantity.Element)));
        var one = draws.Quantities.Single(quantity => quantity.Name == "theta[B]");
        Assert.Equal(draws["theta"].Draws(1), one.Draws());
        var rest = draws.Quantities.Except(chosen).Where(quantity => !quantity.Variable.IsDeterministic);
        Assert.Equal(["shift[0]", "shift[1]"], rest.Select(quantity => quantity.Name));
    }

    [Fact]
    public void AChainIsBorrowedAndNotCopied()
    {
        var draws = Fit();
        foreach (var quantity in draws.Quantities)
        {
            for (var chain = 0; chain < draws.Chains; chain++)
            {
                var values = quantity.ChainValues(chain);
                var stored = quantity.Variable.ChainValues(chain);
                for (var draw = 0; draw < draws.Draws; draw++)
                {
                    Assert.True(Unsafe.AreSame(in stored[draw, quantity.Element], in values[draw]));
                }

                Assert.Equal(quantity.Variable.Length == 1, values.TryGetSpan([0], draws.Draws, out _));
            }

            // The other export belongs to the caller.
            var copy = quantity.Draws();
            copy[0]++;
            Assert.NotEqual(copy[0], quantity.ChainValues(0)[0]);
        }
    }

    [Fact]
    public void AChainOutsideTheSetIsRefused()
    {
        var quantity = Fit().Quantities[1];
        Assert.Throws<ArgumentOutOfRangeException>("chain", () => _ = quantity.ChainValues(-1).Rank);
        Assert.Throws<ArgumentOutOfRangeException>("chain", () => _ = quantity.ChainValues(2).Rank);
    }

    [Fact]
    public void EveryCallReturnsTheSameReadOnlyList()
    {
        var draws = Declare().SamplePrior(5, 1, Token);
        var lists = new IReadOnlyList<ElementDraws>[8];
        Parallel.For(0, lists.Length, new ParallelOptions { CancellationToken = Token }, i => lists[i] = draws.Quantities);
        Assert.All(lists, list => Assert.Same(draws.Quantities, list));
        Assert.True(((IList<ElementDraws>)draws.Quantities).IsReadOnly);
    }

    // A scalar, a vector with named elements, one without names and a calculation.
    private static Model Declare()
    {
        var model = new Model();
        var school = new Dimension("school", ["A", "B", "C"]);
        var mu = model.Parameter("mu", new Normal(0, 1));
        var theta = model.Parameter("theta", new Normal(mu, 1), school);
        var shift = model.Parameter("shift", new HalfNormal(1), new Dimension("item", 2));
        model.Deterministic("double", 2 * theta, school);
        model.Observe("y", new Normal(theta + Functions.Sum(shift), 1), [0.4, -0.7, 0.2]);
        return model;
    }

    // The values 2 and 6, where 6 has the log weight 0 before the weights are scaled to add up to one.
    private static UpdatedPosterior TwoAndSix(double logWeightOfTwo)
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(2, 1, Token);
        var x = prior["x"].Draws();
        var batch = prior.Reweight(draw => draw.Draw == 0 ? logWeightOfTwo : 0, smooth: false, Token).BeginUpdate();
        batch.Deterministic("value", 2 + (4 * (batch.Fitted("x") - x[0]) / (x[1] - x[0])));
        return batch.Update(cancellationToken: Token);
    }

    private static Posterior Fit() => Fit(Declare());

    private static Posterior Fit(Model model) =>
        model.Sample(new NutsOptions(7) { Chains = 2, Warmup = 30, Draws = 20 }, cancellationToken: Token);

    private static UpdatedPosterior Weighted() => Weighted(Fit());

    private static UpdatedPosterior Weighted(Posterior fit) => fit.Reweight(
        draw => draw is { Chain: 0, Draw: 0 } ? double.NegativeInfinity : 0.3 * draw["mu"], cancellationToken: Token);

    private static Predictions Predict(Func<Model, Posterior, Predictions> predict)
    {
        var model = Declare();
        return predict(model, Fit(model));
    }
}
