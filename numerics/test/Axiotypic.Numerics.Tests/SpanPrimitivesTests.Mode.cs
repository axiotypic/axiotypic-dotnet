// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SpanPrimitivesTests
{
    [Fact]
    public void Mode_LargeRepeatedSpan_ReturnsExpectedMode()
    {
        var values = new int[4096];
        Array.Fill(values, 7);
        values[0] = 1;
        values[1] = 2;

        Assert.Equal(7, SpanPrimitives.Mode<int>(values));
    }

    [Fact]
    public void Mode_OfValuesThatShareAHash_TakesLinearTime()
    {
        // The default hash of a double is its high half XOR its low half.
        var values = new double[60_000];
        for (var i = 0; i < values.Length; i++)
        {
            var high = 0x3FF00000 + i;
            values[i] = BitConverter.Int64BitsToDouble(((long)high << 32) | (uint)(high ^ 12345));
        }

        Assert.Single(values.Select(value => value.GetHashCode()).Distinct());
        values[^1] = values[2_000];

        // Comparing each value with all those before it takes many seconds, and a hash with a key takes milliseconds.
        var start = TimeProvider.System.GetTimestamp();
        Assert.Equal(values[2_000], SpanPrimitives.Mode<double>(values));
        Assert.Equal(values[2_000], Sequence.Mode(values.Select(value => value)));
        Assert.InRange(TimeProvider.System.GetElapsedTime(start), TimeSpan.Zero, TimeSpan.FromSeconds(5));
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

        Assert.Equal(distinct - 1.5, SpanPrimitives.Mode<double>(values.ToArray()));
        Assert.Equal(distinct - 1.5, Sequence.Mode(values.Select(value => value)));
        values.Add(-0.5);
        Assert.Equal(-0.5, SpanPrimitives.Mode<double>(values.ToArray()));
        Assert.Equal(-0.5, Sequence.Mode(values.Select(value => value)));
    }
}
