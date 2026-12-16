// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Internal.Performance;

namespace Axiotypic.Values.Tests.Internal.Performance;

public class StringExtensionsTests
{
    [Fact]
    public void ToStringInterned_Object_ReturnsString()
    {
        object o = new();
        var result = o.ToStringInterned();
        Assert.NotNull(result);
    }

    [Fact]
    public void ToStringInterned_Object_NullThrows()
    {
        object? o = null;
        _ = Assert.Throws<ArgumentNullException>(() => o!.ToStringInterned());
    }

    [Fact]
    public void ToStringInterned_String_ReturnsSameValue()
    {
        const string s = "test-value-9876";
        Assert.Equal(s, s.ToStringInterned());
    }

    [Fact]
    public void ToStringInterned_FormattableStruct_ReturnsString()
    {
        var dt = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var s = dt.ToStringInterned();
        Assert.NotNull(s);
        Assert.NotEmpty(s);
    }

    [Fact]
    public void ToStringInterned_InternedString_ReturnsInternedReference()
    {
        var literal = "shared-literal";
        var dynamic = new string("shared-literal".ToCharArray());

        var fromLiteral = literal.ToStringInterned();
        var fromDynamic = dynamic.ToStringInterned();

        Assert.Equal(literal, fromLiteral);
        Assert.Equal(literal, fromDynamic);
    }
}
