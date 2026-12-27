// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// Checks character-based JSON values and dictionary keys.
/// </summary>
public class JsonSpanSerializableValueConverterTests
{
    [Fact]
    public void Write_DoesNotSilentlyDropAValueWhenTheBufferIsEmpty()
    {
        var value = (ZeroCapacityValue)1;
        Assert.Throws<FormatException>(() => JsonSerializer.Serialize(value));
        Assert.Throws<FormatException>(() => JsonSerializer.Serialize(new Dictionary<ZeroCapacityValue, int> { [value] = 1 }));
    }

    [Fact]
    public void Write_RejectsAnUnpairedSurrogateInAValueOrKey()
    {
        var invalid = new Label("a\ud800");
        var replacement = new Label("a\ufffd");
        var counts = new Dictionary<Label, int> { [invalid] = 1, [replacement] = 2 };

        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(invalid));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(counts));
        Assert.Equal(replacement, JsonSerializer.Deserialize<Label>(JsonSerializer.Serialize(replacement)));
    }

    [Theory]
    [InlineData("a label")]
    [InlineData("м'якість текст")]
    [InlineData("Wohltätigkeitsorganisationen")]
    public void SerializeDeserialize(string value)
    {
        var label = new Label(value);

        foreach (var options in Encoders)
        {
            var json = JsonSerializer.Serialize(label, options);
            Assert.Equal(label, JsonSerializer.Deserialize<Label>(json, options));
        }
    }

    /// <summary>
    /// A value at the character limit whose every character costs more than one byte on the wire.
    /// </summary>
    [Fact]
    public void Deserialize_AtCharLimit_MultiByteCharacters()
    {
        // Cyrillic: two UTF-8 bytes each, so twice the limit in raw bytes.
        var label = new Label(new string('\u0430', Label.MaxLength));

        foreach (var options in Encoders)
        {
            var json = JsonSerializer.Serialize(label, options);
            Assert.Equal(label, JsonSerializer.Deserialize<Label>(json, options));
        }
    }

    [Fact]
    public void Deserialize_UnescapedThreeByteCharactersAtLimit()
    {
        var text = new string('\u4e2d', Label.MaxLength);
        var json = Encoding.UTF8.GetBytes($"\"{text}\"");
        Assert.Equal(new Label(text), JsonSerializer.Deserialize<Label>(json));
    }

    /// <summary>
    /// A value at the character limit with every character escaped - six raw bytes each, the most a
    /// single character can occupy, and so the widest gap the read has to tolerate.
    /// </summary>
    [Fact]
    public void Deserialize_AtCharLimit_EveryCharacterEscaped()
    {
        var value = new string('\u0430', Label.MaxLength);
        var json = $"\"{string.Concat(Enumerable.Repeat("\\u0430", Label.MaxLength))}\"";

        // Six raw bytes a character: the most an escape can cost, and so exactly the read guard's bound.
        Assert.Equal(Label.MaxLength * 6, Encoding.UTF8.GetByteCount(json) - 2);

        Assert.Equal(new Label(value), JsonSerializer.Deserialize<Label>(json, TestJsonOptions.UnicodeRangesAll));
    }

    [Fact]
    public void Deserialize_ThrowsWhenValueExceedsCharLimit()
    {
        var json = $"\"{new string('a', Label.MaxLength + 1)}\"";

        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Label>(json, TestJsonOptions.UnicodeRangesAll));
    }

    [Fact]
    public void Deserialize_ThrowsWhenEscapedValueExceedsCharLimit()
    {
        var json = $"\"{string.Concat(Enumerable.Repeat("\\u0430", Label.MaxLength + 1))}\"";

        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Label>(json, TestJsonOptions.UnicodeRangesAll));
    }

    [Theory]
    [InlineData("a \"label\"")]
    [InlineData("м'якість")]
    [InlineData("a\U0001F600")]
    public void PropertyName_RoundTrips(string value)
    {
        var counts = new Dictionary<Label, int> { [new Label(value)] = 1, [new Label(new string('\u4e2d', Label.MaxLength))] = 2 };

        foreach (var options in Encoders)
        {
            var json = JsonSerializer.Serialize(counts, options);
            Assert.Equal(counts, JsonSerializer.Deserialize<Dictionary<Label, int>>(json, options));
        }
    }

    [Theory]
    [InlineData("a")]
    [InlineData(" ab")]
    [InlineData("a\\ud83d")]
    public void PropertyName_ThrowsWhenItIsNotValid(string name)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Label, int>>($"{{\"{name}\":1}}"));
    }

    [Fact]
    public void PropertyName_ThrowsWhenItExceedsCharLimit()
    {
        foreach (var letter in new[] { "a", "\\u0430" })
        {
            var json = $"{{\"{string.Concat(Enumerable.Repeat(letter, Label.MaxLength + 1))}\":1}}";
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Label, int>>(json));
        }
    }

    private static JsonSerializerOptions[] Encoders =>
        [TestJsonOptions.UnicodeRangesAll, TestJsonOptions.RelaxedJsonEscaping];
}

[EquatableValue(Json = ValueJson.String)]
internal readonly partial struct ZeroCapacityValue : IEquatableValue<ZeroCapacityValue, int>
{
    public static int MaxSerializedCharLength => 0;

    public static bool IsValidValue(int value) => true;
}
