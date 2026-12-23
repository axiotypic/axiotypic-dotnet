// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Language.Annotations;

// JSON would replace half of a surrogate pair with U+FFFD. An attribute cannot hold a half, so the tests make them.
public class SurrogatePairTests
{
    private const string Emoji = "\U0001F600";
    private const string Message = "The text contains half of a surrogate pair.";

    private static readonly string[] s_halves =
        [Emoji[..1], Emoji[1..], "a" + Emoji[..1], Emoji[1..] + "a", Emoji[1..] + Emoji[..1], Emoji + Emoji[..1]];

    [Fact]
    public void TokenTextRefusesHalfAPair()
    {
        foreach (var half in s_halves)
        {
            Assert.False(TokenText.IsValidValue(half));
            Assert.False(TokenText.TryParse(half, CultureInfo.InvariantCulture, out _));
            AssertRefused(() => new TokenText(half));
            AssertRefused(() => new TokenText(half.AsMemory()));
            AssertRefused(() => (TokenText)half);
        }
    }

    [Fact]
    public void AnAttributeRefusesHalfAPair()
    {
        foreach (var half in s_halves)
        {
            Assert.False(AttributeValue.TryParse(half, CultureInfo.InvariantCulture, out _));
            Assert.False(AttributeValue.TryParse("Gloss=a," + half, CultureInfo.InvariantCulture, out _));
            Assert.False(ReadOnlyAttributeValueCollection.TryParse("A=b|Gloss=" + half, CultureInfo.InvariantCulture, out _));
            AssertRefused(() => new AttributeValue(half, ["a"]));
            AssertRefused(() => new AttributeValue("Gloss", ["a", half]));
        }
    }

    [Fact]
    public void ASentenceAndADocumentRefuseHalfAPair()
    {
        var sentence = Sentence.FromConllu("");
        var document = new Document { Sentences = [sentence] };

        foreach (var half in s_halves)
        {
            AssertRefused(() => sentence with { Text = half });
            AssertRefused(() => sentence with { Id = half });
            AssertRefused(() => sentence with { DocumentId = half });
            AssertRefused(() => sentence with { Comments = ["# a", "# " + half] });
            AssertRefused(() => document with { Id = half });
        }
    }

    [Fact]
    public void FromConlluSaysWhereHalfAPairIs()
    {
        foreach (var half in s_halves)
        {
            AssertMessage("Line 1: The text contains half of a surrogate pair.", $"# text = {half}\n{Row()}");
            AssertMessage("Line 1: The text contains half of a surrogate pair.", $"# sent_id = {half}\n{Row()}");
            AssertMessage("Line 2: The text contains half of a surrogate pair.", $"# sent_id = 1\n# {half}\n{Row()}");
            AssertMessage("Line 1: FORM contains half of a surrogate pair.", Row(form: half));
            AssertMessage("Line 1: LEMMA contains half of a surrogate pair.", Row(lemma: half));
            AssertMessage("Line 1: XPOS contains half of a surrogate pair.", Row(xpos: half));
            AssertMessage("Line 1: MISC contains half of a surrogate pair.", Row(misc: "Gloss=" + half));
            AssertMessage(
                "Line 1: FORM contains half of a surrogate pair.",
                $"1-2\t{half}\t_\t_\t_\t_\t_\t_\t_\t_\n{Row()}\n{Row("2")}");
        }

        static void AssertMessage(string message, string conllu)
        {
            Assert.Equal(message, Assert.Throws<FormatException>(() => Sentence.FromConllu(conllu)).Message);
        }
    }

    [Fact]
    public void AWholePairRoundTripsInEveryField()
    {
        var sentence = Sentence.FromConllu(
            $"# sent_id = {Emoji}\n# text = {Emoji}\n# {Emoji}\n{Row(form: Emoji, lemma: Emoji, xpos: Emoji, misc: $"{Emoji}={Emoji}")}\n\n")
            with
        { DocumentId = Emoji };
        var document = new Document { Id = Emoji, Sentences = [sentence] };

        Assert.Equal(sentence with { DocumentId = null }, Sentence.FromConllu(sentence.ToString()));
        Assert.Equal(document, JsonSerializer.Deserialize<Document>(JsonSerializer.Serialize(document)));
    }

    private static string Row(string id = "1", string form = "a", string lemma = "a", string xpos = "_", string misc = "_")
    {
        return $"{id}\t{form}\t{lemma}\tNOUN\t{xpos}\t_\t_\t_\t_\t{misc}";
    }

    private static void AssertRefused(Func<object> create)
    {
        Assert.StartsWith(Message, Assert.ThrowsAny<ArgumentException>(create).Message, StringComparison.Ordinal);
    }
}
