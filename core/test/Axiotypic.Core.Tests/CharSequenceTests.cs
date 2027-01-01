// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

public class CharSequenceTests
{
    [Fact]
    public void Constructor_CopiesMemory()
    {
        var chars = "abc".ToCharArray();
        var copied = new CharSequence(chars);
        var shared = CharSequence.CreateUnsafe(chars);

        chars[0] = 'X';

        Assert.Equal("abc", copied.ToString());
        Assert.Equal("Xbc", shared.ToString());
    }

    [Fact]
    public void Default_IsEmpty()
    {
        Assert.True(default(CharSequence).IsEmpty);
        Assert.Equal("", default(CharSequence).ToString());
        Assert.Equal(new CharSequence(""), default);
    }

    [Fact]
    public void ToString_ReturnsTheStringThatTheSequenceHolds()
    {
        const string text = "abcdef";

        Assert.Same(text, new CharSequence(text).ToString());
        Assert.Same(text, CharSequence.Parse(text, null).ToString(null, null));
        Assert.Same(text, new CharSequence(text)[..6].ToString());
        Assert.Equal("bcdef", new CharSequence(text)[1..].ToString());
        Assert.Equal(text, new CharSequence(text.ToCharArray()).ToString());
    }

    [Fact]
    public void Slice_ReturnsPartOfTheSequence()
    {
        var slice = new CharSequence("abcdef").Slice(2, 3);

        Assert.Equal("cde", slice.ToString());
        Assert.Equal(3, slice.Length);
        Assert.Equal('d', slice[1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => slice.Slice(2, 2));
    }

    [Fact]
    public void Slice_SharesTheMemoryOfTheSequence()
    {
        var text = new CharSequence("abcdef".ToCharArray());

        Assert.True(text.Span.Overlaps(text.Slice(2, 3).Span, out var offset));
        Assert.Equal(2, offset);
    }

    [Fact]
    public void Parse_AcceptsAnyTextButNull()
    {
        Assert.Equal("", CharSequence.Parse("", null).ToString());
        Assert.Equal("a\0\u20ac", CharSequence.Parse("a\0\u20ac".AsSpan(), null).ToString());
        _ = Assert.Throws<ArgumentNullException>(() => CharSequence.Parse(null!, null));

        Assert.True(CharSequence.TryParse("ab", out var value));
        Assert.Equal("ab", value.ToString());
        Assert.False(CharSequence.TryParse((string?)null, out value));
        Assert.Equal(default, value);
    }

    [Theory]
    [InlineData("a", "a", 0)]
    [InlineData("a", "b", -1)]
    [InlineData("a", "A", 1)]
    [InlineData("a", "ab", -1)]
    [InlineData("", "a", -1)]
    public void ComparisonAndEquality_AreOrdinal(string x, string y, int expected)
    {
        CharSequence left = x;
        CharSequence right = y;

        Assert.Equal(expected, Math.Sign(left.CompareTo(right)));
        Assert.Equal(expected < 0, left < right);
        Assert.Equal(expected <= 0, left <= right);
        Assert.Equal(expected > 0, left > right);
        Assert.Equal(expected >= 0, left >= right);

        Assert.Equal(expected == 0, left == right);
        Assert.Equal(expected != 0, left != right);
        Assert.Equal(expected == 0, left.Equals((object)right));
        Assert.Equal(expected == 0, left.Equals(y, StringComparison.Ordinal));
        Assert.Equal(expected == 0, ((IEquatable<ReadOnlyMemory<char>>)left).Equals(y.AsMemory()));
        if (expected == 0)
        {
            Assert.Equal(left.GetHashCode(), right.GetHashCode());
        }
    }

    [Fact]
    public void Equals_UsesTheSpecifiedComparison()
    {
        CharSequence value = "abc";

        Assert.True(value.Equals("ABC", StringComparison.OrdinalIgnoreCase));
        Assert.True(value.Equals(new CharSequence("ABC"), StringComparison.OrdinalIgnoreCase));
        Assert.False(value.Equals("ABC", StringComparison.Ordinal));
        Assert.False(value.Equals((string?)null, StringComparison.Ordinal));
        Assert.False(default(CharSequence).Equals((string?)null, StringComparison.Ordinal));
        Assert.False(value.Equals((object)"abc"));
    }

    [Fact]
    public void Search_FindsText()
    {
        CharSequence value = "abcabc";

        Assert.True(value.StartsWith("ab", StringComparison.Ordinal));
        Assert.False(value.StartsWith("AB", StringComparison.Ordinal));
        Assert.True(value.StartsWith("AB", StringComparison.OrdinalIgnoreCase));
        Assert.True(value.StartsWith(value, StringComparison.Ordinal));

        Assert.True(value.EndsWith("bc", StringComparison.Ordinal));
        Assert.False(value.EndsWith("BC", StringComparison.Ordinal));
        Assert.True(value.EndsWith("BC", StringComparison.OrdinalIgnoreCase));
        Assert.True(value.EndsWith(value, StringComparison.Ordinal));
        Assert.True(value.EndsWith('c'));
        Assert.False(value.EndsWith('b'));

        Assert.True(value.Contains('b'));
        Assert.True(value.Contains("ca", StringComparison.Ordinal));
        Assert.False(value.Contains("CA", StringComparison.Ordinal));
        Assert.True(value.Contains("CA", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(1, value.IndexOf('b'));
        Assert.Equal(4, value.LastIndexOf('b'));
        Assert.Equal(-1, value.IndexOf('x'));
        Assert.Equal(-1, value.LastIndexOf('x'));
    }

    [Fact]
    public void TryFormat_NeedsRoomForTheWholeValue()
    {
        CharSequence value = "abc";
        var destination = new char[4];

        Assert.False(value.TryFormat(destination.AsSpan(0, 2), out var charsWritten, default, null));
        Assert.Equal(0, charsWritten);
        Assert.Equal(new char[4], destination);

        Assert.True(value.TryFormat(destination, out charsWritten, default, null));
        Assert.Equal(3, charsWritten);
        Assert.Equal("abc\0", new string(destination));
        Assert.Equal(3, value.GetCharCount(default(string), null));
    }

    [Fact]
    public void FromAsciiString_KeepsTheText()
    {
        Assert.Equal("abc", CharSequence.FromAsciiString((AsciiString)"abc").ToString());
    }
}
