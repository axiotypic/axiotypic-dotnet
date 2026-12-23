// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Primitives;

namespace Axiotypic.Globalization.Tests;

public sealed class LanguageCode2Tests
{
    [Fact]
    public void EachAssignedLanguageRoundTripsThroughJson()
    {
        Assert.NotEmpty(LanguageCode2.ValueSet);
        foreach (var code in LanguageCode2.ValueSet)
        {
            var text = code.ToString();
            Assert.Equal(code, LanguageCode2.ParseInvariant(text.ToUpperInvariant()));
            var json = JsonSerializer.Serialize(code);
            Assert.Equal($"\"{text}\"", json);
            Assert.Equal(code, JsonSerializer.Deserialize<LanguageCode2>(json));
        }
    }

    // Listed here, apart from the library's own table, so that a wrong or missing code fails.
    private const string AssignedCodes =
        "aa ab ae af ak am an ar as av ay az ba be bg bi bm bn bo br bs ca ce ch co cr cs cu cv cy da de dv " +
        "dz ee el en eo es et eu fa ff fi fj fo fr fy ga gd gl gn gu gv ha he hi ho hr ht hu hy hz ia id ie " +
        "ig ii ik io is it iu ja jv ka kg ki kj kk kl km kn ko kr ks ku kv kw ky la lb lg li ln lo lt lu lv " +
        "mg mh mi mk ml mn mr ms mt my na nb nd ne ng nl nn no nr nv ny oc oj om or os pa pi pl ps pt qu rm " +
        "rn ro ru rw sa sc sd se sg si sk sl sm sn so sq sr ss st su sv sw ta te tg th ti tk tl tn to tr ts " +
        "tt tw ty ug uk ur uz ve vi vo wa wo xh yi yo za zh zu";

    [Fact]
    public void AssignedCodesMatchIso639()
    {
        Assert.Equal(
            AssignedCodes.Split(' '),
            LanguageCode2.ValueSet.Select(code => code.ToString()).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void CanBeAJsonPropertyName()
    {
        var names = new Dictionary<LanguageCode2, string> { [LanguageCode2.English] = "English" };
        var json = JsonSerializer.Serialize(names);
        Assert.Equal("""{"en":"English"}""", json);
        Assert.Equal(names, JsonSerializer.Deserialize<Dictionary<LanguageCode2, string>>(json));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<LanguageCode2, string>>("""{"zz":""}"""));
    }

    [Fact]
    public void NormalizesUpperCaseOnInput()
    {
        var code = LanguageCode2.FromAsciiChar2(new AsciiChar2("EN"));
        Assert.Equal(LanguageCode2.English, code);
        Assert.Equal("en", code.ToString());
        Assert.Equal(code.GetRepeatableHashCode(), LanguageCode2.English.GetRepeatableHashCode());
    }

    [Fact]
    public void Default_ThrowsWhenRead()
    {
        var code = default(LanguageCode2);

        _ = Assert.Throws<InvalidOperationException>(() => code.ToString());
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(code));
        Assert.Equal(default, code);
        Assert.NotEqual(LanguageCode2.English, code);
    }

    [Theory]
    [InlineData("zz")]
    [InlineData("sh")] // Serbo-Croatian, which ISO withdrew
    [InlineData("e1")]
    [InlineData("eng")]
    [InlineData("")]
    public void RejectsInvalidCodes(string text)
    {
        Assert.False(LanguageCode2.TryParse(text, CultureInfo.InvariantCulture, out _));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<LanguageCode2>($"\"{text}\""));
    }
}
