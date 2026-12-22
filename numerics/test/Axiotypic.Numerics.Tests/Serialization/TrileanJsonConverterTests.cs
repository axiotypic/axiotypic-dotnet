// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

public class TrileanJsonConverterTests
{
    [Theory]
    [InlineData(true, "true")]
    [InlineData(false, "false")]
    [InlineData(null, "null")]
    public void Value_RoundTripsAsTrueFalseOrNull(bool? value, string json)
    {
        Trilean trilean = value;

        foreach (var options in new[] { JsonSerializerOptions.Default, NumericsJsonSharedOptions.SourceGenerated })
        {
            Assert.Equal(json, JsonSerializer.Serialize(trilean, options));
            Assert.Equal(trilean, JsonSerializer.Deserialize<Trilean>(json, options));
        }
    }

    [Fact]
    public void Property_RoundTripsItsValue()
    {
        var answers = new Answers(Trilean.True, Trilean.Na, Trilean.False);
        const string json = """{"First":true,"Second":null,"Third":false}""";

        Assert.Equal(json, JsonSerializer.Serialize(answers));
        Assert.Equal(answers, JsonSerializer.Deserialize<Answers>(json));
    }

    [Fact]
    public void ANullableProperty_ReadsNaAsNull()
    {
        var json = JsonSerializer.Serialize(new Answers(Trilean.True, Trilean.True, Trilean.Na));

        Assert.EndsWith("\"Third\":null}", json, StringComparison.Ordinal);
        Assert.Null(JsonSerializer.Deserialize<Answers>(json)!.Third);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("\"True\"")]
    [InlineData("[true]")]
    [InlineData("{\"IsNa\":false,\"IsTrue\":true,\"IsFalse\":false}")]
    public void AnythingElse_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Trilean>(json));
    }

    private sealed record Answers(Trilean First, Trilean Second, Trilean? Third);
}
