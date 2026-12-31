// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values.Text.Json.Serialization;

public class JsonStringTagConverterTests
{
    private static readonly JsonSerializerOptions s_options = new() { Converters = { JsonStringTagConverter.Default } };

    [Theory]
    [InlineData("12")]
    [InlineData("ab")]
    [InlineData("a-longer-tag-with-more-parts-to-it")]
    public void SerializeDeserialize(string tagStr)
    {
        var tag = Tag.ParseInvariant(tagStr);

        var json = JsonSerializer.Serialize(tag, TestJsonOptions.RelaxedJsonEscaping);

        var result = JsonSerializer.Deserialize<Tag>(json, TestJsonOptions.RelaxedJsonEscaping);

        Assert.Equal(tag, result);
    }

    [Fact]
    public void Added_to_the_options_it_keeps_the_support_for_dictionary_keys()
    {
        var counts = new Dictionary<Tag, int> { [Tag.ParseInvariant("a-tag")] = 1 };

        var json = JsonSerializer.Serialize(counts, s_options);

        Assert.Equal(JsonSerializer.Serialize(counts), json);
        Assert.Equal(counts, JsonSerializer.Deserialize<Dictionary<Tag, int>>(json, s_options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Tag, int>>("""{"not a tag":1}""", s_options));
    }

    [Fact]
    public void Refuses_an_empty_dictionary_key_as_the_default_converter_does()
    {
        var counts = new Dictionary<Tag, int> { [Tag.Empty] = 1 };

        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(counts));
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(counts, s_options));
    }
}
