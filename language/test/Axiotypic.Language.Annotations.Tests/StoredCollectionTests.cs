// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Collections.Generic;
using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

// ReadOnlyValueCollection accepts edits through ICollection, which skip the checks of the type that stores it.
public class StoredCollectionTests
{
    private const string Row = "1\ta\ta\tNOUN\t_\tCase=Acc\t_\t_\t_\tGloss=a";

    [Fact]
    public void AnEmptySentenceRefusesEdits()
    {
        var sentence = Sentence.FromConllu("");
        var token = Token.ParseInvariant(Row);
        Assert.Empty(sentence.Words);

        AssertRefusesEdits(sentence.Tokens, token);
        AssertRefusesEdits(sentence.Comments, "# a");

        Assert.Empty(sentence.Words);
        Assert.Single((sentence with { Tokens = [token] }).Words);
    }

    // An edit to any of these would leave Sentence.Words out of date.
    [Fact]
    public void TokensAndWordsRefuseEdits()
    {
        const string Range = "1-2\tab\t_\t_\t_\t_\t_\t_\t_\t_\n" + Row + "\n2\tb\tb\tNOUN\t_\t_\t_\t_\t_\t_";
        var token = Token.ParseInvariant(Row);
        var parsed = Sentence.FromConllu(Row);
        var multiword = Sentence.FromConllu(Range);

        foreach (var sentence in new[]
        {
            parsed, multiword, parsed with { Tokens = [token, token] }, CopyThroughJson(parsed), CopyThroughJson(multiword),
        })
        {
            var words = sentence.Words.ToArray();

            AssertRefusesEdits(sentence.Tokens, token);
            AssertRefusesEdits(sentence.Words, token.Words[0]);
            Assert.All(sentence.Tokens, t => AssertRefusesEdits(t.Words, token.Words[0]));

            Assert.Equal(words, sentence.Words);
            Assert.Equal(words, sentence.Tokens.SelectMany(t => t.Words));
        }

        AssertRefusesEdits(token.Words, token.Words[0]);
        AssertRefusesEdits(new Token { Text = token.Text }.Words, token.Words[0]);
        Assert.Equal(2, (parsed with { Tokens = [.. parsed.Tokens, token] }).Words.Count);
    }

    [Fact]
    public void AnEditToTheSourceDoesNotChangeASentenceOrAToken()
    {
        var word = Token.ParseInvariant(Row).Words[0];
        var words = new ReadOnlyValueCollection<Word>([word]);
        var token = new Token { Text = word.Form, Words = words };
        var tokens = new ReadOnlyValueCollection<Token>([token]);
        var sentence = new Sentence { Text = "a", Tokens = tokens, Comments = [] };
        Assert.Equal(tokens, sentence.Tokens);
        Assert.Equal(sentence.Tokens, tokens);

        ((ICollection<Word>)words).Clear();
        ((ICollection<Token>)tokens).Clear();

        Assert.Equal([word], token.Words);
        Assert.Equal([token], sentence.Tokens);
        Assert.Equal([word], sentence.Words);
    }

    [Fact]
    public void ACommentAddedInPlaceIsCheckedWhenItIsWritten()
    {
        var sentence = Sentence.FromConllu("# a\n" + Row);
        var comments = (ICollection<string>)sentence.Comments;

        comments.Add("# b");
        Assert.Equal(["# a", "# b"], Sentence.FromConllu(sentence.ToString()).Comments);
        Assert.Equal(sentence, JsonSerializer.Deserialize<Sentence>(JsonSerializer.Serialize(sentence)));

        comments.Add("# \uD800");
        Assert.Throws<FormatException>(() => sentence.ToString());
        Assert.Throws<FormatException>(() => JsonSerializer.Serialize(sentence));
        Assert.Throws<FormatException>(() => JsonSerializer.Serialize(new Document { Sentences = [sentence] }));
    }

