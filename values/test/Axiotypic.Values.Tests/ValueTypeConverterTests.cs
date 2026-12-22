// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives;

namespace Axiotypic.Values.Tests;

public class ValueTypeConverterTests
{
    [Fact]
    public void ConvertToString_RespectsTheDisplayFormatOfStringBackedValues()
    {
        var converter = new ValueTypeConverter<MaskedValue, string>();
        var value = new MaskedValue("raw");

        Assert.Equal("***", converter.ConvertToInvariantString(value));
        Assert.Equal("***", converter.ConvertTo(value, typeof(string)));
    }

    private readonly record struct MaskedValue(string Text) : IValue<MaskedValue, string>
    {
        public static int MaxSerializedCharLength => 3;
        public static bool IsValidValue(string value) => value.Length == 3;
        public static string ConvertTo(MaskedValue value) => value.Text;
        public static explicit operator MaskedValue(string value) => new(value);
        public static bool TryFromValue(string value, out MaskedValue result)
        {
            result = new(value);
            return IsValidValue(value);
        }

        public override string ToString() => "***";
        public string ToString(string? format, IFormatProvider? formatProvider) => ToString();
        public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
        {
            charsWritten = ToString().AsSpan().TryCopyTo(destination) ? 3 : 0;
            return charsWritten != 0;
        }
        public static MaskedValue Parse(string s, IFormatProvider? provider) => new(s);
        public static MaskedValue Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => new(s.ToString());
        public static bool TryParse(string? s, IFormatProvider? provider, out MaskedValue result)
            => TryFromValue(s ?? string.Empty, out result);
        public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out MaskedValue result)
            => TryFromValue(s.ToString(), out result);
    }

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
