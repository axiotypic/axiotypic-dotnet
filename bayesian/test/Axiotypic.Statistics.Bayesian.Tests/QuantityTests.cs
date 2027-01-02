// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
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
    public void CountsAndCopiesDistinguishChainsFromElements()
    {
        var draws = Fit();
        var theta = draws["theta"];
        Assert.Equal((2, 20, 40L), (draws.Chains, draws.DrawsPerChain, draws.TotalDraws));
        Assert.Equal((3, 20, 40L), (theta.ElementCount, theta.DrawsPerChain, theta.TotalDraws));
        Assert.Equal(draws.Draws, draws.DrawsPerChain);
        Assert.Equal(theta.Length, theta.ElementCount);
        Assert.Throws<InvalidOperationException>(() => theta.ToArray());
        Assert.Throws<InvalidOperationException>(() => theta.ToChainArrays());
        Assert.Throws<ArgumentOutOfRangeException>("element", () => theta.ToArray(element: -1));
        Assert.Throws<ArgumentOutOfRangeException>("element", () => theta.ToChainArrays(element: 3));

        var mu = draws["mu"];
        Assert.Equal(1, mu.ElementCount);
        Assert.Equal(mu.Draws(), mu.ToArray());
        Assert.Equal(mu.ByChain()[1], mu.ToChainArrays()[1]);
        Assert.Equal(theta.Draws(element: 0), theta.ToArray(element: 0));
        Assert.Equal(theta.ByChain(element: 0)[1], theta.ToChainArrays(element: 0)[1]);
        var all = theta.Summaries(Token);
        Assert.Equal(3, all.Count);
        Assert.Equal(all[0], theta.Summary(element: 0, level: 0.9, cancellationToken: Token));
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
            var copy = quantity.ToArray();
            var chains = quantity.ToChainArrays();
            Assert.Equal(quantity.Draws(), copy);
            Assert.Equal(copy, chains.SelectMany(chain => chain));
            Assert.Equal(quantity.Variable.ToArray(element: quantity.Element), copy);
            copy[0]++;
            chains[1][0]++;
            Assert.NotEqual(copy[0], quantity.ChainValues(0)[0]);
            Assert.NotEqual(chains[1][0], quantity.ChainValues(1)[0]);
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

    [Theory]
    [MemberData(nameof(Kinds))]
    public void OnlyAScalarCanLeaveOutTheElement(string kind)
    {
        var draws = s_kinds[kind]();
        foreach (var variable in draws.Variables)
        {
            (Func<object> Omitted, Func<object> First)[] calls =
            [
                (() => variable.Draws(), () => variable.Draws(0)),
                (() => variable.ByChain(), () => variable.ByChain(0)),
                (() => variable.Summary(), () => variable.Summary(0)),
                (() => variable.Summary(level: 0.5), () => variable.Summary(0, 0.5)),
                (() => variable.Quantile(0.3), () => variable.Quantile(0.3, 0)),
                (() => variable.Probability(value => value > 0), () => variable.Probability(value => value > 0, 0)),
                (() => variable.ShortestInterval(), () => variable.ShortestInterval(element: 0)),
                (() => variable.ShortestInterval(0.5), () => variable.ShortestInterval(0.5, 0)),
                (() => variable.ProbabilityPrecision(value => value > 0), () => variable.ProbabilityPrecision(value => value > 0, 0)),
                (() => variable.QuantilePrecision(0.3), () => variable.QuantilePrecision(0.3, 0)),
                (() => variable.StandardDeviationPrecision(), () => variable.StandardDeviationPrecision(0)),
            ];
            foreach (var (omitted, first) in calls)
            {
                // An explicit zero always works.
                var expected = first();
                if (variable.Length == 1)
                {
                    Assert.Equivalent(expected, omitted(), strict: true);
                    continue;
                }

                var error = Assert.Throws<InvalidOperationException>(omitted);
                Assert.Contains($"'{variable.Name}' has {variable.Length} elements", error.Message, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void ANumberAloneIsTheLevelOfAShortestInterval()
    {
        var draws = Declare().SamplePrior(20, 1, Token);
        var (mu, theta) = (draws["mu"], draws["theta"]);

        // 95 / 100 is the integer 0. Neither it nor 1 is a level, and neither may choose an element.
        Assert.Throws<ArgumentOutOfRangeException>("level", () => mu.ShortestInterval(95 / 100));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => mu.ShortestInterval(1));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => draws.GetQuantity("theta", 1).ShortestInterval(0));
        Assert.Throws<InvalidOperationException>(() => theta.ShortestInterval(95 / 100));
        Assert.Throws<InvalidOperationException>(() => theta.ShortestInterval(1));
    }

    [Fact]
    public void ANamedElementOfAShortestIntervalHasLevelNineTenths()
    {
        var draws = Declare().SamplePrior(20, 1, Token);
        Assert.Equal(draws["mu"].ShortestInterval(0.9, 0), draws["mu"].ShortestInterval(element: 0));
        Assert.Equal(draws["theta"].ShortestInterval(0.9, 0), draws["theta"].ShortestInterval(element: 0));
        Assert.Equal(draws["theta"].ShortestInterval(0.9, 1), draws["theta"].ShortestInterval(element: 1));
        Assert.NotEqual(draws["theta"].ShortestInterval(element: 0), draws["theta"].ShortestInterval(element: 1));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AQuantityGivesTheSameEstimatesAsItsElement(string kind)
    {
        var draws = s_kinds[kind]();
        foreach (var quantity in draws.Quantities)
        {
            var (variable, element) = (quantity.Variable, quantity.Element);
            Assert.Same(quantity, draws.GetQuantity(variable.Name, element));
            Assert.Equal(variable.ByChain(element), quantity.ByChain());
            Assert.Equal(variable.Summary(element, 0.9, Token), quantity.Summary());
            Assert.Equal(variable.Summary(element, 0.5, Token), quantity.Summary(0.5, Token));
#pragma warning disable xUnit1051 // The overload without a token is what this line checks.
            Assert.Equal(variable.Summary(element, 0.5, Token), quantity.Summary(0.5));
#pragma warning restore xUnit1051
            Assert.Equal(variable.Quantile(0.3, element), quantity.Quantile(0.3));
            Assert.Equal(variable.Probability(value => value > 0, element), quantity.Probability(value => value > 0));
            Assert.Equal(variable.ShortestInterval(0.9, element), quantity.ShortestInterval());
            Assert.Equal(variable.ShortestInterval(0.5, element), quantity.ShortestInterval(0.5));
            var copy = new double[draws.Chains * draws.Draws];
            quantity.CopyDrawsTo(new TensorSpan<double>(copy, [draws.Chains, draws.Draws]));
            Assert.Equal(quantity.Draws(), copy);
        }
    }

    [Fact]
    public void ANamePositionOrLabelSelectsAQuantity()
    {
        var draws = Fit();
        Assert.Same(draws.Quantities[0], draws.GetQuantity("mu"));
        Assert.Same(draws.Quantities[2], draws.GetQuantity("theta", 1));
        Assert.Same(draws.Quantities[2], draws.GetQuantity("theta", "B"));
        Assert.Same(draws.Quantities[8], draws.GetQuantity("double", "C"));
        var kept = draws.Keep("double", "theta");
        Assert.Same(kept.Quantities[4], kept.GetQuantity("theta", "B"));
        Assert.Equal(draws.GetQuantity("theta", "B").Draws(), Reload(kept).GetQuantity("theta", "B").Draws());
        Assert.Equal("theta[B]", Weighted(draws).GetQuantity("theta", "B").Summary().Name);
    }

    [Fact]
    public void AQuantityThatDoesNotExistIsRefused()
    {
        var draws = Declare().SamplePrior(5, 1, Token);
        Assert.Throws<KeyNotFoundException>(() => draws.GetQuantity("nu"));
        Assert.Throws<KeyNotFoundException>(() => draws.GetQuantity("nu", 0));
        Assert.Throws<KeyNotFoundException>(() => draws.GetQuantity("nu", "A"));
        Assert.Throws<ArgumentException>("name", () => draws.GetQuantity("theta"));
        Assert.Throws<ArgumentOutOfRangeException>("element", () => draws.GetQuantity("theta", -1));
        Assert.Throws<ArgumentOutOfRangeException>("element", () => draws.GetQuantity("theta", 3));
        Assert.Throws<ArgumentNullException>("label", () => draws.GetQuantity("theta", null!));

        // The match is exact, and it uses neither the name in a summary nor a position.
        foreach (var label in new[] { "b", " B", "1", "theta[B]" })
        {
            var error = Assert.Throws<KeyNotFoundException>(() => draws.GetQuantity("theta", label));
            Assert.Contains($"'{label}'", error.Message, StringComparison.Ordinal);
        }

        // A summary shows shift[0], but 0 is a position there and nobody declared it.
        Assert.Throws<ArgumentException>("label", () => draws.GetQuantity("shift", "0"));
        Assert.Throws<ArgumentException>("label", () => draws.GetQuantity("mu", "mu"));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void OptionalLookupFindsTheSameObjectsAsTheOtherLookups(string kind)
    {
        var draws = s_kinds[kind]();
        foreach (var variable in draws.Variables)
        {
            Assert.True(draws.TryGetVariable(variable.Name, out var found));
            Assert.Same(variable, found);
        }

        foreach (var quantity in draws.Quantities)
        {
            var (variable, element) = (quantity.Variable, quantity.Element);
            Assert.True(draws.TryGetQuantity(variable.Name, element, out var found));
            Assert.Same(quantity, found);
            Assert.False(draws.TryGetQuantity(variable.Name, variable.ElementCount, out var beyond));
            Assert.Null(beyond);
            if (variable.ElementCount == 1)
            {
                Assert.True(draws.TryGetQuantity(variable.Name, out var scalar));
                Assert.Same(quantity, scalar);
            }
        }
    }

    // No call here uses the null-forgiving operator, so the build fails if the compiler loses track of null.
    [Fact]
    public void AMissingVariableOrElementIsFalseAndNull()
    {
        var fit = Fit();
        var kept = fit.Keep("theta");
        foreach (var draws in new[] { kept, Reload(kept) })
        {
            Assert.Equal(draws["theta"].Mean(1), draws.TryGetVariable("theta", out var theta) ? theta.Mean(1) : double.NaN);
            Assert.Equal(draws["theta"].Mean(1), draws.TryGetQuantity("theta", "B", out var b) ? b.Mean() : double.NaN);

            // Keep dropped mu. The others were never there, and a blank name is like any other.
            foreach (var name in new[] { "mu", "nu", "Theta", "theta ", "theta[B]", "", " " })
            {
                Assert.False(draws.TryGetVariable(name, out var variable));
                Assert.Null(variable);
                Assert.False(draws.TryGetQuantity(name, out var scalar));
                Assert.Null(scalar);
                Assert.False(draws.TryGetQuantity(name, 0, out var byPosition));
                Assert.Null(byPosition);
                Assert.False(draws.TryGetQuantity(name, "B", out var byLabel));
                Assert.Null(byLabel);
            }

            foreach (var label in new[] { "b", " B", "1", "theta[B]", "" })
            {
                Assert.False(draws.TryGetQuantity("theta", label, out var missing));
                Assert.Null(missing);
            }
        }

        Assert.True(fit.TryGetQuantity("mu", out var mu));
        Assert.Same(fit.GetQuantity("mu"), mu);
    }

    [Fact]
    public void OptionalLookupStillRefusesAnInvalidOrUnclearRequest()
    {
        var draws = Declare().SamplePrior(5, 1, Token);
        Assert.Throws<ArgumentNullException>("name", () => draws.TryGetVariable(null!, out _));
        Assert.Throws<ArgumentNullException>("name", () => draws.TryGetQuantity(null!, out _));
        Assert.Throws<ArgumentNullException>("name", () => draws.TryGetQuantity(null!, 0, out _));
        Assert.Throws<ArgumentNullException>("name", () => draws.TryGetQuantity(null!, "A", out _));

        // These can never be right, so the answer does not depend on whether the draws have the variable.
        foreach (var name in new[] { "theta", "nu" })
        {
            Assert.Throws<ArgumentNullException>("label", () => draws.TryGetQuantity(name, null!, out _));
            Assert.Throws<ArgumentOutOfRangeException>("element", () => draws.TryGetQuantity(name, -1, out _));
        }

        // The variable is there, but the request does not say which element.
        Assert.Throws<ArgumentException>("name", () => draws.TryGetQuantity("theta", out _));
        Assert.Throws<ArgumentException>("label", () => draws.TryGetQuantity("shift", "0", out _));
        Assert.Throws<ArgumentException>("label", () => draws.TryGetQuantity("mu", "mu", out _));
    }

    [Fact]
    public void AGroupKeyIsALabelAndNotAPosition()
    {
        var model = new Model();
        model.ParameterBy("effect", new Normal(0, 1), GroupIndex.Create(Series.Create([2, 1, 0], name: "school"), [2, 1, 0]));
        var draws = model.SamplePrior(5, 1, Token);
        Assert.Equal(0, draws.GetQuantity("effect", "2").Element);
        Assert.Equal(2, draws.GetQuantity("effect", 2).Element);

        // Two keys with the same text cannot be told apart, so no element of the dimension has a label.
        var unclear = new Model();
        SummaryNameTests.Room[] rooms = [new("A", 1), new("A", 2)];
        unclear.ParameterBy("effect", new Normal(0, 1), GroupIndex.Create(new SummaryNameTests.Rooms(rooms), rooms));
        var prior = unclear.SamplePrior(5, 1, Token);
        Assert.Throws<ArgumentException>("label", () => prior.GetQuantity("effect", "A"));
        Assert.Equal(1, prior.GetQuantity("effect", 1).Element);
    }

    [Fact]
    public void ADesignColumnIsALabelUnlessAnotherColumnSharesIt()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("dose", [0, 1, 2])
            .Continuous<double>("Intercept", [3, 1, 4]).Build();
        var model = new Model();
        model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var draws = model.SamplePrior(5, 1, Token);
        Assert.Equal(1, draws.GetQuantity("beta", "dose").Element);
        var error = Assert.Throws<ArgumentException>("label", () => draws.GetQuantity("beta", "Intercept"));
        Assert.Contains("Elements 0 and 2", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("label", () => draws.TryGetQuantity("beta", "Intercept", out _));
    }

    [Fact]
    public void AProbabilityOfAnAnswerHasTheRowAndTheAnswerAsItsLabel()
    {
        var model = new Model();
        var cut = model.Thresholds("cut", ["never", "sometimes", "always"], new Normal(0, 1), new HalfNormal(1));
        model.Outcome("next", new OrderedLogistic(0, cut), 2);
        var draws = model.SamplePrior(5, 1, Token);
        Assert.Equal(4, model.PredictExpectedResponse(draws, Token).GetQuantity("next", "1, sometimes").Element);

        // A simulated answer has only its row, which is a position.
        var simulated = model.Simulate(draws, 2, Token);
        Assert.Throws<ArgumentException>("label", () => simulated.GetQuantity("next", "1"));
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