    [Fact]
    public void AFeatureAndAnAttributeRefuseEdits()
    {
        var name = new AlphaNumericCode("Case");
        var acc = new AlphaNumericCode("Acc");
        IEnumerable<AlphaNumericCode> codes = new List<AlphaNumericCode> { acc };
        IEnumerable<CharSequence> texts = new List<CharSequence> { "a" };

        foreach (var feature in new[] { WordFeature.ParseInvariant("Case=Acc"), new(name, [acc]), new(name, null, codes) })
        {
            AssertRefusesEdits(feature.Values, default);
            Assert.Equal("Case=Acc", feature.ToString());
        }

        foreach (var attribute in new[] { AttributeValue.ParseInvariant("Gloss=a"), new("Gloss", ["a"]), new("Gloss", texts) })
        {
            AssertRefusesEdits(attribute.Values, "\uD800");
            Assert.Equal("Gloss=a", attribute.ToString());
        }

        AssertRefusesEdits(AttributeValue.ParseInvariant("Flag").Values, "a");
    }

    [Fact]
    public void AnEditToTheSourceDoesNotChangeAFeatureOrAnAttribute()
    {
        var codes = new ReadOnlyValueCollection<AlphaNumericCode>([new("Acc")]);
        var texts = new ReadOnlyValueCollection<CharSequence>(["a"]);
        var feature = new WordFeature(new("Case"), codes);
        var attribute = new AttributeValue("Gloss", texts);

        ((ICollection<AlphaNumericCode>)codes).Clear();
        ((ICollection<CharSequence>)texts).Add("b|c");

        Assert.Equal("Case=Acc", feature.ToString());
        Assert.Equal("Gloss=a", attribute.ToString());
    }

    [Fact]
    public void AnEditBehindAReadOnlyViewDoesNotChangeStoredValues()
    {
        var codes = new List<AlphaNumericCode> { new("Acc") };
        var feature = new WordFeature(new("Case"), new ReadOnlyView<AlphaNumericCode>(codes));
        var token = Token.ParseInvariant(Row);
        var tokens = new List<Token> { token };
        var sentence = new Sentence { Text = "a", Tokens = new ReadOnlyView<Token>(tokens), Comments = [] };
        var words = sentence.Words;

        codes.Clear();
        tokens.Clear();

        Assert.Equal("Case=Acc", feature.ToString());
        Assert.Equal([token], sentence.Tokens);
        Assert.Equal(words, sentence.Tokens.SelectMany(t => t.Words));
    }

    [Fact]
    public void NullValueSequencesNameTheParameter()
    {
        var name = new AlphaNumericCode("Case");
        IEnumerable<AlphaNumericCode> codes = null!;
        IEnumerable<CharSequence> texts = null!;

        Assert.Throws<ArgumentNullException>("values", () => new WordFeature(name, codes));
        Assert.Throws<ArgumentNullException>("values", () => new WordFeature(name, null, codes));
        Assert.Throws<ArgumentNullException>("values", () => new AttributeValue("Gloss", texts));
    }

    // The view refuses edits through ICollection<T>, but the owner can still change the list.
    private sealed class ReadOnlyView<T>(List<T> items)
        : ReadOnlyValueCollection<T>(items, noCopy: true), ICollection<T>
    {
        bool ICollection<T>.IsReadOnly => true;
        void ICollection<T>.Add(T item) => throw new NotSupportedException();
        void ICollection<T>.Clear() => throw new NotSupportedException();
        bool ICollection<T>.Remove(T item) => throw new NotSupportedException();
    }

    private static Sentence CopyThroughJson(Sentence sentence)
    {
        return JsonSerializer.Deserialize<Sentence>(JsonSerializer.Serialize(sentence))!;
    }

    private static void AssertRefusesEdits<T>(ReadOnlyValueCollection<T> collection, T item)
    {
        ICollection<T> editable = collection;

        Assert.True(editable.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => editable.Add(item));
        Assert.Throws<NotSupportedException>(editable.Clear);
        Assert.Throws<NotSupportedException>(() => editable.Remove(item));
    }
}
