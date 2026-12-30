// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

public partial class StatsTests
{
    [Fact]
    public void Mode_LargeRepeatedSpan_ReturnsExpectedMode()
    {
        var values = new int[4096];
        Array.Fill(values, 7);
        values[0] = 1;
        values[1] = 2;

        Assert.Equal(7, Stats.Mode<int>(values));
    }

    [Fact]
    public void Mode_OfValuesThatShareAHash_TakesLinearTime()
    {
        // The default hash of a double is its high half XOR its low half.
        var shared = new double[30_000];
        var separate = new double[shared.Length];
        for (var i = 0; i < shared.Length; i++)
        {
            var high = 0x3FF00000 + i;
            shared[i] = BitConverter.Int64BitsToDouble(((long)high << 32) | (uint)(high ^ 12345));
            separate[i] = BitConverter.Int64BitsToDouble((long)high << 32);
        }

        Assert.Single(shared.Select(value => value.GetHashCode()).Distinct());
        Assert.Equal(separate.Length, separate.Select(value => value.GetHashCode()).Distinct().Count());
        shared[^1] = shared[2_000];
        separate[^1] = separate[2_000];

        // With the default hash, each value is compared with all those before it, which takes hundreds of times as long.
        TimeRatio.AssertAtMost(4, () => AssertMode(shared), () => AssertMode(separate), referenceRuns: 10);

        static void AssertMode(double[] values)
        {
            Assert.Equal(values[2_000], Stats.Mode<double>(values));
            Assert.Equal(values[2_000], Sequence.Mode(values.Select(value => value)));
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(1_000)]
    [InlineData(1_001)]
    [InlineData(5_000)]
    public void Mode_WithManyDistinctValues_IsTheFirstToReachThePeak(int distinct)
    {
        // Every value occurs once, then a late one, an early one and a new one occur again.
        List<double> values = [.. Enumerable.Range(0, distinct).Select(i => i - 0.5)];
        values.AddRange([distinct - 1.5, -0.5, 1e9, 1e9]);

        Assert.Equal(distinct - 1.5, Stats.Mode<double>(values.ToArray()));
        Assert.Equal(distinct - 1.5, Sequence.Mode(values.Select(value => value)));
        values.Add(-0.5);
        Assert.Equal(-0.5, Stats.Mode<double>(values.ToArray()));
        Assert.Equal(-0.5, Sequence.Mode(values.Select(value => value)));
    }
}
