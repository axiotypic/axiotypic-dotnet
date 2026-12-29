// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

public class WordTests
{
    [Fact]
    public void ToString_WithLargeIndexes_DoesNotUnderestimateBufferLength()
    {
        var word = new Word
        {
            Index = int.MaxValue,
            Form = (TokenText)"word",
            Lemma = (TokenText)"word",
            Pos = UniversalPosTag.Noun,
            HeadIndex = int.MaxValue,
            Relation = UniversalRelationTag.NominalSubject
        };

        var formatted = word.ToString();

        Assert.Equal("2147483647\tword\tword\tNOUN\t_\t_\t2147483647\tnsubj\t_\t_", formatted);
    }

    // German "unser" (our): the determiner is singular, agreeing with its noun, and its possessor is plural.
    [Theory]
    [InlineData("1\tunser\tunser\tDET\t_\tNumber=Sing|Number[psor]=Plur\t2\tdet\t_\t_")]
    [InlineData("1\tunser\tunser\tDET\tPPOSAT\tCase=Nom|Gender=Masc|Number=Sing|Number[psor]=Plur|Person=1|Poss=Yes|PronType=Prs\t2\tdet\t_\t_")]
    public void Parse_WithLayeredFeature_KeepsTheWordsOwnAndThePossessorsNumber(string conllu)
    {
        var word = Word.Parse(conllu, CultureInfo.InvariantCulture);

        Assert.True(word.Features.TryGetValue(UniversalFeatureName.Number, out var own));
        Assert.Equal(UniversalFeatureValues.NumberSingular, own.FirstValue);

        Assert.True(word.Features.TryGetValue(
            new WordFeatureKey(UniversalFeatureName.Number, new AlphaNumericCode("psor")),
            out var possessor));
        Assert.Equal(UniversalFeatureValues.NumberPlural, possessor.FirstValue);

        Assert.Equal(conllu, word.ToString());
    }

    [Fact]
    public void Parse_WithRootRelation_PreservesRootAndRoundTrips()
    {
        const string conllu = "1\tgo\tgo\tVERB\tVB\tVerbForm=Inf\t0\troot\t_\t_";

        var word = Word.Parse(conllu, CultureInfo.InvariantCulture);

        Assert.Equal(UniversalRelationTag.Root, word.Relation);
        Assert.Equal(conllu, word.ToString());
    }

    [Theory]
    [InlineData("1\t\tword\tNOUN\t_\t_\t0\troot\t_\t_")]
    [InlineData("1\tword\tword\tNOUN\t_\t_\t0\troot\t_\t_\textra")]
    [InlineData(" +1 \tword\tword\tNOUN\t_\t_\t0\troot\t_\t_")]
    [InlineData("1\tword\tword\tNOUN\t_\t_\t+0\troot\t_\t_")]
    [InlineData("1\tword\tword\tNOUN\t_\t_\t 0\troot\t_\t_")]
    [InlineData("1\0\tword\tword\tNOUN\t_\t_\t0\troot\t_\t_")]
    [InlineData("1\tword\tword\tNOUN\t_\t_\t0\0\troot\t_\t_")]
    [InlineData("1\two\nrd\tword\tNOUN\t_\t_\t0\troot\t_\t_")]
    [InlineData("1\tword\two\rrd\tNOUN\t_\t_\t0\troot\t_\t_")]
    [InlineData("1\tword\tword\tNOUN\tN\r\nN\t_\t0\troot\t_\t_")]
    [InlineData("1\tword\tword\tNOUN\t_\t_\t0\troot\t0:root\n\t_")]
    public void TryParse_WithMalformedColumns_ReturnsFalse(string conllu)
    {
        Assert.False(Word.TryParse(conllu, CultureInfo.InvariantCulture, out _));
    }

    [Theory]
    [InlineData("1\ta\ta\tX\t_\t\t_\t_\t_\t_")]
    [InlineData("1\ta\ta\tX\t_\t_\t_\t_\t\t_")]
    [InlineData("1\ta\ta\tX\t_\t_\t_\t_\t\t")]
    [InlineData("1\tword\tword\tNOUN\t_\t\t0\troot\t\t")]
    public void Parse_ReadsAnEmptyListColumnAsNoValue(string conllu)
    {
        var word = Word.Parse(conllu, CultureInfo.InvariantCulture);

        Assert.Empty(word.Features);
        Assert.Empty(word.Attributes);
    }

    [Fact]
    public void TryFormat_WhenBufferTooSmall_ZerosCharsWritten()
    {
        var word = Word.Parse("1\tword\tword\tNOUN\t_\t_\t0\troot\t_\t_", CultureInfo.InvariantCulture);
        Span<char> buffer = stackalloc char[6];

        var result = word.TryFormat(buffer, out var charsWritten, default, CultureInfo.InvariantCulture);

        Assert.False(result);
        Assert.Equal(0, charsWritten);
    }

    [Fact]
    public void ReadOnlyAttributeValueCollection_TryParse_RejectsRepeatedKeys()
    {
        Assert.False(ReadOnlyAttributeValueCollection.TryParse("SpaceAfter=No|SpaceAfter=Yes", CultureInfo.InvariantCulture, out _));
        Assert.True(ReadOnlyAttributeValueCollection.TryParse("SpaceAfter=No|Translit=abc", CultureInfo.InvariantCulture, out var parsed));
        Assert.Equal(2, parsed.Count);
    }

    private const string EmptyRow = "1\tword\tword\tNOUN\t_\t_\t0\troot\t_\t_";

