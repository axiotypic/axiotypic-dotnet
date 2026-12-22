// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Primitives;

public class AsciiCharComparerTests
{
    [Theory]
    [InlineData('A', 'a')]
    [InlineData('z', 'Z')]
    [InlineData('m', 'M')]
    public void IgnoreCase_EqualAsciiCharsHaveEqualHashCodes(char upper, char lower)
    {
        var comparer = AsciiCharComparer.IgnoreCase;

        var u = (AsciiChar)upper;
        var l = (AsciiChar)lower;

        Assert.True(comparer.Equals(u, l));
        Assert.Equal(comparer.GetHashCode(u), comparer.GetHashCode(l));
    }

    [Fact]
    public void IgnoreCase_HashSetTreatsCaseDifferencesAsEqual()
    {
        var set = new HashSet<AsciiChar>(AsciiCharComparer.IgnoreCase) { (AsciiChar)'A' };

        Assert.Contains((AsciiChar)'a', set);
    }

    [Fact]
    public void CaseSensitive_Compare_OrdersByCodePoint()
    {
        var a = (AsciiChar)'A';
        var b = (AsciiChar)'B';
        Assert.True(AsciiCharComparer.CaseSensitive.Compare(a, b) < 0);
        Assert.True(AsciiCharComparer.CaseSensitive.Compare(b, a) > 0);
        Assert.Equal(0, AsciiCharComparer.CaseSensitive.Compare(a, a));
    }

    [Fact]
    public void CaseSensitive_Compare_DistinguishesCase()
    {
        Assert.NotEqual(0, AsciiCharComparer.CaseSensitive.Compare((AsciiChar)'A', (AsciiChar)'a'));
    }

    [Fact]
    public void CaseSensitive_Equals_DistinguishesCase()
    {
        Assert.False(AsciiCharComparer.CaseSensitive.Equals((AsciiChar)'A', (AsciiChar)'a'));
        Assert.True(AsciiCharComparer.CaseSensitive.Equals((AsciiChar)'A', (AsciiChar)'A'));
    }

    [Fact]
    public void CaseSensitive_GetHashCode_SameForSameChar()
    {
        var hash = AsciiCharComparer.CaseSensitive.GetHashCode((AsciiChar)'X');
        Assert.Equal(hash, AsciiCharComparer.CaseSensitive.GetHashCode((AsciiChar)'X'));
    }

    [Fact]
    public void CaseSensitive_GetHashCode_DifferentForDifferentCase()
    {
        var upper = AsciiCharComparer.CaseSensitive.GetHashCode((AsciiChar)'A');
        var lower = AsciiCharComparer.CaseSensitive.GetHashCode((AsciiChar)'a');
        Assert.NotEqual(upper, lower);
    }

    [Fact]
    public void IgnoreCase_Compare_TreatsCaseAsEqual()
    {
        Assert.Equal(0, AsciiCharComparer.IgnoreCase.Compare((AsciiChar)'A', (AsciiChar)'a'));
    }
}
