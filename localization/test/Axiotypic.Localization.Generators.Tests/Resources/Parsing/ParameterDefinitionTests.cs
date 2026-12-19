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
    public void Equals_NullableOverload_IgnoresType()
    {
        var a = new ParameterDefinition("name", "string");
        ParameterDefinition? b = new ParameterDefinition("name", "int");

        Assert.True(a.Equals(b));
    }

    [Fact]
    public void Equals_NullableOverload_DifferentName_False()
    {
        var a = new ParameterDefinition("name1", "string");
        ParameterDefinition? b = new ParameterDefinition("name2", "string");

        Assert.False(a.Equals(b));
    }

    [Fact]
    public void Equals_NullableOverload_NullOther_False()
    {
        var a = new ParameterDefinition("name", "string");
        Assert.False(a.Equals(null));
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
        var hole = new Hole { Index = 0, Length = 3, Name = "value", Type = null };
        var def = ParameterDefinition.FromHole(hole);

        Assert.Equal("value", def.Name);
        Assert.Contains("ReadOnlySpan", def.Type, StringComparison.Ordinal);
    }

    [Fact]
    public void FromHole_TypedHole_ResolvesViaLookup()
    {
        var hole = new Hole { Index = 0, Length = 3, Name = "count", Type = "int" };
        var def = ParameterDefinition.FromHole(hole);

        Assert.Equal("count", def.Name);
        Assert.NotNull(def.Type);
    }

    [Fact]
    public void FromHole_UnknownType_PassedThrough()
    {
        var hole = new Hole { Index = 0, Length = 3, Name = "custom", Type = "MyCustomType" };
        var def = ParameterDefinition.FromHole(hole);

        Assert.Equal("custom", def.Name);
        Assert.Equal("MyCustomType", def.Type);
    }
}
