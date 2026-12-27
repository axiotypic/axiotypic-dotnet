// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

public class AsciiChar2ComparerTests
{
    [Fact]
    public void CaseSensitive_TreatsCasesAsDistinct()
    {
        var comparer = AsciiChar2Comparer.CaseSensitive;
        var upper = new AsciiChar2('A', 'B');
        var lower = new AsciiChar2('a', 'b');

        Assert.False(comparer.Equals(upper, lower));
        Assert.True(comparer.Equals(upper, upper));
        Assert.NotEqual(0, comparer.Compare(upper, lower));
        Assert.Equal(upper.GetHashCode(), comparer.GetHashCode(upper));
    }

    [Fact]
    public void IgnoreCase_TreatsCasesAsEqual()
    {
        var comparer = AsciiChar2Comparer.IgnoreCase;
        var upper = new AsciiChar2('A', 'B');
        var lower = new AsciiChar2('a', 'b');

        Assert.True(comparer.Equals(upper, lower));
        Assert.Equal(0, comparer.Compare(upper, lower));
        Assert.Equal(comparer.GetHashCode(upper), comparer.GetHashCode(lower));
    }

    [Fact]
    public void IgnoreCase_HashSetTreatsCasesAsSame()
    {
        var set = new HashSet<AsciiChar2>(AsciiChar2Comparer.IgnoreCase)
        {
            new('A', 'B'),
        };

        Assert.Contains(new AsciiChar2('a', 'b'), set);
    }
}
