// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Collections.Generic;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore.Tests;

public sealed class ValueConverterTests
{
    [Theory]
    [InlineData("1")]
    [InlineData("3-5")]
    [InlineData("4.1")]
    public void TokenIndexPreservesItsKind(string text)
    {
        AssertStored(TokenIndexToStringConverter.Default, TokenIndex.ParseInvariant(text), text);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("3-2")]
    [InlineData("1.0")]
    public void InvalidStoredTokenIndexFails(string text)
    {
        Assert.Throws<FormatException>(() => TokenIndexToStringConverter.Default.ConvertFromProvider(text));
    }

    [Fact]
    public void TokenTextPreservesUnicodeAndWhitespace()
    {
        const string text = " café 東京 ";
        AssertStored(TokenTextToStringConverter.Default, new TokenText(text), text);
    }

    [Fact]
    public void TagsPreserveCaseAndRelationSubtype()
    {
        AssertStored(PosTagToStringConverter.Default, new PosTag("NN"), "NN");
        AssertStored(PosTagToStringConverter.Default, new PosTag("n,名詞,人,姓氏"), "n,名詞,人,姓氏");
        AssertStored(TreebankPosTagToStringConverter.Default, new TreebankPosTag("VBD"), "VBD");
        AssertStored(UniversalPosTagToStringConverter.Default, new UniversalPosTag("VERB"), "VERB");
        AssertStored(UniversalRelationTagToStringConverter.Default, UniversalRelationTag.ParseInvariant("nmod:gen"), "nmod:gen");
    }

    [Fact]
    public void InvalidStoredTextFails()
    {
        ValueConverter[] converters =
        [
            PosTagToStringConverter.Default,
            TokenTextToStringConverter.Default,
            TreebankPosTagToStringConverter.Default,
            UniversalPosTagToStringConverter.Default,
            UniversalRelationTagToStringConverter.Default,
        ];

        Assert.All(converters, converter =>
        {
            Assert.Throws<FormatException>(() => converter.ConvertFromProvider(string.Empty));
            Assert.Throws<FormatException>(() => converter.ConvertFromProvider(new string('x', 2000)));
        });
    }

    [Fact]
    public void ADefaultThatCouldNotBeReadIsNotStored()
    {
        AssertNotStored(TokenIndexToStringConverter.Default, TokenIndexToStringConverter.ConvertTo);
        AssertNotStored(TokenTextToStringConverter.Default, TokenTextToStringConverter.ConvertTo);
        AssertNotStored(PosTagToStringConverter.Default, PosTagToStringConverter.ConvertTo);
        AssertNotStored(TreebankPosTagToStringConverter.Default, TreebankPosTagToStringConverter.ConvertTo);
        AssertNotStored(UniversalPosTagToStringConverter.Default, UniversalPosTagToStringConverter.ConvertTo);
        AssertNotStored(UniversalRelationTagToStringConverter.Default, UniversalRelationTagToStringConverter.ConvertTo);
    }

    private static void AssertNotStored<T>(ValueConverter<T, string> converter, Func<T, string> convertTo)
        where T : struct
    {
        var exception = Assert.Throws<InvalidOperationException>(() => converter.ConvertToProvider(default(T)));
        Assert.Contains($"uninitialized {typeof(T).Name},", exception.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => convertTo(default));
    }

    [Fact]
    public void StoredTextWithHalfOfASurrogatePairFails()
    {
        const string half = "a\uD83D";

        Assert.Throws<FormatException>(() => PosTagToStringConverter.Default.ConvertFromProvider(half));
        Assert.Throws<FormatException>(() => TokenTextToStringConverter.Default.ConvertFromProvider(half));
        Assert.Throws<FormatException>(
            () => ReadOnlyAttributeValueCollectionToStringConverter.Default.ConvertFromProvider("Gloss=" + half));
    }

