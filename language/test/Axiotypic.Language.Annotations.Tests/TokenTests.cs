// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations;

public class TokenTests
{
    [Theory]
    [InlineData("1\tHe\the\tPRON\tPRP\tCase=Nom|Gender=Masc|Number=Sing|Person=3|PronType=Prs\t2\tnsubj\t_\t_")]
    [InlineData("3\tbrushing\tbrush\tVERB\tVBG\tAspect=Prog|Tense=Pres|VerbForm=Part\t0\tROOT\t_\t_")]
    [InlineData("4\ta\ta\tDET\tDT\tDefinite=Ind|PronType=Art\t5\tdet\t_\t_")]
    [InlineData("5\tdog\tdog\tNOUN\tNN\tNumber=Sing\t3\tdobj\t_\tSpaceAfter=No")]
    [InlineData("6\t.\t.\tPUNCT\t.\tPunctType=Peri\t3\tpunct\t_\tSpaceAfter=No")]
    [InlineData("2\tate\teat\tVERB\tVBD\tMood=Ind|Number=Sing|Person=3|Tense=Past|VerbForm=Fin\t0\troot\t_\t_")]
    [InlineData("1\tThe\tthe\tDET\tDT\tDefinite=Def|PronType=Art\t2\tdet\t_\t_")]
    [InlineData("2\tcat\tcat\tNOUN\tNN\tNumber=Sing\t4\tnsubj\t_\t_")]
    [InlineData("3\tis\tbe\tAUX\tVBZ\tMood=Ind|Number=Sing|Person=3|Tense=Pres|VerbForm=Fin\t4\taux\t_\t_")]
    [InlineData("4\tdrinking\tdrink\tVERB\tVBG\tTense=Pres|VerbForm=Part\t0\troot\t_\t_")]
    [InlineData("5\tmilk\tmilk\tNOUN\tNN\tNumber=Sing\t4\tobj\t_\t_")]
    [InlineData("6\t.\t.\tPUNCT\t.\t_\t4\tpunct\t_\t_")]
    public void Parse(string value)
    {
        var token = Token.ParseInvariant(value);
        Assert.Equal(Assert.Single(token.Words).Form, token.Text);
    }

    [Fact]
    public void FormatToStringAndParse()
    {
        var token = new Token
        {
            Text = (TokenText)"He",
            Words =
            [
                new()
                {
                    Index = 1,
                    Form = (TokenText)"He",
                    Lemma = (TokenText)"he",
                    Pos = UniversalPosTag.Pronoun,
                    AltPos = TreebankPosTag.PronounPersonal,
                    Features = ReadOnlyWordFeatureValueCollection.ParseInvariant("Case=Nom|Gender=Masc|Number=Sing|Person=3|PronType=Prs"),
                    HeadIndex = 2,
                    Relation = UniversalRelationTag.NominalSubject,
                }
            ]
        };

        var str = token.ToString();

        const string expected = "1\tHe\the\tPRON\tPRP\tCase=Nom|Gender=Masc|Number=Sing|Person=3|PronType=Prs\t2\tnsubj\t_\t_";

        Assert.Equal(expected, str);

        var parsed = Token.Parse(str, CultureInfo.InvariantCulture);

        Assert.Equal(token, parsed);
    }

    [Fact]
    public void SerializeDeserialize()
    {
        var token = new Token
        {
            Text = (TokenText)"He",
            Words =
            [
                new()
                {
                    Index = 1,
                    Form = (TokenText)"He",
                    Lemma = (TokenText)"he",
                    Pos = UniversalPosTag.Pronoun,
                    AltPos = TreebankPosTag.PronounPersonal,
                    Features = ReadOnlyWordFeatureValueCollection.ParseInvariant("Case=Nom|Gender=Masc|Number=Sing|Person=3|PronType=Prs"),
                    HeadIndex = 2,
                    Relation = UniversalRelationTag.NominalSubject,
                }
            ]
        };

        AssertJson.Roundtrip(token);
    }

