// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class RankDiagnosticsTests
{
    // ReferenceValues/chain_diagnostics.R uses rhat, ess_bulk and ess_tail from R's posterior package.
    [Fact]
    public void TiesAndOddChainsMatchPosterior()
    {
        var reference = ChainCase.Load("ties");
        var chains = reference.ReadChains();
        var values = Enumerable.Repeat(double.NaN, 4 * 65 * 2).ToArray();
        for (var c = 0; c < chains.Length; c++)
        {
            for (var d = 0; d < 65; d++)
            {
                values[2 * (4 * d + c)] = chains[c][d];
            }
        }

        var view = new ReadOnlyTensorSpan<double>(values, [4, 65], [2, 8]);
        Assert.Equal(ChainDiagnostics.SplitRHat(view), ChainDiagnostics.ClassicSplitRHat(chains: view));
        Assert.Equal(ChainDiagnostics.EffectiveSampleSize(view), ChainDiagnostics.MeanEffectiveSampleSize(chains: view));
        var weights = chains.Select(chain => chain.Select(value => value + 1).ToArray()).ToArray();
        var weightView = new ReadOnlyTensorSpan<double>(weights.SelectMany(chain => chain).ToArray(), [4, 65]);
        var weighted = ChainDiagnostics.EffectiveSampleSize(chains, weights);
        Assert.Equal(weighted, ChainDiagnostics.MeanEffectiveSampleSize(chains: chains, weights: weights));
        Assert.Equal(weighted, ChainDiagnostics.MeanEffectiveSampleSize(chains: view, weights: weightView));
        var result = ChainDiagnostics.EvaluateRanks(view);
        reference.AssertMatches(result);
        Assert.Equal(ChainDiagnostics.EvaluateRanks(chains), result);
        Assert.Equal(result.RankNormalizedRHat, ChainDiagnostics.RankNormalizedRHat(chains));
        Assert.Equal(result.BulkEffectiveSampleSize, ChainDiagnostics.BulkEffectiveSampleSize(chains));
        Assert.Equal(result.TailEffectiveSampleSize, ChainDiagnostics.TailEffectiveSampleSize(chains));

        chains[0][32] = double.PositiveInfinity;
        AssertUndefined(ChainDiagnostics.EvaluateRanks(chains));
    }

    [Fact]
    public void FoldingDetectsDifferentScalesAndBulkCanExceedDrawCount()
    {
        var reference = ChainCase.Load("scales");
        var chains = reference.ReadChains();
        var result = ChainDiagnostics.EvaluateRanks(chains);
        // Each half has 40 draws in opposite pairs. All means are zero, so classic split R-hat is
        // sqrt(39/40), about 0.99. Ranking distances from the median exposes the unequal spreads (about 1.87).
        Assert.Equal(Math.Sqrt(39.0 / 40), ChainDiagnostics.SplitRHat(chains), 12);
        Assert.Equal(Math.Sqrt(39.0 / 40), ChainDiagnostics.ClassicSplitRHat(chains: chains), 12);
        reference.AssertMatches(result);
        var variable = new VariableDraws(4, 80, "x", 1, null, null, derived: false);
        for (var chain = 0; chain < chains.Length; chain++)
        {
            for (var draw = 0; draw < chains[chain].Length; draw++)
            {
                variable.Store(chain, draw, [chains[chain][draw]], ParameterTransform.Identity);
            }
        }

        var table = variable.Summaries(TestContext.Current.CancellationToken);
        var row = Assert.Single(table);
        Assert.Equal(Math.Sqrt(39.0 / 40), row.ClassicSplitRHat, 12);
        Assert.Equal(result.RankNormalizedRHat, row.RankNormalizedRHat);
        Assert.Equal(ChainDiagnostics.MeanEffectiveSampleSize(chains), row.MeanEffectiveSampleSize);
        Assert.Equal(row.ClassicSplitRHat, row.RHat);
        Assert.Equal(row.MeanEffectiveSampleSize, row.EffectiveSampleSize);
        var frame = table.ToDataFrame();
        Assert.Equal(row.ClassicSplitRHat, ((Series<double>)frame["rHat"]!)[0]);
        Assert.Equal(row.RankNormalizedRHat, ((Series<double>)frame["rankNormalizedRHat"]!)[0]);
        Assert.Equal(row.MeanEffectiveSampleSize, ((Series<double>)frame["effectiveSampleSize"]!)[0]);
        Assert.Contains("1.871", table.ToString(), StringComparison.Ordinal);
        foreach (var exponent in new[] { -1060, 1016 })
        {
            var scaled = chains.Select(c => c.Select(v => Math.ScaleB(v, exponent)).ToArray()).ToArray();
            Assert.Equal(result, ChainDiagnostics.EvaluateRanks(scaled));
        }
    }

    // The chains sit six apart, so the autocorrelations stay positive through every lag of the 250-draw halves.
    // The references sum each lag directly to 40 digits. Bulk and tail then follow R posterior.
    [Fact]
    public void SeparatedChainsUseTheAutocovariancesAtEveryLag()
    {
        var chains = Enumerable.Range(0, 4).Select(j => Enumerable.Range(0, 500)
            .Select(i => (double)((i / 4 + 2 * j) % 13 + (3 * i + j) % 4 + 6 * j)).ToArray()).ToArray();
        Assert.Equal(5.79589287383857008, ChainDiagnostics.EffectiveSampleSize(chains), 10);
        Assert.Equal(5.79589287383857008, ChainDiagnostics.MeanEffectiveSampleSize(chains), 10);
        Assert.Equal(6.19749908448186663, ChainDiagnostics.BulkEffectiveSampleSize(chains), 10);
        Assert.Equal(213.083111776564462, ChainDiagnostics.TailEffectiveSampleSize(chains), 10);
    }

    [Theory]
    [InlineData(0, double.Epsilon)]
    [InlineData(1e16, 2)]
    public void FoldingPreservesTiesWhenTheMedianIsNotRepresentable(double origin, double unit)
    {
        // The inner pair and the outer pair each have identical folded scores.
        var outer = new[] { origin, origin + 3 * unit };
        var inner = new[] { origin + unit, origin + 2 * unit };
        double[][] chains =
        [
            Enumerable.Range(0, 8).Select(i => inner[i % 2]).ToArray(),
            Enumerable.Range(0, 8).Select(i => outer[i % 2]).ToArray(),
        ];
        Assert.True(double.IsPositiveInfinity(ChainDiagnostics.RankNormalizedRHat(chains)));
    }

    [Fact]
    public void AConstantFoldCannotMaskDisagreementBetweenChains()
    {
        double[][] stuck = [[1, 1, 1, 1], [2, 2, 2, 2]];
        Assert.True(double.IsPositiveInfinity(ChainDiagnostics.RankNormalizedRHat(stuck)));

        var rare = Enumerable.Range(0, 200).Select(i => i % 10 == 0 ? 1.0 : 0.0).ToArray();
        double[][] binary = [rare, rare.Select(x => 1 - x).ToArray()];
        var ranked = ChainDiagnostics.EvaluateRanks(binary);
        Assert.True(ranked.RankNormalizedRHat > 1.8);
        Assert.Equal(ChainDiagnostics.SplitRHat(binary), ranked.RankNormalizedRHat, 12);
    }

    // More than 95% of the draws share one value, so one of the two tail indicators is one for every draw. The other
    // indicator is the quantity itself or its complement, and both have the ESS of the quantity.
    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void ARareValueHasTheTailSizeOfItsIndicator(double rare)
    {
        double[][] chains = [.. Enumerable.Range(0, 4).Select(c =>
            Enumerable.Range(0, 200).Select(d => (d * 37 + c * 11) % 50 == 0 ? rare : 1 - rare).ToArray())];
        Assert.Equal(16, chains.Sum(chain => chain.Count(value => value == rare)));
        var result = ChainDiagnostics.EvaluateRanks(chains);
        Assert.True(double.IsFinite(result.TailEffectiveSampleSize));
        Assert.Equal(result.BulkEffectiveSampleSize, result.TailEffectiveSampleSize, result.BulkEffectiveSampleSize * 1e-10);
        Assert.Equal(result.TailEffectiveSampleSize, ChainDiagnostics.TailEffectiveSampleSize(chains));

        double[][] constant = [.. chains.Select(chain => chain.Select(_ => 1.0).ToArray())];
        Assert.True(double.IsNaN(ChainDiagnostics.TailEffectiveSampleSize(constant)));
    }

    [Fact]
    public void ShortAndDegenerateInputsAreHandledPerDiagnostic()
    {
        AssertUndefined(ChainDiagnostics.EvaluateRanks(new double[][] { [1, 2, 3] }));
        AssertUndefined(ChainDiagnostics.EvaluateRanks(new double[][] { new double[16] }));
        var shortChain = ChainDiagnostics.EvaluateRanks(new double[][] { [0, 3, 1, 4] });
        Assert.True(double.IsFinite(shortChain.RankNormalizedRHat));
        Assert.True(double.IsNaN(shortChain.BulkEffectiveSampleSize));
        Assert.True(double.IsNaN(shortChain.TailEffectiveSampleSize));
        var binary = ChainDiagnostics.EvaluateRanks(new double[][] { [0, 1, 0, 1, 0, 1] });
        double[][] shifted = [[1e16, 1e16 + 2, 1e16, 1e16 + 2, 1e16, 1e16 + 2]];
        Assert.Equal(Math.Sqrt(5.0 / 6), binary.RankNormalizedRHat, 12);
        Assert.Equal(binary, ChainDiagnostics.EvaluateRanks(shifted));
        Assert.Equal(3, binary.BulkEffectiveSampleSize);
        Assert.Equal(3, binary.TailEffectiveSampleSize);
        Assert.Throws<ArgumentException>(() => ChainDiagnostics.EvaluateRanks(new double[][] { [1], [2, 3] }));
        Assert.Throws<ArgumentException>(() => ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(new double[8], [8])));
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(2, 5)]
    [InlineData(3, 6)]
    [InlineData(4, 9)]
    [InlineData(2, 31)]
    [InlineData(4, 64)]
    public void EverySampleAndLayoutMatchesTheDefinitions(int count, int draws)
    {
        var random = new Philox(52);
        double Spread() => (random.NextDouble() - 0.4) * Math.ScaleB(1, random.NextInt32(-1000, 1000));
        Func<int, int, double>[] samples =
        [
            (_, _) => random.NextDouble() - 0.3,
            (_, _) => random.NextInt32(-4, 9),
            (_, _) => random.NextInt32(0, 2),
            (_, _) => 7.5,
            (c, _) => c,
            (_, d) => d,
            (_, d) => (d % 3 - 1) * (d % 4 == 0 ? 1.0 : -1.0),
            (_, d) => d % 2 == 0 ? -0.0 : 0.0,
            // The differences from the median of some of these are infinite.
            (_, _) => (random.NextInt32(0, 2) - 0.5) * double.MaxValue * (1 + random.NextDouble()),
            // The scale of these samples needs a subnormal factor, or two factors, or rounds small draws to zero.
            (_, _) => Math.ScaleB(random.NextDouble() + 0.5, 1023),
            (_, _) => random.NextInt32(-5, 9) * double.Epsilon,
            (_, _) => (random.NextDouble() - 0.5) * Math.ScaleB(1, -1021),
            (_, _) => (random.NextDouble() - 0.5) * Math.ScaleB(1, -1022),
            (_, _) => (random.NextDouble() - 0.5) * Math.ScaleB(1, -1023),
            (_, _) => Spread(),
            (_, d) => d == 0 ? double.MaxValue : Spread(),
            (_, d) => d == draws / 2 ? double.MaxValue : random.NextDouble(),
            (_, d) => d == draws / 2 ? double.NaN : random.NextDouble(),
            (_, d) => d == draws - 1 ? double.NegativeInfinity : random.NextDouble(),
        ];
        for (var sample = 0; sample < samples.Length; sample++)
        {
            var chains = Enumerable.Range(0, count).Select(c => Enumerable.Range(0, draws)
                .Select(d => samples[sample](c, d)).ToArray()).ToArray();
            var raw = Split(chains, rankEstimate: false);
            var ranks = Ranks(chains);
            var strided = new double[2 * count * draws];
            var view = new TensorSpan<double>(strided, [count, draws], [count == 1 ? 0 : 2, 2 * count]);
            for (var c = 0; c < count; c++)
            {
                for (var d = 0; d < draws; d++)
                {
                    view[c, d] = chains[c][d];
                }
            }

            var label = $"Sample {sample}.";
            Assert.True(raw.Equals(ChainDiagnostics.Evaluate(view)), label);
            Assert.True(raw.EffectiveSampleSize.Equals(ChainDiagnostics.EffectiveSampleSize(chains)), label);
            Assert.True(raw.RHat.Equals(ChainDiagnostics.SplitRHat(chains)), label);
            Assert.True(ranks.Equals(ChainDiagnostics.EvaluateRanks(view)), label);
            Assert.True(ranks.Equals(ChainDiagnostics.EvaluateRanks(chains)), label);
            Assert.True(ranks.RankNormalizedRHat.Equals(ChainDiagnostics.RankNormalizedRHat(chains)), label);
            Assert.True(ranks.BulkEffectiveSampleSize.Equals(ChainDiagnostics.BulkEffectiveSampleSize(chains)), label);
        }
    }

    [Fact]
    public void ARepeatedChainOrDrawNeedsNoStorageOfItsOwn()
    {
        double[] chain = [0, 3, 1, 4, 1, 5, 9, 2, 6];
        var repeated = new ReadOnlyTensorSpan<double>(chain, [3, 9], [0, 1]);
        double[][] copies = [chain, chain, chain];
        Assert.Equal(ChainDiagnostics.Evaluate(new ReadOnlyTensorSpan<double>([.. chain, .. chain, .. chain], [3, 9])),
            ChainDiagnostics.Evaluate(repeated));
        Assert.Equal(ChainDiagnostics.EvaluateRanks(copies), ChainDiagnostics.EvaluateRanks(repeated));

        var stuck = new ReadOnlyTensorSpan<double>(chain, [3, 9], [1, 0]);
        Assert.True(double.IsPositiveInfinity(ChainDiagnostics.SplitRHat(stuck)));
        Assert.True(double.IsPositiveInfinity(ChainDiagnostics.RankNormalizedRHat(stuck)));
    }

    // The definitions of Vehtari et al., one draw at a time. A rank counts the smaller and the equal draws.
    private static RankDiagnostics Ranks(double[][] chains)
    {
        var draws = chains[0].Length;
        var ordered = chains.SelectMany(chain => chain).Order().ToArray();
        if (!ordered.All(double.IsFinite))
        {
            return RankDiagnostics.Undefined;
        }

        double[][] Map(double[][] values, Func<double, double> function) =>
            [.. values.Select(chain => chain.Select(function).ToArray())];

        double[][] Scores(double[][] values)
        {
            // An odd chain leaves out its middle draw.
            var retained = values.SelectMany(chain => chain.Where((_, d) => draws % 2 == 0 || d != draws / 2)).ToArray();
            return Map(values, value =>
            {
                var rank = retained.Count(other => other < value) + (retained.Count(other => other == value) + 1.0) / 2;
                return NormalDistribution.Standard.Quantile((Math.Max(1, rank) - 0.375) / (retained.Length + 0.25));
            });
        }

        var offset = (ordered.Length - 1) / 20;
        var (low, high) = (ordered[offset], ordered[^(1 + offset)]);
        var tail = draws < 6 ? double.NaN : double.MinNumber(
            Split(Map(chains, value => value <= low ? 1 : 0), rankEstimate: true).EffectiveSampleSize,
            Split(Map(chains, value => value >= high ? 1 : 0), rankEstimate: true).EffectiveSampleSize);

        // Distances from the nearer of the two central draws have the same order as distances from the median.
        var (lower, upper) = (ordered[(ordered.Length - 1) / 2], ordered[ordered.Length / 2]);
        double Distance(double value, double unit) => Math.Abs(value * unit - (value <= lower ? lower : upper) * unit);
        var unit = ordered.All(value => double.IsFinite(Distance(value, 1))) ? 1 : 0.5;
        var ranked = Split(Scores(chains), rankEstimate: true);
        var folded = Split(Scores(Map(chains, value => Distance(value, unit))), rankEstimate: true);
        return new RankDiagnostics(double.MaxNumber(ranked.RHat, folded.RHat), ranked.EffectiveSampleSize, tail);
    }

    // Split R-hat and the effective sample size. ChainDiagnostics uses the same sums, but not one draw at a time.
    private static (double RHat, double EffectiveSampleSize) Split(double[][] chains, bool rankEstimate)
    {
        var n = chains[0].Length / 2;
        double[][] halves = [.. chains.Select(chain => chain[..n]), .. chains.Select(chain => chain[^n..])];
        var maximum = halves.Max(half => half.Max(Math.Abs));
        if (maximum == 0 || !chains.All(chain => chain.All(double.IsFinite)))
        {
            return (double.NaN, double.NaN);
        }

        var shift = -Math.ILogB(maximum);
        var origin = Math.ScaleB(chains[0][0], shift);
        var means = new List<double>();
        var squares = 0.0;
        for (var h = 0; h < halves.Length; h++)
        {
            var first = Math.ScaleB(halves[h][0], shift);
            var shifted = halves[h].Select(value => Math.ScaleB(value, shift) - first).ToArray();
            var mean = Stats.Mean<double>(shifted);
            means.Add(first - origin + mean);
            halves[h] = [.. shifted.Select(value => value - mean)];
            squares += TensorPrimitives.Dot<double>(halves[h], halves[h]);
        }

        var within = squares / halves.Length / (n - 1);
        var variance = squares / (n * halves.Length) + Stats.Variance<double>([.. means]);
        var rHat = Math.Sqrt(variance / within);
        if (!(variance > 0) || (rankEstimate && n < 3))
        {
            return (rHat, double.NaN);
        }

        double Correlation(int lag)
        {
            var products = 0.0;
            foreach (var half in halves)
            {
                products += TensorPrimitives.Dot<double>(half.AsSpan(..^lag), half.AsSpan(lag));
            }

            return lag == 0 ? 1 : 1 - (within - products / (n * halves.Length)) / variance;
        }

        var (tau, bound) = (-1.0, double.PositiveInfinity);
        for (var lag = 0; lag < n - 1; lag += 2)
        {
            var even = Correlation(lag);
            var pair = even + Correlation(lag + 1);
            if (rankEstimate && (lag >= n - 5 || pair <= 0))
            {
                tau = lag == 0 ? 2 : tau + (pair >= 0 ? even : Math.Max(0, even));
                break;
            }

            if (pair <= 0)
            {
                tau += Math.Max(0, even);
                break;
            }

            bound = Math.Min(bound, pair);
            tau += 2 * bound;
        }

        var total = n * halves.Length;
        return (rHat, total / Math.Max(tau, 1 / Math.Log10(total)));
    }

    private static void AssertUndefined(RankDiagnostics result)
    {
        Assert.True(double.IsNaN(result.RankNormalizedRHat));
        Assert.True(double.IsNaN(result.BulkEffectiveSampleSize));
        Assert.True(double.IsNaN(result.TailEffectiveSampleSize));
    }
}
