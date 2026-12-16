// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Primitives.Hashing;

public class XxHash64RepeatableHash64ProviderTests
{
    [Fact]
    public void RuntimeDispatchUsesTheSelectedProvider()
    {
        var provider = new XxHash64RepeatableHash64Provider();
        var ascii = (AsciiString)"abc";
        var chars = new CharSequence("abc");
        var binary = new BinaryValue("abc"u8);

        Check(ascii, provider.GetRepeatableHashCode(ascii));
        Check(chars, provider.GetRepeatableHashCode(chars));
        Check(binary, provider.GetRepeatableHashCode(binary));
        Check((AsciiChar)'a', provider.GetRepeatableHashCode((byte)'a'));
        Check((AsciiChar2)"ab", provider.GetRepeatableHashCode("ab"u8));
        Check((AsciiChar3)"abc", provider.GetRepeatableHashCode("abc"u8));
        Check('a', provider.GetRepeatableHashCode('a'));
        Check((Char2)"ab", provider.GetRepeatableHashCode("ab"));
        Check((Char3)"abc", provider.GetRepeatableHashCode("abc"));
        Check(binary.ToArray(), provider.GetRepeatableHashCode(binary));
        Check(binary.AsMemory(), provider.GetRepeatableHashCode(binary));
        Check(ascii.ToArray(), provider.GetRepeatableHashCode(ascii));
        Check(ascii.AsMemory(), provider.GetRepeatableHashCode(ascii));
        Check(DateTime.UnixEpoch, provider.GetRepeatableHashCode(DateTime.UnixEpoch));
        Check(DateTimeOffset.UnixEpoch, provider.GetRepeatableHashCode(DateTimeOffset.UnixEpoch));

        void Check(object value, ulong expected)
        {
            Assert.True(provider.TryGetRepeatableHashCode(value, out var hash));
            Assert.Equal(expected, hash);
        }
    }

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
