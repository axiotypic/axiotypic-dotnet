// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed class RankDiagnosticsTests
{
    // ReferenceValues/chain_diagnostics.R uses rhat, ess_bulk and ess_tail from R's posterior package.
    [Fact]
    public void TiesAndOddChainsMatchPosterior()
    {
        var chains = Enumerable.Range(0, 4).Select(j => Enumerable.Range(0, 65)
            .Select(i => (double)((i / 4 + 2 * j) % 13 + (3 * i + j) % 4)).ToArray()).ToArray();
        var values = Enumerable.Repeat(double.NaN, 4 * 65 * 2).ToArray();
        for (var c = 0; c < chains.Length; c++)
        {
            for (var d = 0; d < 65; d++)
            {
                values[2 * (4 * d + c)] = chains[c][d];
            }
        }

        var view = new ReadOnlyTensorSpan<double>(values, [4, 65], [2, 8]);
        var result = ChainDiagnostics.EvaluateRanks(view);
        AssertMatchesPosterior("ties", result);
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
        var chains = Enumerable.Range(1, 4).Select(j => Enumerable.Range(0, 80)
            .Select(i => (2.0 * (i % 2) - 1) * (1 + (i / 2 + j) % 9) * j * j).ToArray()).ToArray();
        var result = ChainDiagnostics.EvaluateRanks(chains);
        Assert.True(ChainDiagnostics.SplitRHat(chains) < 1);
        AssertMatchesPosterior("scales", result);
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

    private static void AssertMatchesPosterior(string name, RankDiagnostics result)
    {
        var reference = ReferenceFile.Find(ReferenceFile.Load("chain_diagnostics.json").GetProperty("cases"), name);
        Assert.Equal(reference.GetProperty("rHat").GetDouble(), result.RankNormalizedRHat, 5e-13);
        Assert.Equal(reference.GetProperty("bulkEffectiveSampleSize").GetDouble(), result.BulkEffectiveSampleSize, 5e-11);
        Assert.Equal(reference.GetProperty("tailEffectiveSampleSize").GetDouble(), result.TailEffectiveSampleSize, 5e-11);
    }

    private static void AssertUndefined(RankDiagnostics result)
    {
        Assert.True(double.IsNaN(result.RankNormalizedRHat));
        Assert.True(double.IsNaN(result.BulkEffectiveSampleSize));
        Assert.True(double.IsNaN(result.TailEffectiveSampleSize));
    }
}