    [Fact]
    public void EmptyFeatureAndAttributeCollectionsRejectEdits()
    {
        var token = Token.ParseInvariant(EmptyRow);
        Assert.Throws<NotSupportedException>(() => ((ICollection<WordFeature>)token.Words[0].Features).Add(WordFeature.ParseInvariant("Number=Sing")));
        Assert.Throws<NotSupportedException>(() => ((ICollection<AttributeValue>)token.Attributes).Add(AttributeValue.ParseInvariant("SpaceAfter=No")));

        Assert.Equal(EmptyRow, Token.ParseInvariant(EmptyRow).ToString());

        var word = new Word { Index = 1, Form = (TokenText)"word", Pos = UniversalPosTag.Noun };
        Assert.Empty(word.Features);
        Assert.Empty(word.Attributes);
        Assert.Empty(new Token { Text = word.Form }.Attributes);
    }

    [Fact]
    public void MissingFeaturesAndAttributesUseTheSharedEmptyCollections()
    {
        var token = Token.ParseInvariant(EmptyRow);
        var word = new Word { Index = 1, Form = token.Text, Pos = UniversalPosTag.Noun };

        Assert.Same(ReadOnlyWordFeatureValueCollection.Empty, token.Words[0].Features);
        Assert.Same(ReadOnlyAttributeValueCollection.Empty, token.Attributes);
        Assert.Same(token.Attributes, token.Words[0].Attributes);
        Assert.Same(token.Attributes, word.Attributes);
        Assert.Same(token.Words[0].Features, word.Features);
        Assert.Same(token.Attributes, new Token { Text = word.Form }.Attributes);
    }

    [Fact]
    public void JsonNullCollectionsAreReadAsEmpty()
    {
        const string word = """{"id":1,"form":"word","lemma":"word","upos":"NOUN","head":0,"deprel":"root","feats":null,"misc":null}""";
        Assert.Equal(EmptyRow, JsonSerializer.Deserialize<Word>(word)!.ToString());

        var token = JsonSerializer.Deserialize<Token>("""{"text":"word","words":null,"misc":null}""")!;
        Assert.Empty(token.Words);
        Assert.Empty(token.Attributes);

        var sentence = JsonSerializer.Deserialize<Sentence>("""{"text":"word","tokens":null,"comments":null}""")!;
        Assert.Empty(sentence.Words);
        Assert.Empty(sentence.Comments);

        sentence = JsonSerializer.Deserialize<Sentence>("""{"text":null,"tokens":[],"comments":[]}""")!;
        Assert.Equal("# sent_id = 1\n# text = \n\n", sentence.ToString());

        Assert.Empty(JsonSerializer.Deserialize<Document>("""{"sentences":null}""")!.Sentences);
    }

    [Theory]
    [InlineData("""{"text":"a","tokens":[null],"comments":[]}""")]
    [InlineData("""{"text":"a","tokens":[{"text":"a","words":[null]}],"comments":[]}""")]
    [InlineData("""{"text":"a","tokens":[],"comments":["# a",null]}""")]
    public void JsonCollectionsRefuseNullItems(string sentence)
    {
        Assert.Throws<ArgumentException>(() => JsonSerializer.Deserialize<Sentence>(sentence));
        Assert.Throws<ArgumentException>(() => JsonSerializer.Deserialize<Document>($$"""{"sentences":[{{sentence}}]}"""));
        Assert.Throws<ArgumentException>(() => JsonSerializer.Deserialize<Document>("""{"sentences":[null]}"""));
    }

    [Theory]
    [InlineData("feats", """["Case=Nom","Case=Acc"]""")]
    [InlineData("feats", "[null]")]
    [InlineData("feats", """["Case"]""")]
    [InlineData("feats", "\"Case=Nom\"")]
    [InlineData("misc", """["SpaceAfter=No","SpaceAfter=Yes"]""")]
    [InlineData("misc", "[null]")]
    [InlineData("misc", """["=No"]""")]
    [InlineData("misc", "{}")]
    public void InvalidJsonCollectionsThrowJsonException(string property, string value)
    {
        var json = $$"""{"id":1,"form":"word","upos":"NOUN","{{property}}":{{value}}}""";
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Word>(json));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void IndexMustBePositive(int index)
    {
        var word = Word.Parse(EmptyRow, CultureInfo.InvariantCulture);
        Assert.Throws<ArgumentOutOfRangeException>(() => word with { Index = index });
    }

    [Theory]
    [InlineData("1\tword\tword\tNOUN\t_\t_\tx\troot\t_\t_", "Cannot parse Word. HEAD 'x' is not valid.")]
    [InlineData("1\tword", "Cannot parse Word. Expected 10 columns separated by tabs, but found 2.")]
    [InlineData("", "Cannot parse Word. Expected 10 columns separated by tabs, but found 1.")]
    [InlineData(EmptyRow + "\n", "Cannot parse Word. A word has one row, without a line break.")]
    [InlineData(EmptyRow + "\r\n", "Cannot parse Word. A word has one row, without a line break.")]
    [InlineData(EmptyRow + "\n" + EmptyRow, "Cannot parse Word. A word has one row, without a line break.")]
    [InlineData("1\two\nrd\tword\tNOUN\t_\t_\t0\troot\t_\t_", "Cannot parse Word. A word has one row, without a line break.")]
    public void ParseSaysWhyTheRowIsNotValid(string row, string message)
    {
        Assert.Equal(message, Assert.Throws<FormatException>(() => Word.Parse(row, CultureInfo.InvariantCulture)).Message);
    }
}