    [Theory]
    [InlineData("Gloss=a,b|SpaceAfter=No")]
    [InlineData("start_char=0|Gloss=|Compound")]
    public void AttributeValuesPreserveCommasAndFieldSeparators(string text)
    {
        AssertStored(ReadOnlyAttributeValueCollectionToStringConverter.Default, ReadOnlyAttributeValueCollection.ParseInvariant(text), text);
    }

    [Fact]
    public void LayeredFeaturesKeepSeparateKeys()
    {
        const string text = "Number=Sing|Number[psor]=Plur";
        AssertStored(ReadOnlyWordFeatureValueCollectionToStringConverter.Default, ReadOnlyWordFeatureValueCollection.ParseInvariant(text), text);
    }

    [Fact]
    public void EmptyCollectionsUseEmptyStrings()
    {
        AssertStored(ReadOnlyAttributeValueCollectionToStringConverter.Default, ReadOnlyAttributeValueCollection.Empty, string.Empty);
        AssertStored(ReadOnlyWordFeatureValueCollectionToStringConverter.Default, ReadOnlyWordFeatureValueCollection.Empty, string.Empty);
    }

    [Fact]
    public void SentenceSnapshotCopiesCommentsAndSharesImmutableTokens()
    {
        var comments = new List<string> { "# text = Birds" };
        var sentence = new Sentence
        {
            Text = "Birds",
            Tokens = [Token.ParseInvariant("1\tBirds\tbird\tNOUN\tNNS\tNumber[psor]=Plur\t0\troot\t_\tSpaceAfter=No")],
            Comments = new CommentView(comments)
        };
        var originalWord = sentence.Words[0];
        var comparer = SentenceToJsonStringConverter.Comparer;
        var snapshot = comparer.Snapshot(sentence);

        Assert.True(comparer.Equals(sentence, snapshot));
        Assert.Equal(comparer.GetHashCode(sentence), comparer.GetHashCode(snapshot));
        Assert.Same(sentence.Tokens, snapshot.Tokens);
        Assert.Same(originalWord, snapshot.Words[0]);
        Assert.Same(Assert.Single(sentence.Tokens[0].Attributes), Assert.Single(snapshot.Tokens[0].Attributes));
        Assert.Same(Assert.Single(originalWord.Attributes), Assert.Single(snapshot.Words[0].Attributes));
        Assert.Same(Assert.Single(originalWord.Features), Assert.Single(snapshot.Words[0].Features));

        comments.Add("# extra comment");
        Assert.False(comparer.Equals(sentence, snapshot));
        Assert.Single(snapshot.Comments);

        // A single CoNLL-U row gives the token and its word the same attribute collection.
        Assert.Throws<NotSupportedException>(((ICollection<AttributeValue>)sentence.Tokens[0].Attributes).Clear);
        Assert.Throws<NotSupportedException>(((ICollection<WordFeature>)originalWord.Features).Clear);
        Assert.Equal("SpaceAfter=No", snapshot.Tokens[0].Attributes.ToString());
        Assert.Equal("SpaceAfter=No", snapshot.Words[0].Attributes.ToString());
        Assert.Equal("Number[psor]=Plur", snapshot.Words[0].Features.ToString());
    }

    [Fact]
    public void ASentenceWithHalfOfASurrogatePairInAnAddedCommentIsNotStored()
    {
        var comments = new List<string> { "# a" };
        var sentence = new Sentence { Text = "a", Tokens = [], Comments = new CommentView(comments) };
        comments.Add("# \uD83D");

        Assert.Throws<FormatException>(() => SentenceToJsonStringConverter.Default.ConvertToProvider(sentence));
    }

    private sealed class CommentView(List<string> comments) : ReadOnlyValueCollection<string>(comments, CollectionOwnership.Transfer);

    private sealed record EditableWord : Word
    {
        public int Revision { get; set; }
    }

    private sealed record EditableToken : Token
    {
        public int Revision { get; set; }
    }

