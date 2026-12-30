// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian.Sampling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Chooses where each chain starts, so that the chains disagree in a known way.</summary>
public sealed class CompareChainsTests
{
    private static readonly double[] s_products = [3.8, 4.4, 4.1, 3.6, 4.2, 4.0, 3.9, 4.3];

    // The code in bayesian/Sampling.md, under "Find out why chains disagree", and in the documentation of CompareChains.
    [Fact]
    public void TheGuideExampleFindsFlippedSigns()
    {
        var model = new Model();
        var a = model.Parameter("a", new Normal(0, 2));
        var b = model.Parameter("b", new Normal(0, 2));
        model.Observe("y", new Normal(a * b, 1), [3.8, 4.4, 4.1, 3.6, 4.2, 4.0, 3.9, 4.3]);
        var fit = model.Sample(new NutsOptions(2), cancellationToken: TestContext.Current.CancellationToken);
        var comparison = model.CompareChains(fit, TestContext.Current.CancellationToken);

        Assert.Equal(ChainDisagreement.RowsAgree, comparison.Disagreement);
        Assert.True(comparison.ExpectedRHat < ChainComparison.MaxRowRHat);
        Assert.Contains("fix a sign", comparison.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void FlippedSignsAgreeAboutTheRowsAndTheirExpectedValues()
    {
        var model = Product(out var a, out _);
        var fit = Sample(model, [3, 1.3], [1.5, 2.5], [-3, -1.3], [-1.5, -2.5]);
        var comparison = Compare(model, fit);

        Assert.Equal(ChainDisagreement.RowsAgree, comparison.Disagreement);
        Assert.True(comparison.RHat > 1.5);
        Assert.True(comparison.RowRHat < ChainComparison.MaxRowRHat);
        Assert.True(comparison.ExpectedRHat < ChainComparison.MaxRowRHat);
        Assert.NotNull(comparison.SeparatedQuantity);
        Assert.Equal(fit.Chains, fit["a"].Draws().Chunk(fit.Draws).Count(chain => chain.All(v => v > 0) || chain.All(v => v < 0)));
        Assert.Contains("Run longer first", comparison.Advice, StringComparison.Ordinal);
        Assert.Contains("fix a sign only if you know", comparison.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void TwoPriorPeaksGetNoAdviceToFixASign()
    {
        var model = TwoPeaks(0);
        var comparison = Compare(model, Sample(model, [4], [4], [-4], [-4]));

        // Both peaks fit the one row equally well, and they expect opposite values for the next one.
        Assert.Equal(ChainDisagreement.RowsAgree, comparison.Disagreement);
        Assert.True(comparison.RowRHat < ChainComparison.MaxRowRHat);
        Assert.True(comparison.ExpectedRHat > 1.5);
        Assert.DoesNotContain("sign", comparison.Advice, StringComparison.Ordinal);
        Assert.DoesNotContain("order", comparison.Advice, StringComparison.Ordinal);
        Assert.Contains("Run longer first", comparison.Advice, StringComparison.Ordinal);
        Assert.Contains("Report each answer", comparison.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void SwappedLabelsWithoutExpectedValuesGetConditionalAdvice()
    {
        double[] y = [-3.2, -2.4, -1.9, -2.6, -2.9, 2.1, 2.8, 3.1, 2.4, 2.7];
        var model = new Model();
        var first = model.Parameter("first", new Normal(0, 5));
        var second = model.Parameter("second", new Normal(0, 5));
        model.ObserveLogLikelihoods("y", LogAddExp(new Normal(first, 1).LogDensities(y), new Normal(second, 1).LogDensities(y)) - Math.Log(2),
            LikelihoodKind.Density, y);
        var comparison = Compare(model, Sample(model, [-2.5, 2.5], [-2.5, 2.5], [2.5, -2.5], [2.5, -2.5]));

        Assert.Equal(ChainDisagreement.RowsAgree, comparison.Disagreement);
        Assert.Null(comparison.ExpectedRHat);
        Assert.Null(Assert.Single(comparison.Rows).ExpectedRow);
        Assert.Contains("Run longer first", comparison.Advice, StringComparison.Ordinal);
        Assert.Contains("only if you know", comparison.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void AChainFarFromTheOthersIsStuck()
    {
        // Ten rows near 10 and six near -10. A chain that starts at -10 cannot cross to the better peak.
        double[] y = [9.1, 9.6, 9.8, 10, 10.1, 10.2, 10.4, 10.5, 10.9, 11.3, -9.2, -9.7, -10, -10.1, -10.4, -10.8];
        var model = new Model();
        model.Observe("y", new StudentT(4, model.Parameter("mu", new Normal(0, 100)), 1), y);
        var comparison = Compare(model, Sample(model, [10], [10], [10], [-10]));

        Assert.Equal(ChainDisagreement.Stuck, comparison.Disagreement);
        Assert.Equal(10, comparison.LogDensityGapLimit);
        Assert.True(comparison.LogDensityGap > 20);
        Assert.Equal(comparison.LogDensities.Max() - comparison.LogDensities.Min(), comparison.LogDensityGap);
        Assert.Equal(comparison.LogDensities.Min(), comparison.LogDensities[3]);
        Assert.Equal(comparison.LogLikelihoods.Min(), comparison.LogLikelihoods[3]);
        Assert.Contains("better points", comparison.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void TwoSettledAnswersDifferAboutTheRow()
    {
        // The row is closer to the upper prior peak, but not by enough to rule out the lower one.
        var model = TwoPeaks(1);
        var comparison = Compare(model, Sample(model, [4], [4], [-4], [-4]));

        Assert.Equal(ChainDisagreement.RowsDiffer, comparison.Disagreement);
        Assert.True(comparison.ChainsSettled);
        Assert.True(comparison.LogDensityGap < comparison.LogDensityGapLimit);
        Assert.True(comparison.RowRHat >= ChainComparison.MaxRowRHat);
        Assert.Contains("Report each answer", comparison.Advice, StringComparison.Ordinal);
        Assert.DoesNotContain("sign", comparison.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void AFitThatPassesHasNoReason()
    {
        var model = new Model();
        model.Observe("y", new Normal(model.Parameter("mu", new Normal(0, 10)), 1), [1.2, 0.7, 1.9, 1.4]);
        var fit = Sample(model, [0], [1], [2], [3]);
        var comparison = Compare(model, fit);

        Assert.True(fit.CheckSampling().Passed);
        Assert.Equal(ChainDisagreement.None, comparison.Disagreement);
        Assert.Null(comparison.SeparatedQuantity);
        Assert.True(comparison.ChainsSettled);
        Assert.Contains("missed another answer", comparison.Advice, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, ChainDisagreement.Unknown)]
    [InlineData(-30, ChainDisagreement.Stuck)]
    public void WithoutRowsTheLogDensityDecidesAlone(double height, ChainDisagreement expected)
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1000));
        model.AddLogDensity(LogAddExp(-0.5 * (x - 20) * (x - 20), height - 0.5 * (x + 20) * (x + 20)));
        var comparison = Compare(model, Sample(model, [20], [20], [-20], [-20]));

        Assert.Equal(expected, comparison.Disagreement);
        Assert.Empty(comparison.Rows);
        Assert.Empty(comparison.LogLikelihoods);
        Assert.Null(comparison.RowRHat);
        Assert.Null(comparison.ExpectedRHat);
        Assert.Equal(-height, comparison.LogDensityGap, 0.5);
        Assert.Contains("no observed rows", comparison.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(4, 3)]
    public void TooFewChainsOrDrawsAreNotCompared(int chains, int draws)
    {
        var model = TwoPeaks(1);
        var fit = model.Sample(new NutsOptions(1546) { Chains = chains, Warmup = 100, Draws = draws },
            cancellationToken: TestContext.Current.CancellationToken);
        var comparison = Compare(model, fit);

        Assert.Equal(ChainDisagreement.Unknown, comparison.Disagreement);
        Assert.True(double.IsNaN(comparison.RHat));
        Assert.Null(comparison.Quantity);
        Assert.Equal(chains, comparison.LogDensities.Count);
        Assert.Contains("at least two chains", comparison.Advice, StringComparison.Ordinal);
        Assert.StartsWith("The fit has too few chains or draws to compare.", comparison.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void EachSetOfObservationsHasItsOwnMeasures()
    {
        // The first set settles only the product, the second gives no expected value, and the third needs the sign of a.
        double[] scores = [0.3, -0.2];
        var model = Product(out var a, out var b);
        model.ObserveLogLikelihoods("scores", new Normal(a * b, 5).LogDensities(scores), LikelihoodKind.Density, scores);
        model.Observe("signed", new Normal(a, 20), [1, 2, 3]);
        var fit = Sample(model, [3, 1.3], [1.5, 2.5], [-3, -1.3], [-1.5, -2.5]);
        var comparison = Compare(model, fit);

        Assert.Equal(["y", "scores", "signed"], comparison.Rows.Select(rows => rows.Name));
        Assert.Null(comparison.Rows[1].ExpectedRHat);
        Assert.Equal(comparison.Rows.Max(rows => rows.RHat), comparison.RowRHat);
        Assert.Equal(comparison.Rows[2].ExpectedRHat, comparison.ExpectedRHat);
        Assert.True(comparison.Rows[0].ExpectedRHat < ChainComparison.MaxRowRHat);
        Assert.True(comparison.Rows[2].ExpectedRHat > 1.5);

        // The measures match separate calls for each set.
        var totals = new double[fit.Chains];
        foreach (var rows in comparison.Rows)
        {
            var terms = model.LogLikelihood(fit, rows.Name, TestContext.Current.CancellationToken);
            var values = Enumerable.Range(0, terms.Units.Count).Select(unit => Column(terms, unit)).ToArray();
            Assert.Equal(values.Max(v => RHat(v, fit)), rows.RHat);
            Assert.Equal(rows.RHat, RHat(values[rows.Row], fit));
            for (var chain = 0; chain < fit.Chains; chain++)
            {
                totals[chain] += values.Sum(v => v.AsSpan(chain * fit.Draws, fit.Draws).ToArray().Average());
            }
        }

        Assert.All(totals.Zip(comparison.LogLikelihoods), pair => Assert.Equal(pair.First, pair.Second, 1e-9));
        Assert.Equal(RHat(fit["a"].Draws(), fit), comparison.Rows[2].ExpectedRHat);
    }

    [Theory]
    [InlineData(1.1, 50, 1.5, true, true, -9, ChainDisagreement.None)]
    [InlineData(1.6, 10, 1.049, true, true, -9, ChainDisagreement.RowsAgree)]
    [InlineData(1.6, 50, 1.049, true, true, -9, ChainDisagreement.Unknown)]
    [InlineData(1.6, 0, 1.049, false, true, -9, ChainDisagreement.Unknown)]
    [InlineData(1.6, 50, 1.05, true, true, -9, ChainDisagreement.Stuck)]
    [InlineData(1.6, 10, 1.05, true, true, -9, ChainDisagreement.RowsDiffer)]
    [InlineData(1.6, 10, 1.05, true, false, -9, ChainDisagreement.Unknown)]
    [InlineData(1.6, 50, 1.05, true, false, 9, ChainDisagreement.Unknown)]
    [InlineData(double.PositiveInfinity, 50, double.PositiveInfinity, true, false, -9, ChainDisagreement.Stuck)]
    [InlineData(double.NaN, 50, 1.5, true, true, -9, ChainDisagreement.Unknown)]
    public void TheMeasuresDecideTheName(double rHat, double gap, double rowRHat, bool separate, bool settled, double fitOfLowest,
        ChainDisagreement expected)
    {
        var quantity = Sample(TwoPeaks(1), [0], [0]).Quantities[0];
        var comparison = new ChainComparison(rHat, quantity, separate ? quantity : null, settled, [0, -gap, -gap / 2], 1,
            [0, fitOfLowest, 3], [new("y", rowRHat, 0, 1, 0)]);

        Assert.Equal(expected, comparison.Disagreement);
    }

    [Theory]
    [InlineData(1, 10, ChainDisagreement.Stuck)]
    [InlineData(2, 10, ChainDisagreement.Stuck)]
    [InlineData(8, 40, ChainDisagreement.Unknown)]
    public void TheLimitForTheGapGrowsWithTheVariationWithinAChain(double deviation, double limit, ChainDisagreement expected)
    {
        var quantity = Sample(TwoPeaks(1), [0], [0]).Quantities[0];
        var comparison = new ChainComparison(1.6, quantity, quantity, true, [0, -30], deviation, [0, -9], [new("y", 1.5, 0, null, null)]);

        Assert.Equal(limit, comparison.LogDensityGapLimit);
        Assert.Equal(expected, comparison.Disagreement);
        Assert.Equal(expected == ChainDisagreement.Unknown, comparison.Advice.Contains("far less probable", StringComparison.Ordinal));
    }

    [Fact]
    public void EqualMeansDoNotShowThatASignHasNoMeaning()
    {
        // The covariance of the two measurements is b, so its sign says whether they rise together. Both means are always zero.
        var model = new Model();
        var b = model.Parameter("b", Peaks(0.5));
        model.Observe("y", MultivariateNormal.FromFactors(Expr.Constant([0.0, 0.0]), [[Expr.Constant(1.0)], [b]], 1),
            new ReadOnlyTensorSpan<double>([1.0, 0.0], [1, 2]));
        var comparison = Compare(model, Sample(model, [4], [4], [-4], [-4]));

        Assert.Equal(ChainDisagreement.RowsAgree, comparison.Disagreement);
        Assert.Equal(1, comparison.ExpectedRHat);
        Assert.Contains("They can still disagree", comparison.Advice, StringComparison.Ordinal);
        Assert.Contains("fix a sign only if you know", comparison.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void ChainsThatNeverMovedAreNotCompared()
    {
        var model = new Model();
        model.Observe("y", new Normal(model.Parameter("x", new Normal(0, 1)), 1), [1.0]);
        var options = new NutsOptions(1546) { Warmup = 1, InitialStepSize = 1e-18, Draws = 500 };
        var fit = NutsSampler.Sample(model.Compile(), options, [[1.0], [1.0], [1.0], [1.0]],
            TestContext.Current.CancellationToken).ToPosterior(TestContext.Current.CancellationToken);
        var comparison = Compare(model, fit);

        Assert.Single(fit["x"].Draws().Distinct());
        Assert.Equal(ChainDisagreement.Unknown, comparison.Disagreement);
        Assert.True(double.IsNaN(comparison.RHat));
        Assert.Null(comparison.Quantity);
        Assert.StartsWith("Every draw is the same", comparison.ToString(), StringComparison.Ordinal);
        Assert.Contains("never moved", comparison.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnrelatedParameterDoesNotMakeADriftingFitLookSettled()
    {
        // The two peaks of a have settled, but only b explains the row. It has one wide peak, and these settings move too slowly.
        var model = new Model();
        model.Parameter("a", Peaks(0.5));
        model.Observe("y", new Normal(model.Parameter("b", new Normal(0, 1000)), 1000), [100.0]);
        var options = new NutsOptions(1546) { Warmup = 300, Draws = 500, AdaptMass = false, MaxDepth = 4, InitialStepSize = 0.1 };
        var fit = NutsSampler.Sample(model.Compile(), options, [[4, 500], [4, -500], [-4, 500], [-4, -500]],
            TestContext.Current.CancellationToken).ToPosterior(TestContext.Current.CancellationToken);
        var comparison = Compare(model, fit);

        Assert.True(comparison.RowRHat > 1.5);
        Assert.False(comparison.ChainsSettled);
        Assert.Equal(ChainDisagreement.Unknown, comparison.Disagreement);
    }

    [Fact]
    public void SmallDifferencesThatAddUpAcrossRowsRuleOutAgreement()
    {
        // Each row barely favors the upper peak. Together the 300 rows favor it by odds of about exp(96).
        const int rows = 300;
        var model = new Model();
        var x = model.Parameter("x", Peaks(0.125));
        var effects = model.Parameter("b", new Normal(0, 1), new Dimension("row", rows));
        model.Observe("y", new Normal(0.04 * x + effects, 1), [.. Enumerable.Repeat(2.0, rows)]);
        var none = new double[rows];
        var comparison = Compare(model, Sample(model, [4, .. none], [4, .. none], [-4, .. none], [-4, .. none]));

        Assert.True(comparison.RowRHat < ChainComparison.MaxRowRHat);
        Assert.True(comparison.LogDensityGap > comparison.LogDensityGapLimit);
        Assert.Equal(ChainDisagreement.Unknown, comparison.Disagreement);
        Assert.DoesNotContain("sign", comparison.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void ACauchyDistributionHasNoExpectedValue()
    {
        var model = new Model();
        model.Observe("y", new StudentT(1, model.Parameter("mu", new Normal(0, 10)), 1), [0.1, 0.4]);

        Assert.Null(Compare(model, Sample(model, [0], [1])).ExpectedRHat);
    }

    [Fact]
    public void CancellationAndTheWrongDrawsStopTheCall()
    {
        var model = TwoPeaks(1);
        var fit = Sample(model, [0], [0]);
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() => model.CompareChains(fit, source.Token));
        Assert.Throws<OperationCanceledException>(() => model.Compile().CompareChains(fit, source.Token));
        Assert.Throws<ArgumentNullException>("source", () => model.CompareChains(null!, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>("source", () => TwoPeaks(1).CompareChains(fit, TestContext.Current.CancellationToken));

        using var file = new MemoryStream();
        fit.Save(file);
        file.Position = 0;
        var error = Assert.Throws<InvalidOperationException>(() =>
            model.CompareChains(ParameterDraws.Load<Posterior>(file), TestContext.Current.CancellationToken));
        Assert.StartsWith("TrainingDataRequired. ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTextGivesTheMeasuresAndTheirLimits()
    {
        var quantity = Sample(TwoPeaks(1), [0], [0]).Quantities[0];
        var comparison = new ChainComparison(1.7341, quantity, quantity, true, [-3.5, -5.25], 0.8, [-1, -2], [new("y", 1.6204, 0, 1.7, 0)]);

        Assert.Equal("""
            Each chain settled, but the regions explain the observed rows differently.

            The largest R-hat is 1.734 (limit 1.1), for mu. The mean log density differs by 1.75 between chains (limit 10). The largest R-hat for the log likelihood of a row is 1.620 (limit 1.05). The largest for the expected value of a row is 1.700 (limit 1.05).

            Report each answer, or add what the model leaves out. These measures do not show how probable each region is. In a model with many parameters, one region can still be far less probable than another. The number of chains in a region does not measure its probability.

            """.ReplaceLineEndings("\n"), comparison.ToString());
        var german = TextContentWriter.Render(comparison, new() { FormatProvider = CultureInfo.GetCultureInfo("de-DE") });
        Assert.Contains("1,734", german, StringComparison.Ordinal);
        Assert.Contains("(limit 1,05)", german, StringComparison.Ordinal);
    }

    private static Model Product(out Expr a, out Expr b)
    {
        var model = new Model();
        a = model.Parameter("a", new Normal(0, 2));
        b = model.Parameter("b", new Normal(0, 2));
        model.Observe("y", new Normal(a * b, 1), s_products);
        return model;
    }

    // One observation, and a prior with a peak on each side of 0.
    private static Model TwoPeaks(double y)
    {
        var model = new Model();
        model.Observe("y", new Normal(model.Parameter("mu", Peaks(0.5)), 2), [y]);
        return model;
    }

    // An equal mixture of two normal distributions, centered at -4 and 4.
    private static CustomDistribution Peaks(double deviation)
    {
        var scale = -0.5 / (deviation * deviation);
        return new("Two peaks", DistributionSupport.Real, [],
            (x, _) => LogAddExp(scale * (x + 4) * (x + 4), scale * (x - 4) * (x - 4)));
    }

    // Each start is one chain.
    private static Posterior Sample(Model model, params double[][] starts) =>
        NutsSampler.Sample(model.Compile(), new NutsOptions(1546) { Chains = starts.Length, Warmup = 300, Draws = 500 }, starts)
            .ToPosterior(TestContext.Current.CancellationToken);

    private static ChainComparison Compare(Model model, Posterior fit) => model.CompareChains(fit, TestContext.Current.CancellationToken);

    private static double RHat(double[] values, Posterior fit) =>
        ChainDiagnostics.RankNormalizedRHat(new ReadOnlyTensorSpan<double>(values, [fit.Chains, fit.Draws]));

    private static double[] Column(PointwiseLogLikelihood terms, int unit)
    {
        var values = terms.AsTensorSpan();
        var column = new double[terms.Source.Chains * terms.Source.Draws];
        for (var i = 0; i < column.Length; i++)
        {
            column[i] = values[i / terms.Source.Draws, i % terms.Source.Draws, unit];
        }

        return column;
    }
}
