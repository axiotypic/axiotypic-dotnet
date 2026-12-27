// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

public class AsciiChar3ComparerTests
{
    [Fact]
    public void CaseSensitive_TreatsCasesAsDistinct()
    {
        var comparer = AsciiChar3Comparer.CaseSensitive;
        var upper = new AsciiChar3('A', 'B', 'C');
        var lower = new AsciiChar3('a', 'b', 'c');

        Assert.False(comparer.Equals(upper, lower));
        Assert.True(comparer.Equals(upper, upper));
        Assert.NotEqual(0, comparer.Compare(upper, lower));
    }

    [Fact]
    public void IgnoreCase_TreatsCasesAsEqual()
    {
        var comparer = AsciiChar3Comparer.IgnoreCase;
        var upper = new AsciiChar3('A', 'B', 'C');
        var lower = new AsciiChar3('a', 'b', 'c');

        Assert.True(comparer.Equals(upper, lower));
        Assert.Equal(0, comparer.Compare(upper, lower));
        Assert.Equal(comparer.GetHashCode(upper), comparer.GetHashCode(lower));
    }
}
