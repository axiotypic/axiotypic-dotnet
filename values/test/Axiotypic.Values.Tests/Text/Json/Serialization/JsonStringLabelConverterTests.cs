// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values.Text.Json.Serialization;

public class JsonStringLabelConverterTests
{
    [Theory]
    [InlineData("12")]
    [InlineData("ab")]
    [InlineData("A longer label with more parts to it")]
    public void SerializeDeserialize(string tagStr)
    {
        var tag = Label.Parse(tagStr, CultureInfo.InvariantCulture);

        var json = JsonSerializer.Serialize(tag, TestJsonOptions.RelaxedJsonEscaping);

        var result = JsonSerializer.Deserialize<Label>(json, TestJsonOptions.RelaxedJsonEscaping);

        Assert.Equal(tag, result);
    }
}
