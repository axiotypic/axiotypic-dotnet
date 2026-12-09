// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Primitives.Hashing;

public class XxHash64RepeatableHash64ProviderTests
{
    [Fact]
    public void GetRepeatableHashCode_SameInput_ProducesSameHash()
    {
        var provider = new XxHash64RepeatableHash64Provider();
        var input = "the quick brown fox"u8.ToArray();

        var first = provider.GetRepeatableHashCode(input);
        var second = provider.GetRepeatableHashCode(input);

        Assert.Equal(first, second);
    }

    [Fact]
    public void GetRepeatableHashCode_DifferentInputs_ProduceDifferentHashes()
    {
        var provider = new XxHash64RepeatableHash64Provider();

        var a = provider.GetRepeatableHashCode("alpha"u8.ToArray());
        var b = provider.GetRepeatableHashCode("beta"u8.ToArray());

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void GetRepeatableHashCode_EmptyInput_Succeeds()
    {
        var provider = new XxHash64RepeatableHash64Provider();
        var hash = provider.GetRepeatableHashCode(ReadOnlySpan<byte>.Empty);
        Assert.NotEqual(0u, hash);
    }
}
