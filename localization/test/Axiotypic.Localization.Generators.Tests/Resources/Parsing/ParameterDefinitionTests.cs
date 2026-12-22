// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Localization.Generators.Resources.Parsing;

namespace Axiotypic.Localization.Generators.Tests.Resources.Parsing;

public sealed class ParameterDefinitionTests
{
    [Fact]
    public void Constructor_StoresProperties()
    {
        var def = new ParameterDefinition("name", "string");
        Assert.Equal("name", def.Name);
        Assert.Equal("string", def.Type);
    }

    [Fact]
    public void ToString_FormatsAsTypeSpaceName()
    {
        var def = new ParameterDefinition("name", "string");
        Assert.Equal("string name", def.ToString());
    }

    [Fact]
    public void Equals_ValueOverload_IgnoresType()
    {
        var a = new ParameterDefinition("name", "string");
        var b = new ParameterDefinition("name", "int");

        Assert.True(a.Equals(b));
        Assert.Equal(a, b);
    }

    [Fact]
    public void GetHashCode_KeyedOnName()
    {
        var a = new ParameterDefinition("same", "string");
        var b = new ParameterDefinition("same", "int");

        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void FromHole_NullThrows()
    {
        _ = Assert.Throws<ArgumentNullException>(() => ParameterDefinition.FromHole(null!));
    }

    [Fact]
    public void FromHole_UntypedHole_ReturnsReadOnlySpanChar()
    {
        var hole = new Hole { Name = "value", Type = null };
        var def = ParameterDefinition.FromHole(hole);

        Assert.Equal("value", def.Name);
        Assert.Contains("ReadOnlySpan", def.Type, StringComparison.Ordinal);
    }

    [Fact]
    public void FromHole_TypedHole_ResolvesViaLookup()
    {
        var hole = new Hole { Name = "count", Type = "timespan" };
        var def = ParameterDefinition.FromHole(hole);

        Assert.Equal("count", def.Name);
        Assert.Equal("global::System.TimeSpan", def.Type);
    }

    [Fact]
    public void FromHole_UnknownType_PassedThrough()
    {
        var hole = new Hole { Name = "custom", Type = "MyCustomType" };
        var def = ParameterDefinition.FromHole(hole);

        Assert.Equal("custom", def.Name);
        Assert.Equal("MyCustomType", def.Type);
    }
}
