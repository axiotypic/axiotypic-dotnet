// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Encodings.Web;
using System.Text.Json;

namespace Axiotypic.Language.Annotations;

public sealed class PosTagTests
{
    [Theory]
    [InlineData("NOUN")]
    [InlineData("VERB")]
    [InlineData("ADJ")]
    public void IsValidUniversalPosTag_recognizes_universal_tags(string value)
    {
        var tag = PosTag.ParseInvariant(value);
        Assert.True(tag.IsValidUniversalPosTag);
    }

    [Theory]
    [InlineData("NN")]
    [InlineData("VBZ")]
    [InlineData("JJ")]
    public void IsValidTreebankTag_recognizes_treebank_tags(string value)
    {
        var tag = PosTag.ParseInvariant(value);
        Assert.True(tag.IsValidTreebankTag);
    }

    [Fact]
    public void ToUniversalPosTag_converts_recognized_tag()
    {
        var tag = PosTag.ParseInvariant("NOUN");
        var upos = tag.ToUniversalPosTag();
        Assert.Equal(UniversalPosTag.Noun, upos);
    }

    [Fact]
    public void ToTreebankPosTag_converts_recognized_tag()
    {
        var tag = PosTag.ParseInvariant("NN");
        var xpos = tag.ToTreebankPosTag();
        Assert.Equal(TreebankPosTag.NounSingularOrMass, xpos);
    }

    [Fact]
    public void Length_returns_character_count()
    {
        var tag = PosTag.ParseInvariant("VERB");
        Assert.Equal(4, tag.Length);
    }

    [Fact]
    public void Serialize_deserialize_roundtrips()
    {
        var tag = PosTag.ParseInvariant("NOUN");
        var json = JsonSerializer.Serialize(tag);
        var deserialized = JsonSerializer.Deserialize<PosTag>(json);
        Assert.Equal(tag, deserialized);
    }

    [Theory]
    [InlineData("NN")]
    [InlineData("PRP$")]
    [InlineData("``")]
    [InlineData("名詞-普通名詞-一般")]
    [InlineData("\U00020000")]
    public void Dictionary_key_roundtrips(string value)
    {
        var counts = new Dictionary<PosTag, int> { [new PosTag(value)] = 1, [new PosTag(new string('詞', 64))] = 2 };
        foreach (var encoder in new[] { JavaScriptEncoder.Default, JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
        {
            var options = new JsonSerializerOptions { Encoder = encoder };
            Assert.Equal(counts, JsonSerializer.Deserialize<Dictionary<PosTag, int>>(JsonSerializer.Serialize(counts, options), options));
        }
    }

    // An attribute cannot hold an unpaired surrogate, so this is not a theory.
    [Fact]
    public void An_unpaired_surrogate_is_not_valid()
    {
        foreach (var value in new[] { "a\uD83D", "\uDE00a", "\uDE00\uD83D" })
        {
            Assert.False(PosTag.TryParse(value, CultureInfo.InvariantCulture, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PosTag(value));
        }
    }

    [Fact]
    public void Explicit_conversion_from_string_preserves_value()
    {
        var tag = (PosTag)"NOUN";
        Assert.Equal("NOUN", tag.ToStringInvariant());
    }

    [Fact]
    public void Repeatable_hash_is_stable_for_equal_values()
    {
        var a = PosTag.ParseInvariant("NOUN");
        var b = PosTag.ParseInvariant("NOUN");
        Assert.Equal(a.GetRepeatableHashCode(), b.GetRepeatableHashCode());
        Assert.Equal(UniversalPosTag.Noun.GetRepeatableHashCode(), a.GetRepeatableHashCode());
        Assert.Equal(new TreebankPosTag("NN").GetRepeatableHashCode(), new PosTag("NN").GetRepeatableHashCode());
    }

    // The Polish Dependency Bank joins a tag and its values, as in "adj:pl:loc:m3:pos".
    [Fact]
    public void Reads_language_specific_tags_of_up_to_64_characters()
    {
        const string row = "1\tnowych\tnowy\tADJ\tadj:pl:loc:m3:pos\t_\t0\troot\t_\t_";
        Assert.Equal(row, Word.Parse(row, CultureInfo.InvariantCulture).ToString());

        var longest = new string('x', 64);
        Assert.Equal(longest, PosTag.ParseInvariant(longest).ToString());
        Assert.False(PosTag.TryParse(longest + "x", CultureInfo.InvariantCulture, out _));
    }

    [Theory]
    [InlineData("動詞-非自立可能-上一段-ア行")]
    [InlineData("n,名詞,人,姓氏")]
    public void Reads_tags_in_any_script(string value)
    {
        var tag = PosTag.ParseInvariant(value);

        Assert.Equal(value, tag.ToString());
        Assert.Equal(tag, new PosTag(value));
        Assert.Equal(tag, JsonSerializer.Deserialize<PosTag>(JsonSerializer.Serialize(tag)));
        Assert.False(tag.IsValidUniversalPosTag);
        Assert.False(tag.IsValidTreebankTag);
        Assert.Throws<ArgumentOutOfRangeException>(() => tag.ToUniversalPosTag());
        Assert.Throws<ArgumentOutOfRangeException>(() => tag.ToTreebankPosTag());

        var longest = new string('詞', PosTag.MaxSerializedCharLength);
        Assert.NotEqual(tag.GetRepeatableHashCode(), PosTag.ParseInvariant(longest).GetRepeatableHashCode());
        Assert.False(PosTag.TryParse(longest + "詞", CultureInfo.InvariantCulture, out _));
    }
}
