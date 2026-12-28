// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Numerics;

public sealed class RandomSourceTests
{
    [Fact]
    public void AutomaticSeeds_CanBeRecordedAndReplayed()
    {
        var pcg = new Pcg64Dxsm();
        var philox = new Philox();
        Assert.Null(pcg.Stream);
        Assert.Null(philox.Stream);
        AssertSameStream(pcg, new Pcg64Dxsm(pcg.Seed));
        AssertSameStream(philox, new Philox(philox.Seed));
    }

    [Fact]
    public void SystemRandomAdapter_ContinuesTheCallersStream()
    {
        var original = new Random(73);
        var first = RandomSource.FromRandom(original);
        var replay = RandomSource.FromRandom(new Random(73));
        AssertSameStream(first, replay);
        // Rewrapping the same Random continues from the bytes already consumed.
        Assert.Equal(replay.NextUInt64(), RandomSource.FromRandom(original).NextUInt64());
        _ = Assert.Throws<ArgumentNullException>(() => RandomSource.FromRandom(null!));
    }

    [Fact]
    public void SystemRandomAdapter_ReadsEightBytesPerWordInLittleEndianOrder()
    {
        var rng = RandomSource.FromRandom(new CountingBytes());
        Assert.Equal(0x03020100u, rng.NextUInt32());
        Assert.Equal(0x0f0e0d0c0b0a0908UL, rng.NextUInt64());
        Assert.Equal(0x07060504u, rng.NextUInt32());
        Assert.Equal(0x1716151413121110UL, rng.NextUInt64());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChildStreams_AreRepeatableRegardlessOfScheduling(bool philox)
    {
        const int count = 32;
        var serial = Enumerable.Range(0, count).Select(Run).ToArray();
        var parallel = new ulong[count];
        _ = Parallel.For(0, count, i => parallel[count - 1 - i] = Run(count - 1 - i));
        Assert.Equal(serial, parallel);
        Assert.Distinct(serial);
        Assert.DoesNotContain(Create(philox).NextUInt64(), serial);

        ulong Run(int index) => Create(philox, (uint)index).NextUInt64();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sampling_MatchesScalarCallsAcrossChunksAndDistributions(bool philox)
    {
        ContinuousDistribution[] distributions =
        [
            NormalDistribution.Standard, new StudentTDistribution(5),
            new ChiSquaredDistribution(7), new FDistribution(3, 11),
        ];
        var scalar = Create(philox);
        var bulk = Create(philox);
        var chunks = Create(philox);
        foreach (var distribution in distributions)
        {
            var expected = distribution.Sample(29, bulk);
            var values = new double[31];
            distribution.Sample(values.AsSpan(1, 3), chunks);
            distribution.Sample(values.AsSpan(4, 26), chunks);
            Assert.Equal(0, values[0]);
            Assert.Equal(0, values[^1]);
            Assert.Equal(expected, values[1..^1]);
            foreach (var value in expected)
            {
                Assert.Equal(value, distribution.Sample(scalar));
            }
        }

        AssertSameStream(scalar, chunks);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Fill_MatchesSingleDrawsAndLeavesTheSameStream(bool philox, bool savedHalf)
    {
        foreach (var length in (int[])[0, 1, 2, 3, 7, 8, 9, 127, 128, 129, 130, 257])
        {
            Check((rng, values) => rng.Fill(values.AsSpan()), rng => rng.NextUInt64());
            Check((rng, values) => rng.Fill(values.AsSpan()), rng => rng.NextUInt32());
            Check((rng, values) => rng.Fill(values.AsSpan()), rng => rng.NextDouble());
            Check((rng, values) => rng.Fill(values.AsSpan()), rng => rng.NextSingle());
            Check((rng, values) => rng.Fill(values.AsTensorSpan([1, length, 1])), rng => rng.NextUInt64());
            Check((rng, values) => rng.Fill(values.AsTensorSpan([1, length, 1])), rng => rng.NextUInt32());
            Check((rng, values) => rng.Fill(values.AsTensorSpan([1, length, 1])), rng => rng.NextDouble());
            Check((rng, values) => rng.Fill(values.AsTensorSpan([1, length, 1])), rng => rng.NextSingle());

            void Check<T>(Action<IRandomSource, T[]> fill, Func<IRandomSource, T> next)
            {
                var single = Create(philox);
                var bulk = Create(philox);
                if (savedHalf)
                {
                    Assert.Equal(single.NextUInt32(), bulk.NextUInt32());
                }

                var expected = new T[length];
                for (var i = 0; i < length; i++)
                {
                    expected[i] = next(single);
                }

                var values = new T[length];
                fill(bulk, values);
                Assert.Equal(expected, values);
                AssertSameStream(single, bulk);
            }
        }
    }

    [Fact]
    public void Fill_DenseTensorUsesOnlyTheRequestedSliceEvenAtHighRank()
    {
        foreach (var rank in new[] { 3, 33 })
        {
            var shape = Enumerable.Repeat((nint)1, rank).ToArray();
            shape[^2] = 3;
            shape[^1] = 5;
            var actual = new double[17];
            var expected = new double[17];
            var rng = new Pcg64Dxsm(307);
            var scalar = new Pcg64Dxsm(307);
            rng.Fill(new TensorSpan<double>(actual.AsSpan(1, 15), shape));
            for (var i = 1; i <= 15; i++)
            {
                expected[i] = scalar.NextDouble();
            }

            Assert.Equal(expected, actual);
            AssertSameStream(scalar, rng);
        }
    }

    [Fact]
    public void Fill_KeepsTheValuesDrawnBeforeACallersSourceThrows()
    {
        var words = new ulong[4];
        _ = Assert.Throws<IndexOutOfRangeException>(() => new Words(1, 2, 3).Fill(words.AsSpan()));
        Assert.Equal([1, 2, 3, 0], words);

        var halves = new uint[4];
        _ = Assert.Throws<IndexOutOfRangeException>(() => new Words((2UL << 32) | 1).Fill(halves.AsSpan()));
        Assert.Equal([1, 2, 0, 0], halves);

        var doubles = new double[4];
        _ = Assert.Throws<IndexOutOfRangeException>(() => new Words(1UL << 63, 1UL << 62).Fill(doubles.AsSpan()));
        Assert.Equal([0.5, 0.25, 0, 0], doubles);

        var singles = new float[4];
        _ = Assert.Throws<IndexOutOfRangeException>(() => new Words((1UL << 63) | (1UL << 30)).Fill(singles.AsSpan()));
        Assert.Equal([0.25f, 0.5f, 0, 0], singles);
    }

    [Fact]
    public void Advance_ComposesAndWrapsTheFullCounter()
    {
        var pcg = new Pcg64Dxsm(7);
        pcg.Advance(UInt128.MaxValue);
        pcg.Advance(1);
        AssertSameStream(new Pcg64Dxsm(7), pcg);

        var philox = new Philox(7);
        philox.AdvanceBlocks(UInt128.MaxValue, UInt128.MaxValue);
        philox.AdvanceBlocks(1);
        AssertSameStream(new Philox(7), philox);
    }

    [Fact]
    public void UniformDraws_IncludeZeroButExcludeOne()
    {
        var rng = new Words(0, ulong.MaxValue, 0, ulong.MaxValue);
        Assert.Equal(0, rng.NextDouble());
        Assert.Equal(double.BitDecrement(1), rng.NextDouble());
        Assert.Equal(0, rng.NextSingle());
        Assert.Equal(0, rng.NextSingle());
        Assert.Equal(float.BitDecrement(1), rng.NextSingle());
        Assert.Equal(float.BitDecrement(1), rng.NextSingle());
    }

    [Fact]
    public void Sampling_RedrawsZeroBeforeTakingAQuantile()
    {
        var rng = new Words(0, 1, 1UL << 63, ulong.MaxValue);
        Assert.Equal(0.0, NormalDistribution.Standard.Sample(rng));
        Assert.True(double.IsFinite(NormalDistribution.Standard.Sample(rng)));
    }

    [Fact]
    public void BetaLogOdds_SubtractBeforeOverflowForTinyShapes()
    {
        // Each pair of halves gives an accepted standard normal of zero. Only the third
        // uniform in each triple contributes to log(U) / alpha - log(V) / beta.
        const ulong half = 1UL << 63;
        const ulong seventeenOver32 = 17UL << 59;
        var rng = new Words(half, half, half, half, half, half, 42);
        Assert.Equal(0.0, rng.NextBetaLogit(double.Epsilon, double.Epsilon));
        Assert.Equal(42UL, rng.NextUInt64());

        // Allow a few roundings in the logarithm and division at a magnitude of 1e308.
        rng = new Words(half, half, half, half, half, seventeenOver32);
        Assert.Equal(Math.Log(16.0 / 17) / 1e-309, rng.NextBetaLogit(1e-309, 1e-309), 2e293);

        // Only the first division overflows. Swapping the shapes reverses the sign.
        rng = new Words(half, half, half, half, half, half);
        Assert.Equal(Math.Log(0.5) / 6e-309, rng.NextBetaLogit(3e-309, 6e-309), 2e293);
        rng = new Words(half, half, half, half, half, half);
        Assert.Equal(Math.Log(2.0) / 6e-309, rng.NextBetaLogit(6e-309, 3e-309), 2e293);

        rng = new Words(half, half, half, half, half, seventeenOver32);
        Assert.Equal(double.NegativeInfinity, rng.NextBetaLogit(double.Epsilon, double.Epsilon));
    }

    [Fact]
    public void BetaLogOdds_PreserveSmallDifferencesBetweenTinyShapes()
    {
        // Adjacent shapes at 2^-54 have reciprocals that differ by 4 / (1 + 2^-52).
        const double shape = 1.0 / (1L << 54);
        const ulong half = 1UL << 63;
        var rng = new Words(half, half, half, half, half, half);
        var expected = 4 * Math.Log(0.5) / Math.BitIncrement(1.0);
        Assert.Equal(expected, rng.NextBetaLogit(shape, Math.BitIncrement(shape)), 2e-15);
    }

    [Fact]
    public void BoundedDraws_RejectIncompleteIntervalsAndSupportExtremeBounds()
    {
        // Draws of zero fall in the rejection region for these non-power-of-two bounds.
        var small = new Words(0xffff_ffff_0000_0000);
        Assert.Equal(9, small.NextInt32(10));
        var large = new Words(0, ulong.MaxValue);
        Assert.Equal(ulong.MaxValue - 1, large.NextUInt64(ulong.MaxValue));

        var extremes = new Words(1, 1, ulong.MaxValue);
        Assert.Equal(int.MinValue, extremes.NextInt32(int.MinValue, int.MaxValue));
        Assert.Equal(long.MinValue, extremes.NextInt64(long.MinValue, long.MaxValue));
        Assert.Equal(long.MaxValue - 1, extremes.NextInt64(long.MinValue, long.MaxValue));
    }

    // Each row has a word to reject, if the bound has one, then two words to keep and their results. The rejected word and
    // the first kept one lie on either side of the boundary. An example in proofs/Axiotypic/Numerics/BoundedRandom.lean
    // checks the model in the proof against the same rows. Change both together.
    [Theory]
    [InlineData(0x00000002u, null, 0x00000000u, 0x00000000u, 0x80000000u, 0x00000001u)]
    [InlineData(0x00000003u, 0x00000000u, 0xaaaaaaabu, 0x00000002u, 0x55555556u, 0x00000001u)]
    [InlineData(0x00000007u, 0x24924925u, 0xdb6db6dcu, 0x00000006u, 0x92492493u, 0x00000004u)]
    [InlineData(0x00000008u, null, 0x1fffffffu, 0x00000000u, 0x20000000u, 0x00000001u)]
    [InlineData(0x00000009u, 0xaaaaaaabu, 0xe38e38e4u, 0x00000008u, 0x1c71c71du, 0x00000001u)]
    [InlineData(0x0000000au, 0x1999999au, 0x66666667u, 0x00000004u, 0xb3333334u, 0x00000007u)]
    [InlineData(0x7fffffffu, 0x7fffffffu, 0xfffffffeu, 0x7ffffffeu, 0x7ffffffdu, 0x3ffffffeu)]
    [InlineData(0x80000000u, null, 0x00000000u, 0x00000000u, 0xffffffffu, 0x7fffffffu)]
    [InlineData(0x80000001u, 0x7ffffffeu, 0xffffffffu, 0x80000000u, 0x80000000u, 0x40000000u)]
    [InlineData(0xffffffffu, 0x00000000u, 0xffffffffu, 0xfffffffeu, 0xfffffffeu, 0xfffffffdu)]
    public void BoundedUInt32_KeepsTheWordsThatTheProofKeeps(
        uint bound, uint? rejected, uint first, uint firstResult, uint second, uint secondResult)
    {
        const uint next = 0x12345678;
        Check(firstResult, Pair(first, next));
        Check(secondResult, Pair(second, next));
        if (rejected is { } word)
        {
            Check(firstResult, Pair(word, first), next);
        }

        // Reading the next word shows that the draw took no more words than it needed.
        void Check(uint expected, params ulong[] words)
        {
            var rng = new Words(words);
            Assert.Equal(expected, rng.NextUInt32(bound));
            Assert.Equal(next, rng.NextUInt32());
        }

        static ulong Pair(uint low, uint high) => ((ulong)high << 32) | low;
    }

    [Fact]
    public void BoundedUInt32_DrawsAgainAfterEachRejectedWord()
    {
        var rng = new Words(0x1999999a_00000000, 0x12345678_66666667);
        Assert.Equal(4u, rng.NextUInt32(10));
        Assert.Equal(0x12345678u, rng.NextUInt32());
    }

    [Fact]
    public void BoundedUInt64_UsesTheSmallestWordAndPreservesTheSavedHalf()
    {
        const ulong width = 1UL << 32;
        var rng = new Words(0x12345678_ffffffffUL, ulong.MaxValue);

        // Exactly 2^32 outcomes use the low half. One more requires a full word.
        Assert.Equal(width - 1, rng.NextUInt64(width));
        Assert.Equal(width, rng.NextUInt64(width + 1));
        Assert.Equal(0x12345678u, rng.NextUInt32());
    }

    [Fact]
    public void EmptyDrawsAndSingletonRanges_ConsumeNoWords()
    {
        var rng = new Words();
        rng.Fill(Span<ulong>.Empty);
        rng.Fill(Span<uint>.Empty);
        rng.Fill(Span<float>.Empty);
        rng.Fill(Span<double>.Empty);
        rng.Shuffle(Span<int>.Empty);
        rng.Shuffle<int>([1]);
        Assert.Equal(0u, rng.NextUInt32(1));
        Assert.Equal(0, rng.NextInt32(1));
        Assert.Equal(100L, rng.NextInt64(100, 101));
        Assert.Empty(NormalDistribution.Standard.Sample(0, rng));
        Assert.Empty(Bootstrap.Mean<int>([1], 0, rng));
        Assert.Equal<double>([4.0, 4.0], Bootstrap.Mean<int>([4], 2, rng));
    }

    [Fact]
    public void Bootstrap_PropagatesMissingValuesPerReplicateAndKeepsDrawing()
    {
        NaInt<int>[] sample = [NaInt<int>.Na, 42];
        var rng = new Words(0, ulong.MaxValue);
        var means = Bootstrap.Mean(sample, 2, rng);
        Assert.True(double.IsNaN(means[0]));
        Assert.Equal(42, means[1]);
        double[] large = [double.MaxValue, double.MaxValue];
        Assert.Equal(double.MaxValue, Assert.Single(Bootstrap.Mean(large, 1, new Philox(7))));
    }

    [Fact]
    public void InvalidArguments_AreRejectedBeforeDrawing()
    {
        var rng = new Words();
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Philox(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Pcg64Dxsm(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextUInt64(0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextUInt32(0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt32(0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt64(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt32(9, 2));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt64(long.MinValue, long.MinValue));
        var normal = NormalDistribution.Standard;
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => normal.Sample(-1, rng));
        _ = Assert.Throws<ArgumentNullException>(() => normal.Sample(null!));
        _ = Assert.Throws<ArgumentNullException>(() => normal.Sample(0, null!));
        _ = Assert.Throws<ArgumentNullException>(() => normal.Sample(Span<double>.Empty, null!));
        _ = Assert.Throws<EmptySequenceException>(() => Bootstrap.Mean<int>([], 1, rng));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Bootstrap.Mean<int>([1], -1, rng));
        _ = Assert.Throws<ArgumentNullException>(() => Bootstrap.Mean<int>([1], 1, null!));
    }

    private static RandomSource Create(bool philox, uint? stream = null) =>
        philox ? new Philox(9876, stream) : new Pcg64Dxsm(9876, stream);

    private static void AssertSameStream(IRandomSource first, IRandomSource second)
    {
        for (var i = 0; i < 32; i++)
        {
            Assert.Equal(first.NextUInt64(), second.NextUInt64());
            Assert.Equal(first.NextUInt32(), second.NextUInt32());
        }
    }

    private sealed class CountingBytes : Random
    {
        private byte _next;

        public override void NextBytes(Span<byte> buffer)
        {
            foreach (ref var value in buffer)
            {
                value = _next++;
            }
        }
    }

    // A finite script also fails a test if a sampler consumes too many words.
    private sealed class Words(params ulong[] words) : RandomSource
    {
        private int _index;

        public override ulong NextUInt64() => words[_index++];
    }
}
