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
        Assert.Equal(0, comparison.LogProbabilities.Max());
        Assert.True(comparison.LogProbabilities[3] < -20);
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
        Assert.All(comparison.LogProbabilities, value => Assert.InRange(value, ChainComparison.MinLogProbability, 0));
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

        Assert.True(fit.CheckSampling(null, TestContext.Current.CancellationToken).Passed);
        Assert.Equal(ChainDisagreement.None, comparison.Disagreement);
        Assert.Null(comparison.SeparatedQuantity);
        Assert.Empty(comparison.LogProbabilities);
        Assert.True(comparison.ChainsSettled);
        Assert.Contains("missed another answer", comparison.Advice, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, ChainDisagreement.Unknown)]
    [InlineData(-30, ChainDisagreement.Stuck)]
    public void WithoutRowsOnlyTheProbabilityOfARegionGivesAReason(double height, ChainDisagreement expected)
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
        Assert.Equal(height, comparison.LogProbabilities.Min(), 0.5);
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
    [InlineData(1.1, -50, 1.5, true, true, ChainDisagreement.None)]
    [InlineData(1.6, -9.2, 1.049, true, true, ChainDisagreement.RowsAgree)]
    [InlineData(1.6, -9.2, 1.049, true, false, ChainDisagreement.RowsAgree)]
    [InlineData(1.6, -9.3, 1.049, true, true, ChainDisagreement.Stuck)]
    [InlineData(1.6, 0, 1.049, false, true, ChainDisagreement.Unknown)]
    [InlineData(1.6, -9.2, 1.05, true, true, ChainDisagreement.RowsDiffer)]
    [InlineData(1.6, -9.2, 1.05, true, false, ChainDisagreement.Unknown)]
    [InlineData(1.6, -9.3, 1.05, true, false, ChainDisagreement.Stuck)]
    [InlineData(1.6, -50, 1.5, false, true, ChainDisagreement.Unknown)]
    [InlineData(double.PositiveInfinity, -50, double.PositiveInfinity, true, false, ChainDisagreement.Stuck)]
    [InlineData(double.NaN, -50, 1.5, true, true, ChainDisagreement.Unknown)]
    public void TheMeasuresDecideTheName(double rHat, double lowest, double rowRHat, bool separate, bool settled, ChainDisagreement expected)
    {
        var quantity = Sample(TwoPeaks(1), [0], [0]).Quantities[0];
        var comparison = new ChainComparison(rHat, quantity, separate ? quantity : null, settled, [0, 1, 2], [0, lowest, lowest / 2],
            [0, 1, 2], [new("y", rowRHat, 0, 1, 0)]);

        Assert.Equal(expected, comparison.Disagreement);
    }

    [Fact]
    public void AChainThatHasNotSettledHasNoProbability()
    {
        var quantity = Sample(TwoPeaks(1), [0], [0]).Quantities[0];
        var comparison = new ChainComparison(1.6, quantity, quantity, true, [0, 1, 2, 3], [0, double.NaN, -20, -1], [0, 1, 2, 3],
            [new("y", 1.5, 0, 1, 0)]);

        Assert.Equal(ChainDisagreement.Stuck, comparison.Disagreement);
        Assert.Contains("a region is -20.0", comparison.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, ChainDisagreement.Stuck)]
    [InlineData(2, ChainDisagreement.Unknown)]
    public void OneChainInFourCanMoveWithoutHidingTheOthers(int movers, ChainDisagreement expected)
    {
        // The region at -200 has odds of about exp(-30) against the one at 200. The third is very far away, and a chain that starts
        // near 2000 climbs towards it in small steps during the whole run.
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 100_000));
        var far = (x - 30_000) / 300;
        model.AddLogDensity(LogAddExp(LogAddExp(-0.5 * (x - 200) * (x - 200), -30 - 0.5 * (x + 200) * (x + 200)), -60 - 0.5 * far * far));
        var options = new NutsOptions(1546) { Warmup = 1, Draws = 2000, AdaptMass = false, MaxDepth = 4, InitialStepSize = 0.2 };
        double[][] starts = [[200], [-200], movers > 1 ? [2500] : [200], [2000]];
        var fit = NutsSampler.Sample(model.Compile(), options, starts, TestContext.Current.CancellationToken)
            .ToPosterior(TestContext.Current.CancellationToken);
        var comparison = Compare(model, fit);

        Assert.Equal(expected, comparison.Disagreement);
        Assert.Equal(movers == 1 ? [false, false, false, true] : [], comparison.LogProbabilities.Select(double.IsNaN));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-6)]
    public void TheProbabilityOfARegionCountsItsWidthAsWellAsItsHeight(double height)
    {
        // Two normal regions in units that differ by a factor of a thousand. Within each region x and y have a correlation of
        // 0.9, and the region on the left is 50 times narrower in both directions. So its log probability is height - 2 ln 50.
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1000));
        var y = model.Parameter("y", new Normal(0, 1e6));
        model.AddLogDensity(LogAddExp(Region(20, 1), height + Region(-20, 0.02)));
        var comparison = Compare(model, Sample(model, [20, 0], [20, 0], [-20, 0], [-20, 0]));

        var expected = height - 2 * Math.Log(50);
        Assert.Equal(Math.Min(expected, -expected), comparison.LogProbabilities.Min(), 0.7);
        Assert.Equal(height, comparison.LogDensities[2] - comparison.LogDensities[0], 0.7);

        Expr Region(double center, double width)
        {
            var across = (x - center) / width;
            var along = y / (1e3 * width);
            return -(across * across - 1.8 * across * along + along * along) / (2 * (1 - 0.81));
        }
    }

    [Fact]
    public void TooFewDrawsForTheNumberOfParametersGiveNoProbabilityAndNoReason()
    {
        var model = new Model();
        model.Observe("y", new Normal(model.Parameter("mu", Peaks(0.5)), 2), [0.0]);
        model.Parameter("others", new Normal(0, 1), new Dimension("other", 250));
        var none = new double[250];
        var comparison = Compare(model, Sample(model, [4, .. none], [4, .. none], [-4, .. none], [-4, .. none]));

        Assert.NotNull(comparison.SeparatedQuantity);
        Assert.Empty(comparison.LogProbabilities);
        Assert.Equal(ChainDisagreement.Unknown, comparison.Disagreement);
        Assert.Contains("at least twice as many draws", comparison.Advice, StringComparison.Ordinal);
        Assert.DoesNotContain("probability of a region", comparison.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AConstantCoordinateGivesNoRegionProbabilityEvenWhenItsMeanRoundsAway()
    {
        // The sampler moves between draws of mu, but a step of order one cannot change the other coordinate.
        // Adding 500 copies of 1e30 and dividing by 500 gives a different number in double precision.
        var model = TwoPeaks(0);
        model.Parameter("fixed", new Normal(1e30, 1));
        var fit = Sample(model, [4, 1e30], [4, 1e30], [-4, 1e30], [-4, 1e30]);
        Assert.Single(fit["fixed"].Draws().Distinct());

        var comparison = Compare(model, fit);
        Assert.NotNull(comparison.SeparatedQuantity);
        Assert.Empty(comparison.LogProbabilities);
        Assert.Equal(ChainDisagreement.Unknown, comparison.Disagreement);
        Assert.DoesNotContain("too few draws", comparison.Advice, StringComparison.Ordinal);
    }

    [Fact]
    public void ChainsThatMoveSlowlyThroughOneRegionGetNoReason()
    {
        // Only the sum matters, so the model has one long ridge. These settings move along it too slowly for the chains to meet.
        var model = new Model();
        var a = model.Parameter("a", new Normal(0, 1000));
        var b = model.Parameter("b", new Normal(0, 1000));
        model.Observe("y", new Normal(a + b, 1), [0.3, -0.4, 0.1]);
        var options = new NutsOptions(1546) { Warmup = 300, Draws = 500, AdaptMass = false, MaxDepth = 4, InitialStepSize = 0.1 };
        var fit = NutsSampler.Sample(model.Compile(), options, [[900, -900], [300, -300], [-300, 300], [-900, 900]],
            TestContext.Current.CancellationToken).ToPosterior(TestContext.Current.CancellationToken);
        var comparison = Compare(model, fit);

        // Every draw of the first chain is above every draw of the last, and the chains agree about the rows.
        var draws = fit["a"].Draws().Chunk(fit.Draws).ToArray();
        Assert.True(draws[0].Min() > draws[3].Max());
        Assert.True(comparison.RowRHat < ChainComparison.MaxRowRHat);
        Assert.Null(comparison.SeparatedQuantity);
        Assert.Equal(ChainDisagreement.Unknown, comparison.Disagreement);
        Assert.Contains("move slowly", comparison.Advice, StringComparison.Ordinal);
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
    public void SmallDifferencesThatAddUpAcrossRowsMakeARegionImprobable()
    {
        // Each row barely favors the upper peak. Together the 200 rows favor it by odds of about exp(64).
        const int rows = 200;
        var model = new Model();
        var x = model.Parameter("x", Peaks(0.125));
        var effects = model.Parameter("b", new Normal(0, 1), new Dimension("row", rows));
        model.Observe("y", new Normal(0.04 * x + effects, 1), [.. Enumerable.Repeat(2.0, rows)]);
        var none = new double[rows];
        var comparison = Compare(model, Sample(model, [4, .. none], [4, .. none], [-4, .. none], [-4, .. none]));

        // The effects integrate out exactly, so each row is normal with a variance of 2.
        var odds = rows * (Math.Pow(2 + 0.16, 2) - Math.Pow(2 - 0.16, 2)) / 4;
        Assert.True(comparison.RowRHat < ChainComparison.MaxRowRHat);
        Assert.InRange(comparison.LogProbabilities.Min(), -odds - 10, -odds + 10);
        Assert.Equal(ChainDisagreement.Stuck, comparison.Disagreement);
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
        var comparison = new ChainComparison(1.7341, quantity, quantity, true, [-3.5, -5.25], [0, -2.3], [-1, -2], [new("y", 1.6204, 0, 1.7, 0)]);

        Assert.Equal("""
            The chains stayed apart, and their regions explain the observed rows differently.

            The largest R-hat is 1.734 (limit 1.1), for mu. The lowest log probability of a region is -2.3, relative to the most probable (limit -9.2). The largest R-hat for the log likelihood of a row is 1.620 (limit 1.05). The largest for the expected value of a row is 1.700 (limit 1.05).

            Report each answer, or add what the model leaves out. LogProbabilities gives a rough estimate of how probable each region is. The number of chains in a region does not measure its probability.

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
