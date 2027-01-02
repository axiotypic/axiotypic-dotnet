// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ChainDiagnosticsTests
{
    private static double[][] Example() => ChainCase.Load("split").ReadChains();

    public static TheoryData<string> RecordedCases => ChainCase.Names;

    // For the original scale, ReferenceValues/chain_diagnostics.R uses var on each half and acf(type = "covariance") at
    // every lag. The final pair of "split" exceeds the previous one, so Geyer's monotone rule binds.
    // "splitAndCentered" truncates at its second pair.
    [Theory]
    [MemberData(nameof(RecordedCases))]
    public void EveryRecordedCaseMatchesR(string name)
    {
        var reference = ChainCase.Load(name);
        var chains = reference.ReadChains();
        reference.AssertMatches(chains);
        if (reference.HasCenteredHalves)
        {
            var half = chains[0].Length / 2;
            Assert.All(chains, chain => Assert.Equal((0.0, 0.0), (chain[..half].Sum(), chain[^half..].Sum())));
        }
    }

    // The file lists the cases above, so they cannot show that it has lost one. No other test names this case.
    [Fact]
    public void TheFileKeepsTheCaseWithCenteredHalves()
    {
        Assert.True(ChainCase.Load("splitAndCentered").HasCenteredHalves);
    }

    [Fact]
    public void StridedOddChainsKeepBothEndsAndValidateTheMiddle()
    {
        var data = new double[17 * 4];
        var view = new TensorSpan<double>(data, [2, 17], [1, 4]);
        var chains = Example();
        for (var c = 0; c < 2; c++)
        {
            for (var i = 0; i < 16; i++)
            {
                view[c, i < 8 ? i : i + 1] = chains[c][i];
            }

            view[c, 8] = double.MaxValue;
        }

        Assert.Equal(ChainDiagnostics.SplitRHat(chains), ChainDiagnostics.SplitRHat(view), 12);
        Assert.Equal(ChainDiagnostics.EffectiveSampleSize(chains), ChainDiagnostics.EffectiveSampleSize(view), 12);
        view[1, 8] = double.NaN;
        Assert.True(double.IsNaN(ChainDiagnostics.SplitRHat(view)));
        Assert.True(double.IsNaN(ChainDiagnostics.EffectiveSampleSize(view)));
    }

    [Theory]
    [InlineData(900)]
    [InlineData(-900)]
    public void DiagnosticsAreInvariantToScalingAndTranslation(int exponent)
    {
        var scaled = Example().Select(row => row.Select(x => Math.ScaleB(1024 + x, exponent)).ToArray()).ToArray();
        ChainCase.Load("split").AssertMatches(scaled);
    }

    [Theory]
    [InlineData(-515)]
    [InlineData(-690)]
    public void ASmallWithinChainSpreadStillGivesAFiniteRHat(int exponent)
    {
        // The two halves give W = x²/4 and total variance (1 − x/2)²/2 + x²/8, which rounds to 1/2.
        // At the first scale their ratio overflows. At the second even W rounds to zero.
        var x = Math.ScaleB(1, exponent);
        double[][] chains = [[0, x, 1, 1]];
        Assert.Equal(Math.Sqrt(2), x * ChainDiagnostics.SplitRHat(chains), 13);
    }

    [Fact]
    public void ConstantShortAndInvalidChainsHaveExplicitOutcomes()
    {
        double[][] constant = [[3, 3, 3, 3], [3, 3, 3, 3]];
        Assert.True(double.IsNaN(ChainDiagnostics.SplitRHat(constant)));
        Assert.True(double.IsNaN(ChainDiagnostics.EffectiveSampleSize(constant)));
        double[][] stuck = [[1, 1, 1, 1], [2, 2, 2, 2]];
        Assert.True(double.IsPositiveInfinity(ChainDiagnostics.SplitRHat(stuck)));
        double[][] tooShort = [[1, 2, 3]];
        Assert.True(double.IsNaN(ChainDiagnostics.EffectiveSampleSize(tooShort)));
        double[][] uneven = [[1, 2], [1, 2, 3]];
        Assert.Throws<ArgumentException>(() => ChainDiagnostics.SplitRHat(uneven));
        Assert.Throws<ArgumentException>(() => ChainDiagnostics.SplitRHat(new ReadOnlyTensorSpan<double>(new double[8], [8])));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChainDiagnostics.SplitRHat(Array.Empty<double[]>()));
    }

    [Fact]
    public void UnequalWeightsUseTheRatioEstimatorVariance()
    {
        // Owen, section 9.2, gives Σp(x−μ)² / Σp²(x−μ)² for independent draws. The serial factor is the split
        // ESS of p(x−μ) over 32. Evaluated separately to 40 digits. The Kish size 1/Σp² would give 4.5437.
        var weights = Enumerable.Range(0, 2).Select(c => Enumerable.Range(0, 16)
            .Select(i => (double)((5 * i + 3 * c) % 7)).ToArray()).ToArray();
        Assert.Equal(4.57644106646764903, ChainDiagnostics.EffectiveSampleSize(Example(), weights), 11);
    }

    [Fact]
    public void EqualWeightsLeaveTheMiddleOfAnOddChainOutOfTheSplitEstimate()
    {
        // The retained halves are the same as in the R reference. Centering on the full chain first would
        // round all retained residuals to the same number.
        var chains = Example().Select(row => row[..8].Append(double.MaxValue).Concat(row[8..]).ToArray()).ToArray();
        var weights = chains.Select(row => Enumerable.Repeat(0.25, row.Length).ToArray()).ToArray();
        ChainCase.Load("split").AssertMatches("effectiveSampleSize", ChainDiagnostics.EffectiveSampleSize(chains, weights));
    }

    [Fact]
    public void WeightedEstimatesRespectScaleAndIgnoreZeroMass()
    {
        var x = Example();
        var weights = x.Select(c => c.Select(_ => double.MaxValue).ToArray()).ToArray();
        Assert.Equal(ChainDiagnostics.EffectiveSampleSize(x), ChainDiagnostics.EffectiveSampleSize(x, weights), 11);
        var data = x.SelectMany(c => c).ToArray();
        var matrix = new ReadOnlyTensorSpan<double>(data, [2, 16]);
        var cells = new double[64];
        var w = new TensorSpan<double>(cells, [2, 16], [32, 2]);
        Assert.True(double.IsNaN(ChainDiagnostics.EffectiveSampleSize(matrix, w)));
        w[0, 0] = 1;
        Assert.Equal(1, ChainDiagnostics.EffectiveSampleSize(matrix, w));
        w[1, 4] = 2;
        w[0, 7] = 3;
        var size = ChainDiagnostics.EffectiveSampleSize(matrix, w);
        Assert.True(double.IsFinite(size) && size > 0);
        data[1] = double.NaN;
        Assert.Equal(size, ChainDiagnostics.EffectiveSampleSize(matrix, w));
        var scaled = cells.Select(value => value * 1e200).ToArray();
        Assert.Equal(size, ChainDiagnostics.EffectiveSampleSize(matrix,
            new ReadOnlyTensorSpan<double>(scaled, [2, 16], [32, 2])), 12);
        weights[0][0] = -1;
        Assert.Throws<ArgumentOutOfRangeException>(() => ChainDiagnostics.EffectiveSampleSize(x, weights));
        Assert.Throws<ArgumentException>(() => ChainDiagnostics.EffectiveSampleSize(x, weights[..1]));
    }

    private static readonly Dictionary<string, Func<IReadOnlyList<double[]>, object>> s_listDiagnostics = new()
    {
        ["SplitRHat"] = chains => ChainDiagnostics.SplitRHat(chains),
        ["EffectiveSampleSize"] = chains => ChainDiagnostics.EffectiveSampleSize(chains),
        ["EffectiveSampleSize with weights"] = chains => ChainDiagnostics.EffectiveSampleSize(chains, Example()),
        ["EvaluateRanks"] = chains => ChainDiagnostics.EvaluateRanks(chains),
        ["RankNormalizedRHat"] = chains => ChainDiagnostics.RankNormalizedRHat(chains),
        ["BulkEffectiveSampleSize"] = chains => ChainDiagnostics.BulkEffectiveSampleSize(chains),
        ["TailEffectiveSampleSize"] = chains => ChainDiagnostics.TailEffectiveSampleSize(chains),
    };

    public static TheoryData<string> ListDiagnostics => [.. s_listDiagnostics.Keys];

    [Theory]
    [MemberData(nameof(ListDiagnostics))]
    public void AnErrorInAListOfChainsNamesTheChains(string name)
    {
        var diagnostic = s_listDiagnostics[name];
        AssertNamesTheList("chains", chains => diagnostic(chains));
    }

    [Fact]
    public void AnErrorInAListOfWeightsNamesTheWeights()
    {
        AssertNamesTheList("weights", weights => ChainDiagnostics.EffectiveSampleSize(Example(), weights));
        Assert.Throws<ArgumentException>("weights", () => ChainDiagnostics.EffectiveSampleSize(Example(), Example()[..1]));

        // With both lists empty, the first one is at fault.
        Assert.Throws<ArgumentOutOfRangeException>("chains", () => ChainDiagnostics.EffectiveSampleSize([], []));
    }

    // Assert.Throws checks the exact type, so an empty list must keep the more specific exception.
    private static void AssertNamesTheList(string name, Func<IReadOnlyList<double[]>, object> diagnostic)
    {
        Assert.Throws<ArgumentNullException>(name, () => diagnostic(null!));
        Assert.Throws<ArgumentOutOfRangeException>(name, () => diagnostic([]));
        Assert.Throws<ArgumentException>(name, () => diagnostic([null!, [1, 2]]));
        Assert.Throws<ArgumentException>(name, () => diagnostic([[1, 2], null!]));
        Assert.Throws<ArgumentException>(name, () => diagnostic([[1, 2], [1, 2, 3]]));
    }

    [Fact]
    public void UnequalRowsAreRejectedBeforeTheirSizeIsMultiplied()
    {
        // The number of rows times the length of the first one does not fit in an int, but there are few values.
        var rows = Enumerable.Repeat<double[]>([], 32_768).ToArray();
        rows[0] = new double[65_536];
        Assert.Throws<ArgumentException>("chains", () => ChainDiagnostics.SplitRHat(rows));
        Assert.Throws<ArgumentException>("weights", () => ChainDiagnostics.EffectiveSampleSize(Example(), rows));
        rows[1] = null!;
        Assert.Throws<ArgumentException>("chains", () => ChainDiagnostics.SplitRHat(rows));

        // One array in every row makes a list of equal rows that is truly too large. Without a check, 2^32 wraps to zero.
        var equal = Enumerable.Repeat(rows[0], 65_536).ToArray();
        Assert.Throws<OverflowException>(() => ChainDiagnostics.SplitRHat(equal));
    }

    [Fact]
    public void TooManyValuesAreRejectedEvenWhenEachChainIsShort()
    {
        Assert.SkipUnless(Environment.Is64BitProcess, "The total number of draws must fit in a native integer.");
        // The zero stride repeats one two-draw chain, so only the total exceeds the limit.
        double[] values = [1, 2];
        ReadOnlyTensorSpan<double> Chains() => new(values, [1 << 30, 2], [0, 1]);
        Assert.Throws<OverflowException>(() => ChainDiagnostics.SplitRHat(Chains()));
        Assert.Throws<OverflowException>(() => ChainDiagnostics.EffectiveSampleSize(Chains()));
        Assert.Throws<OverflowException>(() => ChainDiagnostics.EvaluateRanks(Chains()));
    }

    [Fact]
    public void AnErrorMessageSuitsBothChainsAndWeights()
    {
        IReadOnlyList<double[]>[] invalid = [[], [null!, [1, 2]], [[1, 2], null!], [[1, 2], [1, 2, 3]]];
        string[] messages = ["Supply values for at least one chain.", "The values of a chain cannot be null.",
            "The values of a chain cannot be null.", "Supply the same number of values for each chain."];
        for (var i = 0; i < invalid.Length; i++)
        {
            var rows = invalid[i];
            var chains = Assert.ThrowsAny<ArgumentException>(() => ChainDiagnostics.SplitRHat(rows));
            var weights = Assert.ThrowsAny<ArgumentException>(() => ChainDiagnostics.EffectiveSampleSize(Example(), rows));
            Assert.StartsWith(messages[i], chains.Message, StringComparison.Ordinal);
            Assert.StartsWith(messages[i], weights.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public void AnInvalidWeightNamesTheWeights(double weight)
    {
        var weights = Example();
        weights[1][2] = weight;
        Assert.Throws<ArgumentOutOfRangeException>("weights", () => ChainDiagnostics.EffectiveSampleSize(Example(), weights));
    }

    [Fact]
    public void AnErrorInATensorOfChainsNamesTheChains()
    {
        Check([], [0, 4]);
        Check(new double[8], [8]);

        static void Check(double[] values, nint[] lengths)
        {
            Assert.Throws<ArgumentException>("chains", () => ChainDiagnostics.SplitRHat(Tensor()));
            Assert.Throws<ArgumentException>("chains", () => ChainDiagnostics.EffectiveSampleSize(Tensor()));
            Assert.Throws<ArgumentException>("chains", () => ChainDiagnostics.EffectiveSampleSize(Tensor(), Tensor()));
            Assert.Throws<ArgumentException>("chains", () => ChainDiagnostics.Evaluate(Tensor()));
            Assert.Throws<ArgumentException>("chains", () => ChainDiagnostics.EvaluateRanks(Tensor()));
            Assert.Throws<ArgumentException>("chains", () => ChainDiagnostics.RankNormalizedRHat(Tensor()));
            Assert.Throws<ArgumentException>("chains", () => ChainDiagnostics.BulkEffectiveSampleSize(Tensor()));
            Assert.Throws<ArgumentException>("chains", () => ChainDiagnostics.TailEffectiveSampleSize(Tensor()));

            ReadOnlyTensorSpan<double> Tensor() => new(values, lengths);
        }
    }
}
