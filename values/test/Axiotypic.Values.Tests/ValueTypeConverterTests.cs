// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives;

namespace Axiotypic.Values.Tests;

public class ValueTypeConverterTests
{
    [Fact]
    public void CanConvertFrom_OwnType_True()
    {
        var converter = new ValueTypeConverter<Identifier, AsciiString>();
        Assert.True(converter.CanConvertFrom(typeof(Identifier)));
    }

    [Fact]
    public void CanConvertFrom_BaseType_DefaultsToBase()
    {
        var converter = new ValueTypeConverter<Identifier, AsciiString>();
        Assert.False(converter.CanConvertFrom(typeof(double)));
    }

    [Fact]
    public void ConvertFrom_OwnType_PassesThrough()
    {
        var converter = new ValueTypeConverter<Identifier, AsciiString>();
        var id = Identifier.New();

        var result = converter.ConvertFrom(id);
        Assert.Equal(id, result);
    }

    [Fact]
    public void ConvertFrom_UnderlyingType_Converts()
    {
        var converter = new ValueTypeConverter<Identifier, AsciiString>();
        var id = Identifier.New();
        AsciiString underlying = id;

        var result = converter.ConvertFrom(underlying);
        Assert.Equal(id, result);
    }

    [Fact]
    public void ConvertTo_UnderlyingType_RoundTripsThroughGeneratedConverter()
    {
        var converter = System.ComponentModel.TypeDescriptor.GetConverter(typeof(Identifier));
        var id = Identifier.New();

        Assert.True(converter.CanConvertTo(typeof(AsciiString)));
        var underlying = Assert.IsType<AsciiString>(converter.ConvertTo(id, typeof(AsciiString)));
        Assert.Equal((AsciiString)id, underlying);
        Assert.Equal(id, converter.ConvertFrom(underlying));
        Assert.Equal(id.ToString(), converter.ConvertToInvariantString(id));
        Assert.False(converter.CanConvertTo(typeof(double)));
    }
}
