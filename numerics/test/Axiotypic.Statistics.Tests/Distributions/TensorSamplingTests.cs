// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

public sealed class TensorSamplingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FillMatchesScalarDrawsInLogicalOrder(bool strided)
    {
        var rng = new Pcg64Dxsm(297);
        var scalar = new Pcg64Dxsm(297);
        nint[] strides = strided ? [1, 4] : [3, 1];
        var doubles = new double[12];
        var singles = new float[12];
        var words = new uint[12];
        var longs = new ulong[12];

        rng.Fill(doubles.AsTensorSpan([2, 3], strides));
        foreach (var index in Offsets(strided))
        {
            Assert.Equal(scalar.NextDouble(), doubles[index]);
        }

        rng.Fill(singles.AsTensorSpan([2, 3], strides));
        foreach (var index in Offsets(strided))
        {
            Assert.Equal(scalar.NextSingle(), singles[index]);
        }

        rng.Fill(words.AsTensorSpan([2, 3], strides));
        foreach (var index in Offsets(strided))
        {
            Assert.Equal(scalar.NextUInt32(), words[index]);
        }

        rng.Fill(longs.AsTensorSpan([2, 3], strides));
        foreach (var index in Offsets(strided))
        {
            Assert.Equal(scalar.NextUInt64(), longs[index]);
        }

        foreach (var index in Enumerable.Range(0, 12).Except(Offsets(strided)))
        {
            Assert.Equal(0, doubles[index]);
            Assert.Equal(0, singles[index]);
            Assert.Equal(0u, words[index]);
            Assert.Equal(0ul, longs[index]);
        }

        Assert.Equal(scalar.NextUInt64(), rng.NextUInt64());
    }

    [Fact]
    public void SamplingPreservesPaddingAndTheNextDraw()
    {
        var rng = new Philox(19);
        var scalar = new Philox(19);
        var distribution = NormalDistribution.Standard;
        var data = new double[16];
        distribution.Sample(data.AsTensorSpan([2, 2, 2], [8, 4, 2]), rng);
        for (var i = 0; i < data.Length; i += 2)
        {
            Assert.Equal(distribution.Sample(scalar), data[i]);
            Assert.Equal(0, data[i + 1]);
        }

        distribution.Sample(data.AsTensorSpan([4, 4]), rng);
        Assert.Equal(distribution.Sample(16, scalar), data);
        Assert.Equal(scalar.NextUInt64(), rng.NextUInt64());
    }

    [Fact]
    public void DenseTensorSamplingMatchesSingleDrawsAcrossBlockBoundaries()
    {
        var distribution = new NormalDistribution(2, 3);
        var rng = new Pcg64Dxsm(52);
        var scalar = new Pcg64Dxsm(52);
        var data = new double[3 * 5 * 11];
        distribution.Sample(data.AsTensorSpan([3, 5, 11]), rng);

        foreach (var value in data)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(distribution.Sample(scalar)), BitConverter.DoubleToInt64Bits(value));
        }

        Assert.Equal(scalar.NextUInt64(), rng.NextUInt64());
    }

    [Fact]
    public void EmptyAndInvalidDestinationsConsumeNoDraws()
    {
        var rng = new Philox(5);
        var data = new double[6];
        var empty = Array.Empty<double>().AsTensorSpan([0, 2]);
        rng.Fill(empty);
        NormalDistribution.Standard.Sample(empty, rng);
        _ = Assert.Throws<NumericsArgumentException>(() => rng.Fill(data.AsTensorSpan([2, 3], [0, 1])));
        _ = Assert.Throws<NumericsArgumentException>(() =>
            NormalDistribution.Standard.Sample(data.AsTensorSpan([2, 3], [1, 0]), rng));
        Assert.Equal(new double[6], data);
        Assert.Equal(new Philox(5).NextUInt64(), rng.NextUInt64());
    }

    private static int[] Offsets(bool strided) => strided ? [0, 4, 8, 1, 5, 9] : [0, 1, 2, 3, 4, 5];
}
