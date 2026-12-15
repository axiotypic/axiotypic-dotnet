// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.TestValues;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

/// <summary>
/// The test values set <see cref="ValueAttribute.Json"/> in place of the <c>[JsonConverter]</c> attributes they
/// used to declare. <c>SerializableValueTests</c> and the OpenAPI schema tests cover the same types.
/// </summary>
public class ValueJsonTests
{
    public static TheoryData<Type, Type> Converters => new()
    {
        { typeof(AgreementLevel), typeof(JsonInt32ValueConverter<AgreementLevel>) },
        { typeof(BinaryInt32Value), typeof(JsonInt32ValueConverter<BinaryInt32Value>) },
        { typeof(TrafficLight), typeof(JsonSpanSerializableValueConverter<TrafficLight, AsciiString>) },
        { typeof(UInt16Value), typeof(JsonUInt16ValueConverter<UInt16Value>) },
        { typeof(OneBasedIndex), typeof(JsonInt32ValueConverter<OneBasedIndex>) },
    };

    [Theory]
    [MemberData(nameof(Converters))]
    public void Generated_attribute_names_the_converter_that_was_hand_written(Type valueType, Type converterType)
    {
        var attribute = valueType.GetCustomAttribute<JsonConverterAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(converterType, attribute.ConverterType);
    }

    [Fact]
    public void Number_form_round_trips()
    {
        Assert.Equal("1", JsonSerializer.Serialize(AgreementLevel.Agree));
        Assert.Equal("-2", JsonSerializer.Serialize(AgreementLevel.DisagreeStrongly));
        Assert.Equal(AgreementLevel.DisagreeStrongly, JsonSerializer.Deserialize<AgreementLevel>("-2"));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AgreementLevel>("3"));
    }

    [Fact]
    public void String_form_round_trips()
    {
        Assert.Equal("\"amber\"", JsonSerializer.Serialize(TrafficLight.Amber));
        Assert.Equal(TrafficLight.Green, JsonSerializer.Deserialize<TrafficLight>("\"green\""));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<TrafficLight>("\"blue\""));
    }
}
