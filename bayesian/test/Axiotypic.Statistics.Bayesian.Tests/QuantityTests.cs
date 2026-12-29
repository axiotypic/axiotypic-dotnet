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
        // The first draw has no weight, so it has no value for the new parameters.
        ["expanded"] = () => Expand(Weighted()).Updated,
        ["resampled"] = () => Weighted().Resample(5, Token),
        ["moved"] = () => Move(Expand(Weighted())),
        ["imported"] = () => NetMCImportTests.Import("weighted"),
        ["means"] = () => Predict((model, fit) => model.PredictExpectedResponse(fit, Token)),
        ["simulated"] = () => Predict((model, fit) => model.Simulate(Weighted(fit), 3, Token)),
    };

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
