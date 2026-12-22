// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public sealed class NaTensorTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AdditionAllowsExactOverlapAndPropagatesMissingValues(int stride)
    {
        NaInt<int>[] left = [1, 2, 3, 4, 5, 6];
        NaInt<int>[] right = [5, NaInt<int>.Na, 7];
        var destination = left.AsTensorSpan([3], [stride]);
        var source = destination.AsReadOnlyTensorSpan();
        Assert.Equal(3 + (3 * stride), (int)NaNumberPrimitives.Sum(source));
        NaNumberPrimitives.Add(source, right.AsReadOnlyTensorSpan(), destination);
        Assert.Equal(6, (int)destination[0]);
        Assert.True(destination[1].IsNa);
        Assert.Equal(8 + (2 * stride), (int)destination[2]);
        Assert.True(NaNumberPrimitives.Sum(source).IsNa);
    }

    [Fact]
    public void DisjointColumnsAreAllowedAndPartialOverlapIsRejectedBeforeWriting()
    {
        NaInt<int>[] data = [1, 2, 3, 4, 5, 6, 7];
        var even = data.AsReadOnlyTensorSpan([3], [2]);
        NaNumberPrimitives.Add(even, even, data.AsTensorSpan(1, [3], [2]));
        NaInt<int>[] expected = [1, 2, 3, 6, 5, 10, 7];
        Assert.Equal(expected, data);
        _ = Assert.Throws<NumericsArgumentException>(() => NaNumberPrimitives.Add(
            data.AsReadOnlyTensorSpan([3], [2]), data.AsReadOnlyTensorSpan([3], [2]), data.AsTensorSpan(2, [3], [2])));
        _ = Assert.Throws<NumericsArgumentException>(() => NaNumberPrimitives.Add(
            data.AsReadOnlyTensorSpan([3], [2]), data.AsReadOnlyTensorSpan([3], [2]), data.AsTensorSpan([3], [1])));
        _ = Assert.Throws<NumericsArgumentException>(() => NaNumberPrimitives.Add(
            data.AsReadOnlyTensorSpan([3], [2]), data.AsReadOnlyTensorSpan([3], [2]), data.AsTensorSpan([3], [0])));
        Assert.Equal(expected, data);
    }

    [Fact]
    public void SentinelCollisionsThrowForStridedValues()
    {
        NaInt<int>[] data = [NaInt<int>.MaxValue, 0, 1];
        NaInt<int>[] ones = [1, 1];
        _ = Assert.Throws<OverflowException>(() => NaNumberPrimitives.Sum(data.AsReadOnlyTensorSpan([2], [2])));
        _ = Assert.Throws<OverflowException>(() => NaNumberPrimitives.Add(
            data.AsReadOnlyTensorSpan([2], [2]), ones.AsReadOnlyTensorSpan(), data.AsTensorSpan([2], [2])));
    }
}
