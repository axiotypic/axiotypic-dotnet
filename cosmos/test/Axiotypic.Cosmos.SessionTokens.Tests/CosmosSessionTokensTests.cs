// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.SessionTokens.Tests;

public sealed class CosmosSessionTokensTests
{
    [Theory]
    [InlineData("0:10", "0:4", "0:10")]
    [InlineData("0:-1#10", "0:-1#4", "0:-1#10")]
    [InlineData("0:-1#10", "1:-1#4", "0:-1#10,1:-1#4")]
    [InlineData("0:-1#10,1:-1#4", "0:-1#9,2:-1#8", "0:-1#10,1:-1#4,2:-1#8")]
    [InlineData("0:2#10#1=20#2=5", "0:2#12#2=15#1=10", "0:2#12#1=20#2=15")]
    [InlineData("0:2#100#1=20#2=5", "0:3#10#1=15#3=8", "0:3#10#1=20#3=8")]
    [InlineData("0:2#100", "0:3#10", "0:3#10")]
    [InlineData("0:9223372036854775807", "0:10", "0:9223372036854775807")]
    [InlineData("0:-1#10", null, "0:-1#10")]
    [InlineData("0:-1#10", "", "0:-1#10")]
    [InlineData(null, null, "")]
    public void MergingKeepsTheProgressOfEachRangeAndRegion(string? first, string? second, string expected)
    {
        Assert.True(CosmosSessionTokens.TryMerge(first, second, out var merged));
        Assert.Equal(expected, merged);

        Assert.True(CosmosSessionTokens.TryMerge(second, first, out var reversed));
        Assert.Equal(expected, reversed);

        Assert.True(CosmosSessionTokens.TryMerge(merged, merged, out var repeated));
        Assert.Equal(expected, repeated);
    }

    [Fact]
    public void RangesAreMergedByNumberAndWrittenInOrder()
    {
        Assert.True(CosmosSessionTokens.TryMerge("0:-1#10,00:-1#20,000:-1#5", "10:-1#3,2:-1#7", out var merged));
        Assert.Equal("0:-1#20,2:-1#7,10:-1#3", merged);
    }

    [Theory]
    [InlineData("opaque")]
    [InlineData("0:")]
    [InlineData(":1#10")]
    [InlineData("-1:1#10")]
    [InlineData("4294967296:1#10")]
    [InlineData("0:future#format")]
    [InlineData("0:1#10,")]
    [InlineData(",0:1#10")]
    [InlineData("0:1#10#")]
    [InlineData("0:1#10#1")]
    [InlineData("0:1#10#1=")]
    [InlineData("0:1#10#=5")]
    [InlineData("0:1#10#1=5#1=8")]
    [InlineData("0:1#9223372036854775808")]
    [InlineData("0:+1#10")]
    [InlineData("0:1#+10")]
    [InlineData("0:1#-")]
    [InlineData("0: 1#10")]
    [InlineData("0:1#10\0")]
    [InlineData("0\0:1#10")]
    [InlineData("0:1#\u0661")]
    public void AMalformedTokenIsRefused(string token)
    {
        Assert.False(CosmosSessionTokens.TryMerge("1:1#10", token, out var merged));
        Assert.Null(merged);
        Assert.False(CosmosSessionTokens.TryMerge(token, null, out _));
    }

    [Theory]
    [InlineData("0:1#10", "0:10")]
    [InlineData("0:1#10#1=5", "0:1#10#2=8")]
    [InlineData("0:1#10#1=5", "0:1#10")]
    public void EntriesThatCannotBeComparedAreRefused(string first, string second)
    {
        Assert.False(CosmosSessionTokens.TryMerge(first, second, out _));
        Assert.False(CosmosSessionTokens.TryMerge(second, first, out _));
    }
}
