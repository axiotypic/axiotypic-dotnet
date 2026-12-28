// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>Checks the samples that fill a span against one value at a time.</summary>
public sealed class NormalSamplingTests
{
    // The smallest and the largest uniform value above 0 and below 1.
    private const double Smallest = 1.0 / (1UL << 53);
    private const double Largest = 1.0 - Smallest;

    // The gamma sampler of Numerics takes normal values from this function, because it cannot see the distributions.
    [Fact]
    public void TheQuantileFunctionHasTheBitsOfTheStandardDistribution()
    {
        double[] probabilities =
        [
            Smallest, Largest, 1e-12, 0.001, 0.2, 0.77, 0.999,
            .. Around(Math.Exp(-16.0)), .. Around(0.125), .. Around(0.5), .. Around(0.875),
        ];
        foreach (var probability in probabilities)
        {
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(NormalDistribution.Standard.Quantile(probability)),
                BitConverter.DoubleToInt64Bits(NormalFunctions.Quantile(probability)));
        }
    }

    [Fact]
    public void QuantilesOfABlockMatchSingleQuantilesInEveryPosition()
    {
        double[] ordinary = [0.2, 0.3, 0.45, 0.55, 0.6, 0.77, 0.86];

        // The series change at 1/8, 7/8 and exp(-4²).
        var farTail = Math.Exp(-16.0);
        double[] far = [Smallest, Largest, 1e-12, 1e-8, 1.0 - 1e-8, .. Around(farTail), .. Around(1.0 - farTail)];
        double[] near = [1e-6, 0.001, 0.05, 0.124, 0.876, 0.95, 0.999, 1.0 - 1e-6];
        double[] all = [.. ordinary, .. near, .. far, .. Around(0.125), .. Around(0.5), .. Around(0.875)];
        Assert.Contains(all, p => Math.Sqrt(-Math.Log(p)) > 4.0);

        var block = new double[NormalFunctions.QuantileBlock];
        foreach (var probabilities in (double[][])[ordinary, near, far, all])
        {
            for (var count = 0; count <= block.Length; count++)
            {
                for (var i = 0; i < block.Length; i++)
                {
                    block[i] = i < count ? probabilities[(i + count) % probabilities.Length] : double.NaN;
                }

                NormalFunctions.UpperQuantiles(block, count);
                for (var i = 0; i < count; i++)
                {
                    var probability = probabilities[(i + count) % probabilities.Length];
                    AssertSameBits(NormalFunctions.UpperQuantile(probability), block[i],
                        $"{probability:R} at {i} of {count}");
                }
            }
        }
    }

    [Theory]
    [InlineData(false, 0.0, 1.0)]
    [InlineData(true, 0.0, 1.0)]
    [InlineData(false, -30.5, 0.1)]
    [InlineData(true, 1e300, 1e308)]
    public void SamplesOfASpanMatchSingleSamplesAndLeaveTheSameStream(bool philox, double mean, double deviation)
    {
        var distribution = new NormalDistribution(mean, deviation);
        IRandomSource single = philox ? new Philox(52) : new Pcg64Dxsm(52);
        IRandomSource bulk = philox ? new Philox(52) : new Pcg64Dxsm(52);
        foreach (var length in (int[])[15, 16, 17, 127, 128, 129, 300])
        {
            // The samples must not touch the saved half of a word.
            Assert.Equal(single.NextUInt32(), bulk.NextUInt32());
            var values = distribution.Sample(length, bulk);
            for (var i = 0; i < length; i++)
            {
                AssertSameBits(distribution.Sample(single), values[i], $"{i} of {length}");
            }

            Assert.Equal(single.NextUInt32(), bulk.NextUInt32());
            Assert.Equal(single.NextUInt64(), bulk.NextUInt64());
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(199)]
    public void ASampleSkipsADrawOfZero(int position)
    {
        // This many words into the stream of seed 42, the generator returns a zero. The state follows a linear
        // recurrence, so the distance to a state whose high half is zero can be solved for one bit at a time.
        var distance = ((UInt128)0x53d645143a040266 << 64) | 0x3838709786ce39c3;
        var words = new Pcg64Dxsm(42);
        words.Advance(distance);
        Assert.Equal(0UL, words.NextUInt64());

        var single = new Pcg64Dxsm(42);
        single.Advance(distance - (uint)position);
        var bulk = new Pcg64Dxsm(42);
        bulk.Advance(distance - (uint)position);
        var values = NormalDistribution.Standard.Sample(200, bulk);
        for (var i = 0; i < values.Length; i++)
        {
            AssertSameBits(NormalDistribution.Standard.Sample(single), values[i], $"{i}");
        }

        Assert.Equal(single.NextUInt64(), bulk.NextUInt64());
    }

    [Fact]
    public void OpenUniformValuesSkipEveryZeroAndDrawNoMoreThanTheyNeed()
    {
        // Every word under 2^11 gives a zero. Two of the four that replace the first zeros are zeros too.
        const ulong Half = 1UL << 63;
        const ulong Quarter = 1UL << 62;
        var rng = new Words(0, Half, 2047, 1, Quarter, 0, 0, Half, 3, Quarter, Quarter, Half);
        var values = new double[6];
        rng.FillOpen(values);
        Assert.Equal([0.5, 0.25, 0.5, 0.25, 0.25, 0.5], values);
        Assert.Equal(12, rng.Used);

        rng.FillOpen([]);
        Assert.Equal(12, rng.Used);
    }

    [Fact]
    public void ASampleKeepsTheValuesDrawnBeforeACallersSourceThrows()
    {
        var values = new double[40];
        _ = Assert.Throws<IndexOutOfRangeException>(
            () => NormalDistribution.Standard.Sample(values, new Words(1UL << 63, 1UL << 62, 1UL << 63)));
        Assert.Equal([0.0, NormalDistribution.Standard.Quantile(0.25), 0.0, 0.0], values[..4]);
    }

    private static void AssertSameBits(double expected, double actual, string at)
    {
        Assert.True(BitConverter.DoubleToInt64Bits(expected) == BitConverter.DoubleToInt64Bits(actual),
            $"{at}: {actual:R} instead of {expected:R}.");
    }

    // A finite script also fails a test if a sampler consumes too many words.
    private sealed class Words(params ulong[] words) : RandomSource
    {
        public int Used { get; private set; }

        public override ulong NextUInt64()
        {
            var word = words[Used];
            Used++;
            return word;
        }
    }

    private static double[] Around(double value)
    {
        return [Math.BitDecrement(value), value, Math.BitIncrement(value)];
    }
}
