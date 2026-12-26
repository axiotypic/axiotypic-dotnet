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

public class AsciiStringComparerTests
{
    [Fact]
    public void IgnoreCase_AgreesWithOrdinalIgnoreCaseForEveryPairOfCharacters()
    {
        for (var i = 0; i < 128 * 128; i++)
        {
            var x = new string((char)(i / 128), 3);
            var y = new string((char)(i % 128), 3);
            var equal = string.Equals(x, y, StringComparison.OrdinalIgnoreCase);

            AssertAgrees(AsciiCharComparer.IgnoreCase, AsciiCharComparer.IgnoreCase, (AsciiChar)x[0], (AsciiChar)y[0]);
            AssertAgrees(AsciiChar2Comparer.IgnoreCase, AsciiChar2Comparer.IgnoreCase, (AsciiChar2)x[..2], (AsciiChar2)y[..2]);
            AssertAgrees(AsciiChar3Comparer.IgnoreCase, AsciiChar3Comparer.IgnoreCase, (AsciiChar3)x, (AsciiChar3)y);
            AssertAgrees(AsciiStringComparer.IgnoreCase, AsciiStringComparer.IgnoreCase, (AsciiString)x, (AsciiString)y);

            void AssertAgrees<T>(IEqualityComparer<T> equality, IComparer<T> order, T a, T b)
                where T : notnull
            {
                Assert.Equal(equal, equality.Equals(a, b));
                Assert.Equal(equal, order.Compare(a, b) == 0);
                Assert.True(!equal || equality.GetHashCode(a) == equality.GetHashCode(b));
            }
        }
    }

    [Fact]
    public void IgnoreCase_HashCodesAgreeForEveryCaseOfACode()
    {
        foreach (var code in (string[])["gb", "Gb", "gB", "GB"])
        {
            Assert.Equal(new AsciiChar2("GB").GetHashCode(), AsciiChar2Comparer.IgnoreCase.GetHashCode(new AsciiChar2(code)));
        }

        foreach (var code in (string[])["eur", "Eur", "eUr", "euR", "EUR"])
        {
            Assert.Equal(new AsciiChar3("EUR").GetHashCode(), AsciiChar3Comparer.IgnoreCase.GetHashCode(new AsciiChar3(code)));
        }
    }

    [Theory]
    [InlineData(511)]
    [InlineData(512)]
    [InlineData(513)]
    [InlineData(1024)]
    [InlineData(4099)]
    public void IgnoreCase_HashesEveryChunkAsUppercase(int length)
    {
        var lower = (AsciiString)(new string('a', length - 1) + "z");

        Assert.Equal(lower.ToUpper().GetHashCode(), AsciiStringComparer.IgnoreCase.GetHashCode(lower));
    }

    [Fact]
    public void CaseSensitive_TreatsCasesAsDistinct()
    {
        var comparer = AsciiStringComparer.CaseSensitive;
        var upper = AsciiString.Parse("HELLO", null);
        var lower = AsciiString.Parse("hello", null);

        Assert.False(comparer.Equals(upper, lower));
        Assert.True(comparer.Equals(upper, upper));
        Assert.NotEqual(0, comparer.Compare(upper, lower));
    }

    [Fact]
    public void IgnoreCase_TreatsCasesAsEqual()
    {
        var comparer = AsciiStringComparer.IgnoreCase;
        var upper = AsciiString.Parse("HELLO", null);
        var lower = AsciiString.Parse("hello", null);

        Assert.True(comparer.Equals(upper, lower));
        Assert.Equal(0, comparer.Compare(upper, lower));
        Assert.Equal(comparer.GetHashCode(upper), comparer.GetHashCode(lower));
    }
}