    [Fact]
    public void SentenceSnapshotCopiesDerivedWordsInOrdinaryTokens()
    {
        var word = new EditableWord { Index = 1, Form = (TokenText)"a", Pos = UniversalPosTag.Noun };
        var token = new Token { Text = word.Form, Words = [word] };
        var sentence = new Sentence { Text = "a", Tokens = [token], Comments = [] };

        var snapshot = SentenceToJsonStringConverter.Snapshot(sentence);
        word.Revision++;

        Assert.Equal(0, Assert.IsType<EditableWord>(snapshot.Words[0]).Revision);
        Assert.NotEqual(sentence, snapshot);
    }

    [Fact]
    public void SentenceSnapshotCopiesDerivedTokens()
    {
        var token = new EditableToken { Text = (TokenText)"b" };
        var sentence = new Sentence { Text = "b", Tokens = [token], Comments = [] };

        var snapshot = SentenceToJsonStringConverter.Snapshot(sentence);
        token.Revision++;

        Assert.Equal(0, Assert.IsType<EditableToken>(snapshot.Tokens[0]).Revision);
        Assert.NotEqual(sentence, snapshot);
    }

    [Fact]
    public void EmptyColumnsReturnSeparateCollectionsAcrossRows()
    {
        Assert.NotSame(ReadOnlyAttributeValueCollectionToStringConverter.ConvertFrom(string.Empty),
            ReadOnlyAttributeValueCollectionToStringConverter.ConvertFrom(string.Empty));
        Assert.NotSame(ReadOnlyWordFeatureValueCollectionToStringConverter.ConvertFrom(string.Empty),
            ReadOnlyWordFeatureValueCollectionToStringConverter.ConvertFrom(string.Empty));
    }

    [Fact]
    public void SentenceMatchesStoredJsonIncludingEscapingAndNulls()
    {
        var sentence = new Sentence
        {
            Text = "Café & <tea>",
            Tokens = [Token.ParseInvariant("1\tCafé\tcafé\tNOUN\tNN\tNumber=Sing\t0\troot\t_\tSpaceAfter=No")],
            Comments = ["# text = Café & <tea>"]
        };

        const string json = """
            {"index":1,"sent_id":null,"doc_id":null,"language":null,"text":"Café & <tea>","tokens":[{"id":"1","text":"Café","misc":["SpaceAfter=No"],"words":[{"id":1,"form":"Café","lemma":"café","upos":"NOUN","xpos":"NN","feats":["Number=Sing"],"head":0,"deprel":"root","misc":["SpaceAfter=No"]}]}],"comments":["# text = Café & <tea>"]}
            """;

        var converter = SentenceToJsonStringConverter.Default;
        Assert.Equal(json, converter.ConvertToProvider(sentence));
        var restored = Assert.IsType<Sentence>(converter.ConvertFromProvider(json));
        Assert.Equal(sentence.Text, restored.Text);
        Assert.Equal(sentence.GetRepeatableHashCode(), restored.GetRepeatableHashCode());
        Assert.Equal(json, converter.ConvertToProvider(restored));
    }

    [Fact]
    public void SentenceConverterDistinguishesDatabaseNullFromMissingInput()
    {
        var converter = SentenceToJsonStringConverter.Default;
        Assert.Null(converter.ConvertToProvider(null));
        Assert.Null(converter.ConvertFromProvider(null));
        Assert.Throws<ArgumentNullException>(() => SentenceToJsonStringConverter.ConvertTo(null!));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("invalid")]
    public void MissingOrMalformedStoredSentenceFails(string json)
    {
        Assert.Throws<JsonException>(() => SentenceToJsonStringConverter.Default.ConvertFromProvider(json));
    }

    private static void AssertStored<T>(ValueConverter<T, string> converter, T value, string text)
    {
        Assert.Equal(text, converter.ConvertToProvider(value));
        Assert.Equal(value, Assert.IsType<T>(converter.ConvertFromProvider(text)));
        Assert.Null(converter.ConvertToProvider(null));
        Assert.Null(converter.ConvertFromProvider(null));
    }
}
