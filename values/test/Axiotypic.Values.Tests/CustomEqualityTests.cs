// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.TestValues;

namespace Axiotypic.Values.Tests;

public sealed class CustomEqualityTests
{
    private static readonly Modulo s_one = Modulo.FromValue(1);
    private static readonly Modulo s_eleven = Modulo.FromValue(11);
    private static readonly Modulo s_two = Modulo.FromValue(2);

    [Fact]
    public void Every_equality_member_uses_the_declared_comparison()
    {
        Assert.True(s_one.Equals(s_eleven));
        Assert.True(s_one.Equals((object)s_eleven));
        Assert.True(s_one == s_eleven);
        Assert.False(s_one != s_eleven);
        Assert.Equal(s_one.GetHashCode(), s_eleven.GetHashCode());

        Assert.False(s_one.Equals(s_two));
        Assert.False(s_one.Equals((object)s_two));
        Assert.False(s_one == s_two);
        Assert.True(s_one != s_two);
    }

    [Fact]
    public void Hash_lookups_find_an_equal_value()
    {
        var set = new HashSet<Modulo> { s_one };
        var boxed = new HashSet<object> { s_one };
        var dictionary = new Dictionary<Modulo, string> { [s_one] = "one" };

        Assert.Contains(s_eleven, set);
        Assert.False(set.Add(s_eleven));
        Assert.DoesNotContain(s_two, set);
        Assert.Contains(s_eleven, boxed);
        Assert.Equal("one", dictionary[s_eleven]);
        Assert.False(dictionary.ContainsKey(s_two));
    }
}