    [Theory]
    [InlineData("1-3", "1,3")]
    [InlineData("1-3", "1,1,3")]
    [InlineData("1-3", "1,4,3")]
    [InlineData("1-2", "2,1")]
    [InlineData("1-2", "1,2,3")]
    [InlineData("1-2", "2,3")]
    [InlineData("1-2147483647", "1,2147483647")]
    public void RejectsWordRowsThatDoNotMatchTheRange(string range, string ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var header = $"{range}\tab\t_\t_\t_\t_\t_\t_\t_\t_";
        var rows = ids.Split(',').Select(id => $"{id}\ta\ta\tNOUN\t_\t_\t0\troot\t_\t_");
        Assert.False(Token.TryParse(header + "\n" + string.Join('\n', rows), null, out var token));
        Assert.Null(token);
    }

    [Fact]
    public void EmptyNodesBetweenWordsDoNotChangeTheToken()
    {
        const string start = "1-2\tab\t_\t_\t_\t_\t_\t_\t_\t_\n1\ta\ta\tX\t_\t_\t0\troot\t_\t_\n";
        const string nodes = "1.1\t_\t_\t_\t_\t_\t_\t_\t1:dep\t_\n1.2\t_\t_\t_\t_\t_\t_\t_\t1:dep\t_\n";
        const string end = "2\tb\tb\tX\t_\t_\t1\tdep\t_\t_";

        var token = Token.ParseInvariant(start + nodes + end);

        Assert.Equal(start + end, token.ToString());
        Assert.Equal(token, Assert.Single(Sentence.FromConllu(start + nodes + end).Tokens));
        Assert.False(Token.TryParse(start + "1.1\t_\n" + end, null, out _));
        Assert.False(Token.TryParse(start + "2.1\t_\t_\t_\t_\t_\t_\t_\t1:dep\t_\n" + end, null, out _));
        Assert.False(Token.TryParse(start + nodes, null, out _));
        Assert.False(Token.TryParse(nodes + start + end, null, out _));
        Assert.False(Token.TryParse(start + end + "\n" + nodes, null, out _));
        var error = Assert.Throws<FormatException>(() => Token.ParseInvariant(start + nodes + "2\tb"));
        Assert.Contains("Line 5: Expected 10 columns", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SingleRowExposesItsMiscOnBothTokenAndWord()
    {
        const string row = "1\tgo\tgo\tVERB\t_\t_\t0\troot\t_\tSpaceAfter=No";
        var token = Token.ParseInvariant(row);
        Assert.Equal("SpaceAfter=No", Assert.Single(token.Attributes).ToString());
        Assert.Equal(token.Attributes, Assert.Single(token.Words).Attributes);
        Assert.Equal(row, token.ToString());
        Assert.Equal((token with { Attributes = [] }).GetRepeatableHashCode(), token.GetRepeatableHashCode());
        AssertJson.Roundtrip(token);
    }

    [Theory]
    [InlineData("_", "SpaceAfter=No", "SpaceAfter=No")]
    [InlineData("Gloss=old|Lang=en", "Lang=de|Gloss=new", "Lang=de|Gloss=new")]
    [InlineData("A=1|B|C=3", "D|B=2", "D|B=2|A=1|C=3")]
    [InlineData("Lang=it", "", "Lang=it")]
    [InlineData("SpaceAfter=Yes|Lang=it", "SpaceAfter=No|CorrectForm=,", "SpaceAfter=No|CorrectForm=,|Lang=it")]
    public void SingleRowUsesTokenAttributesFirstAndKeepsOtherWordAttributes(
        string wordMisc, string tokenMisc, string expectedMisc)
    {
        const string prefix = "1\tvai\tandare\tVERB\t_\t_\t0\troot\t_\t";
        var word = Word.Parse(prefix + wordMisc, CultureInfo.InvariantCulture);
        var token = new Token
        {
            Text = word.Form,
            Words = [word],
            Attributes = ReadOnlyAttributeValueCollection.ParseInvariant(tokenMisc)
        };

        var expected = prefix + expectedMisc;
        Assert.Equal(expected, token.ToString());
        Span<char> buffer = stackalloc char[expected.Length];
        Assert.True(token.TryFormat(buffer, out var written));
        Assert.Equal(expected, buffer[..written].ToString());
        Assert.False(token.TryFormat(buffer[..^1], out written));
        Assert.Equal(0, written);
        Assert.Equal(prefix + wordMisc, word.ToString());
    }

    [Fact]
    public void FormatMultiwordToStringAndParse()
    {
        var token = new Token
        {
            Text = (TokenText)"cat's",
            Words =
            [
                new()
                {
                    Index = 1,
                    Form = (TokenText)"cat",
                    Lemma = (TokenText)"cat",
                    Pos = UniversalPosTag.Noun,
                    AltPos = TreebankPosTag.NounSingularOrMass,
                    Features = [],
                    HeadIndex = 0,
                    Relation = UniversalRelationTag.PossessiveNominalModifier,
                },
                new()
                {
                    Index = 2,
                    Form = (TokenText)"'s",
                    Lemma = (TokenText)"'s",
                    Pos = UniversalPosTag.Particle,
                    AltPos = TreebankPosTag.PossessiveEnding,
                    Features = [],
                    HeadIndex = 0,
                    Relation = UniversalRelationTag.CaseMarking,
                }
            ]
        };

        var str = token.ToString();

        const string expected =
            "1-2\tcat's\t_\t_\t_\t_\t_\t_\t_\t_\n" +
            "1\tcat\tcat\tNOUN\tNN\t_\t0\tnmod:poss\t_\t_\n" +
            "2\t's\t's\tPART\tPOS\t_\t0\tcase\t_\t_";

        Assert.Equal(expected, str);

        var parsed = Token.Parse(str, CultureInfo.InvariantCulture);

        Assert.Equal(token, parsed);
    }

    [Fact]
    public void FormatMultiwordToString_IncludesTokenAttributes()
    {
        var token = new Token
        {
            Text = (TokenText)"cat's",
            Attributes = ReadOnlyAttributeValueCollection.ParseInvariant("SpaceAfter=No"),
            Words =
            [
                new()
                {
                    Index = 1,
                    Form = (TokenText)"cat",
                    Lemma = (TokenText)"cat",
                    Pos = UniversalPosTag.Noun,
                    AltPos = TreebankPosTag.NounSingularOrMass,
                    Features = [],
                    HeadIndex = 0,
                    Relation = UniversalRelationTag.PossessiveNominalModifier,
                },
                new()
                {
                    Index = 2,
                    Form = (TokenText)"'s",
                    Lemma = (TokenText)"'s",
                    Pos = UniversalPosTag.Particle,
                    AltPos = TreebankPosTag.PossessiveEnding,
                    Features = [],
                    HeadIndex = 0,
                    Relation = UniversalRelationTag.CaseMarking,
                }
            ]
        };

        var str = token.ToString();

        const string expected =
            "1-2\tcat's\t_\t_\t_\t_\t_\t_\t_\tSpaceAfter=No\n" +
            "1\tcat\tcat\tNOUN\tNN\t_\t0\tnmod:poss\t_\t_\n" +
            "2\t's\t's\tPART\tPOS\t_\t0\tcase\t_\t_";

        Assert.Equal(expected, str);

        var parsed = Token.Parse(str, CultureInfo.InvariantCulture);

        Assert.Equal(token, parsed);
    }

    [Fact]
    public void GetRepeatableHashCode_ReturnsExpectedValue()
    {
        var token = new Token
        {
            Text = (TokenText)"cat's",
            Words =
            [
                new()
                {
                    Index = 1,
                    Form = (TokenText)"cat",
                    Lemma = (TokenText)"cat",
                    Pos = UniversalPosTag.Noun,
                    AltPos = TreebankPosTag.NounSingularOrMass,
                    Features = [],
                    HeadIndex = 0,
                    Relation = UniversalRelationTag.PossessiveNominalModifier,
                },
                new()
                {
                    Index = 2,
                    Form = (TokenText)"'s",
                    Lemma = (TokenText)"'s",
                    Pos = UniversalPosTag.Particle,
                    AltPos = TreebankPosTag.PossessiveEnding,
                    Features = [],
                    HeadIndex = 0,
                    Relation = UniversalRelationTag.CaseMarking,
                }
            ]
        };

        Assert.Equal(11141745555698320610u, token.GetRepeatableHashCode());
    }

    [Theory]
    [InlineData("1-2\tcat's\t_\t_\t_\t_\t_\t_\t_\t_\textra\n1\tcat\tcat\tNOUN\tNN\t_\t0\tnmod:poss\t_\t_\n2\t's\t's\tPART\tPOS\t_\t0\tcase\t_\t_")]
    [InlineData("1-2\t\t_\t_\t_\t_\t_\t_\t_\t_\n1\tcat\tcat\tNOUN\tNN\t_\t0\tnmod:poss\t_\t_\n2\t's\t's\tPART\tPOS\t_\t0\tcase\t_\t_")]
    public void TryParse_WithExtraOrEmptyMultiwordColumn_ReturnsFalse(string conllu)
    {
        Assert.False(Token.TryParse(conllu, CultureInfo.InvariantCulture, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1,3")]
    [InlineData("1,1")]
    [InlineData("2,1")]
    public void ToStringRefusesATokenWithoutConsecutiveWords(string ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var token = new Token
        {
            Text = (TokenText)"ab",
            Words =
            [
                .. ids.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(id =>
                    Word.Parse($"{id}\ta\ta\tNOUN\t_\t_\t0\troot\t_\t_", CultureInfo.InvariantCulture))
            ]
        };

        Assert.Throws<FormatException>(() => token.ToString());
        Assert.Throws<FormatException>(() => token.TryFormat(new char[1000], out _));
    }

    [Fact]
    public void ToStringRefusesTextThatDiffersFromTheFormOfItsOnlyWord()
    {
        var token = Token.ParseInvariant("1\tcannot\tcannot\tAUX\t_\t_\t0\troot\t_\t_") with { Text = (TokenText)"Cannot" };

        Assert.Throws<FormatException>(() => token.ToString());
        Assert.Throws<FormatException>(() => token.TryFormat(new char[1000], out _));
        AssertJson.Roundtrip(token);
    }

    [Theory]
    [InlineData("1\tgo\tgo\tVERB\t_\tVerbForm=Inf\t0\troot\t_\tSpaceAfter=No")]
    [InlineData("1-2\tab\t_\t_\t_\t_\t_\t_\t_\t_\n1\ta\ta\tNOUN\t_\t_\t0\troot\t_\t_\n2\tb\tb\tNOUN\t_\t_\t1\tdep\t_\t_")]
    public void ToStringIgnoresTheFormat(string conllu)
    {
        var token = Token.ParseInvariant(conllu);
        Assert.Equal(conllu, token.ToString("D3", CultureInfo.InvariantCulture));
        Assert.EndsWith(token.Words[^1].ToString("D3", CultureInfo.InvariantCulture), conllu, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseNamesTheLineColumnAndValueThatAreNotValid()
    {
        const string conllu =
            "1-2\tab\t_\t_\t_\t_\t_\t_\t_\t_\n1\ta\ta\tNOUN\t_\t_\t0\troot\t_\t_\n2\tb\tb\tNOUM\t_\t_\t1\tdep\t_\t_";
        const string message = "Cannot parse Token. Line 3: UPOS 'NOUM' is not valid.";

        Assert.Equal(message, Assert.Throws<FormatException>(() => Token.ParseInvariant(conllu)).Message);
        Assert.Equal(message, Assert.Throws<FormatException>(() => Token.ParseInvariant(conllu.AsSpan())).Message);
    }

    [Theory]
    [InlineData("1-2\tab\t_\t_\t_\t_\t_\t_\t_\t_\n1\ta\ta\tX\t_\t_\t0\troot\t_\t_\n2\tb\tb\tX\t_\t_\t1\tdep\t_\t_\n3\tc\tc\tX\t_\t_\t1\tdep\t_\t_", "Line 4: ID '3' is not valid.")]
    [InlineData("1-2\tab\t_\t_\t_\t_\t_\t_\t_\t_\n1\ta\ta\tX\t_\t_\t0\troot\t_\t_", "Line 1: ID '1-2' is not valid. Expected word 2.")]
    [InlineData("1\ta\ta\tX\t_\t_\t0\troot\t_\t_\n2\tb\tb\tX\t_\t_\t1\tdep\t_\t_", "Line 2: ID '2' is not valid.")]
    [InlineData("", "Line 1: Expected 10 columns separated by tabs, but found 1.")]
    public void ParseSaysWhichRowDoesNotBelongToTheToken(string conllu, string message)
    {
        Assert.Equal("Cannot parse Token. " + message, Assert.Throws<FormatException>(() => Token.ParseInvariant(conllu)).Message);
    }
}
