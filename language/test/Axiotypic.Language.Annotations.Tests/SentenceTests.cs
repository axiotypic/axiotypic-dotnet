// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Globalization;

namespace Axiotypic.Language.Annotations;

public class SentenceTests
{
    [Fact]
    public void FormatSentencePreservesTokenRowsAndText()
    {
        var sentence = Sentence.FromConllu("# text = The cat is drinking milk.\n" + TheCatIsDrinkingMilk);
        var formatted = sentence.ToString();
        Assert.Contains("# text = The cat is drinking milk.\n", formatted, StringComparison.Ordinal);
        Assert.Contains(TheCatIsDrinkingMilk, formatted, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatSentence_WithLongText_DoesNotUseFixedBufferLimit()
    {
        var token = Token.ParseInvariant("1\tcat\tcat\tNOUN\tNN\tNumber=Sing\t0\troot\t_\t_");
        var text = new string('a', 3000);
        var sentence = new Sentence
        {
            Text = text,
            Tokens = [token],
            Comments = []
        };

        var formatted = sentence.ToString();

        Assert.Contains("# text = " + text, formatted, StringComparison.Ordinal);
    }

    [Fact]
    public void GetRepeatableHashCode_ReturnsExpectedValue()
    {
        var tokens = TheCatIsDrinkingMilk
            .Split("\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Token.ParseInvariant);

        var sentence = new Sentence
        {
            Text = "He ate a dog.",
            Tokens = [.. tokens],
            Comments = []
        };

        Assert.Equal(10576664561460501131u, sentence.GetRepeatableHashCode());
    }

    private const string TheCatIsDrinkingMilk =
        "1\tThe\tthe\tDET\tDT\tDefinite=Def|PronType=Art\t2\tdet\t_\t_" + "\n" +
        "2\tcat\tcat\tNOUN\tNN\tNumber=Sing\t4\tnsubj\t_\t_" + "\n" +
        "3\tis\tbe\tAUX\tVBZ\tMood=Ind|Number=Sing|Person=3|Tense=Pres|VerbForm=Fin\t4\taux\t_\t_" + "\n" +
        "4\tdrinking\tdrink\tVERB\tVBG\tTense=Pres|VerbForm=Part\t0\troot\t_\t_" + "\n" +
        "5\tmilk\tmilk\tNOUN\tNN\tNumber=Sing\t4\tobj\t_\t_" + "\n" +
        "6\t.\t.\tPUNCT\t.\t_\t4\tpunct\t_\t_" + "\n";

    [Fact]
    public void FromConllu_HeCanSwimAndMustPracticeEveryDay()
    {
        var sentence = Sentence.FromConllu(ExampleSentenceDefinitions.HeCanSwimAndMustPracticeEveryDay);
        Assert.Equal("He can swim and must practice every day, but he might rest tomorrow.", sentence.Text);
        Assert.Equal(15, sentence.Tokens.Count);
    }

    [Fact]
    public void FromConllu_TheDogIsRunningAndTheHorseIsWalking()
    {
        var sentence = Sentence.FromConllu(ExampleSentenceDefinitions.TheDogIsRunningAndTheHorseIsWalking);
        Assert.Equal("The dog is running and the horse is walking, but the snail is crawling and the duck is swimming and the bird is flying.", sentence.Text);
        Assert.Equal(26, sentence.Tokens.Count);
    }

    [Fact]
    public void FromConllu_TheCakeWasEatenByTheChildren()
    {
        var sentence = Sentence.FromConllu(ExampleSentenceDefinitions.TheCakeWasEatenByTheChildren);
        Assert.Equal("The cake was eaten by the children, who were praised by their teacher.", sentence.Text);
        Assert.Equal(15, sentence.Tokens.Count);
    }

    [Fact]
    public void FromConllu_WithMultiwordToken_GroupsRangeAndWords()
    {
        const string conllu =
            "# text = I can't go.\n" +
            "1\tI\tI\tPRON\tPRP\tCase=Nom|Number=Sing|Person=1|PronType=Prs\t4\tnsubj\t_\t_\n" +
            "2-3\tcan't\t_\t_\t_\t_\t_\t_\t_\t_\n" +
            "2\tca\tcan\tAUX\tMD\tVerbForm=Fin\t4\taux\t_\t_\n" +
            "3\tn't\tnot\tPART\tRB\tPolarity=Neg\t4\tadvmod\t_\t_\n" +
            "4\tgo\tgo\tVERB\tVB\tVerbForm=Inf\t0\troot\t_\tSpaceAfter=No\n" +
            "5\t.\t.\tPUNCT\t.\t_\t4\tpunct\t_\t_\n";

        var sentence = Sentence.FromConllu(conllu);

        Assert.Equal("I can't go.", sentence.Text);
        Assert.Equal(4, sentence.Tokens.Count);
        Assert.True(sentence.Tokens[1].IsMultiwordToken);
        Assert.Equal(2, sentence.Tokens[1].Words.Count);
        Assert.Equal(5, sentence.Words.Count);
    }

    [Fact]
    public void Words_AfterReplacingTokens_ReflectsTheNewTokens()
    {
        var sentence = Sentence.FromConllu(ExampleSentenceDefinitions.TheCakeWasEatenByTheChildren);

        Assert.NotEmpty(sentence.Words);

        var replaced = sentence with
        {
            Tokens =
            [
                .. sentence.Tokens.Select(t => t with
                {
                    Words = [.. t.Words.Select(w => w with { Lemma = (TokenText)"replaced" })],
                })
            ],
        };

        Assert.All(replaced.Words, w => Assert.Equal("replaced", w.Lemma?.ToString()));
    }

    [Fact]
    public void Words_ReadTwiceWithoutChange_ReturnsTheSameInstance()
    {
        var sentence = Sentence.FromConllu(ExampleSentenceDefinitions.TheCakeWasEatenByTheChildren);

        Assert.Same(sentence.Words, sentence.Words);
    }

    [Fact]
    public void ConcurrentReadersOfACopySeeOnlyItsOwnWords()
    {
        var original = Sentence.FromConllu(TheCatIsDrinkingMilk);
        var originalWords = original.Words;
        var copy = original with { Tokens = [original.Tokens[1]] };

        Parallel.For(0, 64, _ =>
        {
            var words = copy.Words;
            Assert.Same(originalWords[1], Assert.Single(words));
            Assert.Same(words, copy.Words);
        });

        Assert.Same(originalWords, original.Words);
    }

    [Fact]
    public void FromConllu_WithHugeMultiwordRange_ThrowsFormatExceptionWithoutOverflow()
    {
        const string conllu =
            "# text = overflow\n" +
            "1-2147483647\thuge\t_\t_\t_\t_\t_\t_\t_\t_\n" +
            "1\thuge\thuge\tADJ\tJJ\t_\t0\troot\t_\t_\n";

        _ = Assert.Throws<FormatException>(() => Sentence.FromConllu(conllu));
    }

    [Fact]
    public void TryFormat_WhenBufferTooSmall_ZerosCharsWritten()
    {
        var sentence = Sentence.FromConllu(ExampleSentenceDefinitions.HeCanSwimAndMustPracticeEveryDay);
        Span<char> buffer = stackalloc char[12];

        var ok = sentence.TryFormat(buffer, out var charsWritten, default, CultureInfo.InvariantCulture);

        Assert.False(ok);
        Assert.Equal(0, charsWritten);
    }

    [Fact]
    public void TryFormatNeedsABufferForTheWholeSentence()
    {
        var sentence = Sentence.FromConllu(Lines(
            "# sent_id = s1", "# lang = en", "# text = ab c", "# note",
            "1-2\tab\t_\t_\t_\t_\t_\t_\t_\tSpaceAfter=Yes", Row("1", "a"), Row("2", "b"),
            "3\tc\tc\tNOUN\tNN\tCase=Nom|Number=Sing\t1\tnmod:poss\t_\tA=1|B"));
        var expected = sentence.ToString();

        for (var length = 0; length < expected.Length; length++)
        {
            Assert.False(sentence.TryFormat(new char[length], out var written, default, null));
            Assert.Equal(0, written);
        }

        var buffer = new char[expected.Length];
        Assert.True(sentence.TryFormat(buffer, out var charsWritten, default, null));
        Assert.Equal(expected, new string(buffer, 0, charsWritten));
    }

    [Fact]
    public void Sentence_EqualsAndGetHashCode_RemainStableAfterAccessingWords()
    {
        var s1 = Sentence.FromConllu(ExampleSentenceDefinitions.TheCakeWasEatenByTheChildren);
        var s2 = Sentence.FromConllu(ExampleSentenceDefinitions.TheCakeWasEatenByTheChildren);

        Assert.Equal(s1, s2);
        var hashBefore = s1.GetHashCode();
        _ = s1.Words;
        var hashAfter = s1.GetHashCode();

        Assert.Equal(hashBefore, hashAfter);
        Assert.Equal(s1, s2);
    }

    [Fact]
    public void ReadOnlyWordFeatureCollection_And_UniversalFeatureValues_RegressionChecks()
    {
        Assert.False(ReadOnlyWordFeatureCollection.TryParse("Number=Sing|Number=Plur", CultureInfo.InvariantCulture, out _));
        Assert.Equal("Fin", UniversalFeatureValues.VerbFormFinite.ToString());
        Assert.Equal("Inf", UniversalFeatureValues.VerbFormInfinitive.ToString());
        Assert.False(Token.TryParse("1-2\tcannot\t_\t_\t_\t_\t_\t_\t_\t_\n1\tcan\tcan\tAUX\tMD\t_\t0\troot\t_\t_", CultureInfo.InvariantCulture, out _));
    }

    // Rows with only the columns that a test needs: ID, FORM and MISC.
    private static string Row(string id, string form, string misc = "_")
    {
        return $"{id}\t{form}\t{form}\tNOUN\t_\t_\t_\t_\t_\t{misc}";
    }

    private static string Lines(params string[] lines)
    {
        return string.Join('\n', lines);
    }

    [Fact]
    public void FromConlluSkipsEmptyNodes()
    {
        const string emptyNode = "\t_\t_\tPRON\t_\t_\t_\t_\t2:nsubj\t_";
        const string range = "2-3\tcan't\t_\t_\t_\t_\t_\t_\t_\t_";

        var sentence = Sentence.FromConllu(Lines(
            "0.1" + emptyNode, Row("1", "I"), "1.1" + emptyNode, range, Row("2", "ca"), "2.1" + emptyNode, Row("3", "n't"),
            "3.1" + emptyNode));

        Assert.Equal(["I", "can't"], sentence.Tokens.Select(t => t.Text.ToString()));
        Assert.Equal([1, 2, 3], sentence.Words.Select(w => w.Index));
        Assert.EndsWith(
            "\n" + Lines(Row("1", "I"), range, Row("2", "ca"), Row("3", "n't")) + "\n\n",
            sentence.ToString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyNodeInARangeMustFollowItsWord()
    {
        const string range = "1-2\tab\t_\t_\t_\t_\t_\t_\t_\t_";
        var node = Row("1.1", "x");
        Assert.Throws<FormatException>(() => Sentence.FromConllu(Lines(range, node, Row("1", "a"), Row("2", "b"))));
        Assert.Throws<FormatException>(() => Sentence.FromConllu(Lines(range, Row("1", "a"), Row("2.1", "x"), Row("2", "b"))));
    }

    [Fact]
    public void FromConlluRefusesAnEmptyNodeWithoutTenColumns()
    {
        Assert.Throws<FormatException>(() => Sentence.FromConllu(Lines(Row("1", "I"), "1.1\t_\t_")));
    }

    [Theory]
    [InlineData("1 1")]
    [InlineData("2")]
    [InlineData("1 3")]
    [InlineData("1 2 1")]
    [InlineData("1-2 1 2 2")]
    [InlineData("1-2 1 2 2-3 2 3")]
    public void FromConlluRefusesWordsThatAreNotNumberedInOrderFromOne(string ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var rows = ids.Split(' ').Select(id => Row(id, "a"));
        Assert.Throws<FormatException>(() => Sentence.FromConllu(string.Join('\n', rows)));
    }

    [Theory]
    [InlineData("# text = Yo")]
    [InlineData("1\tYo\tyo\tINTJ\t_\t_\t0\troot\t_\t_")]
    [InlineData("2\tYo\tyo\tINTJ\t_\t_\t1\tconj\t_\t_")]
    public void FromConlluRefusesASecondSentence(string next)
    {
        Assert.Throws<FormatException>(() => Sentence.FromConllu(Lines("# text = Hi", Row("1", "Hi"), "", next)));
    }

    [Theory]
    [InlineData(0, "x", "ID")]
    [InlineData(1, "", "FORM")]
    [InlineData(2, "", "LEMMA")]
    [InlineData(3, "NOUM", "UPOS")]
    [InlineData(3, "_", "UPOS")]
    [InlineData(4, "", "XPOS")]
    [InlineData(5, "Number", "FEATS")]
    [InlineData(6, "-1", "HEAD")]
    [InlineData(7, "subject", "DEPREL")]
    [InlineData(9, "Entity=a|Entity=b", "MISC")]
    public void FromConlluNamesTheLineColumnAndValueThatAreNotValid(int column, string value, string name)
    {
        var fields = Row("2", "b").Split('\t');
        fields[column] = value;
        var row = string.Join('\t', fields);
        var expected = $"{name} '{value}' is not valid.";

        // Comments, blank lines and skipped rows count as lines.
        const string emptyNode = "1.1\t_\t_\tPRON\t_\t_\t_\t_\t_\t_";
        var exception = Assert.Throws<FormatException>(
            () => Sentence.FromConllu(Lines("", "# text = a b", Row("1", "a"), emptyNode, row, Row("3", "c"))));
        Assert.Equal("Line 5: " + expected, exception.Message);

        exception = Assert.Throws<FormatException>(
            () => Sentence.FromConllu(Lines("1-3\tabc\t_\t_\t_\t_\t_\t_\t_\t_", Row("1", "a"), emptyNode, row, Row("3", "c"))));
        Assert.Equal("Line 4: " + expected, exception.Message);
    }

    [Theory]
    [InlineData("1 a a NOUN _ _ 0 root _ _", "Line 1: Expected 10 columns separated by tabs, but found 1.")]
    [InlineData("1\ta\ta\tNOUN\t_\t_\t0\troot\t_\t_\t_", "Line 1: Expected 10 columns separated by tabs, but found 11.")]
    [InlineData("1\ta\ta\tX\t\t_\t_\t_\t_\t_", "Line 1: XPOS '' is not valid.")]
    [InlineData("\ta\ta\tNOUN\t_\t_\t0\troot\t_\t_", "Line 1: ID '' is not valid.")]
    [InlineData("\t#\t#\tPUNCT\t_\t_\t0\troot\t_\t_", "Line 1: ID '' is not valid.")]
    [InlineData("\t\t\t\t\t\t\t\t\t", "Line 1: ID '' is not valid.")]
    [InlineData("\t\ta\tNOUN\t_\t_\t0\troot\t_\t_", "Line 1: ID '' is not valid.")]
    [InlineData("\t1\ta", "Line 1: Expected 10 columns separated by tabs, but found 3.")]
    [InlineData("1-2\t\t_\t_\t_\t_\t_\t_\t_\t_", "Line 1: FORM '' is not valid.")]
    [InlineData("1-2\tab\t_\t_\t_\t_\t_\t_\t_\t=x", "Line 1: MISC '=x' is not valid.")]
    [InlineData("2\ta\ta\tNOUN\t_\t_\t0\troot\t_\t_", "Line 1: ID '2' is not valid. Expected word 1.")]
    [InlineData("1-2\tab\t_\t_\t_\t_\t_\t_\t_\t_\n2\ta\ta\tNOUN\t_\t_\t0\troot\t_\t_", "Line 2: ID '2' is not valid. Expected word 1.")]
    [InlineData("1-2\tab\t_\t_\t_\t_\t_\t_\t_\t_\n1\ta\ta\tNOUN\t_\t_\t0\troot\t_\t_", "Line 1: ID '1-2' is not valid. Expected word 2.")]
    [InlineData("1\ta\ta\tNOUM\t_\t_\t0\troot\t_\t_\n\n1\ta\ta\tNOUN\t_\t_\tx\troot\t_\t_", "Line 1: UPOS 'NOUM' is not valid.")]
    [InlineData("1\ta\ta\tNOUN\t_\t_\t0\troot\t_\t_\n\n2", "Line 3: A blank line ends a sentence. Parse one sentence at a time.")]
    public void FromConlluSaysWhyARowIsNotValid(string conllu, string message)
    {
        Assert.Equal(message, Assert.Throws<FormatException>(() => Sentence.FromConllu(conllu)).Message);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\u00A0")]
    public void FromConlluIgnoresWhiteSpaceBeforeARow(string space)
    {
        Assert.Single(Sentence.FromConllu(space + "# text = a\n" + space + "\n" + space + Row("1", "a")).Tokens);
    }

    [Fact]
    public void FromConlluAllowsBlankLinesRoundASentence()
    {
        var sentence = Sentence.FromConllu("\r\n\r\n# text = Hi\r\n\r\n" + Row("1", "Hi") + "\r\n\r\n\r\n");
        Assert.Equal("Hi", sentence.Text);
        Assert.Single(sentence.Tokens);
    }

    [Fact]
    public void CommentsAreReadAndWrittenInOrder()
    {
        var sentence = Sentence.FromConllu(Lines(
            "# newdoc id = d1", "# sent_id = d1.s4", "# text = Hallo", "# lang = de", "# text_en = Hello", "#", "# checked",
            Row("1", "Hallo")));

        Assert.Equal("d1.s4", sentence.Id);
        Assert.Equal("de", sentence.Language?.ToString());
        Assert.Equal("Hallo", sentence.Text);
        Assert.Equal(["# newdoc id = d1", "# text_en = Hello", "#", "# checked"], sentence.Comments);

        var written = sentence.ToString();
        Assert.Equal(
            Lines("# sent_id = d1.s4", "# lang = de", "# text = Hallo", "# newdoc id = d1", "# text_en = Hello", "#", "# checked",
                Row("1", "Hallo"), "", ""),
            written);
        Assert.Equal(sentence, Sentence.FromConllu(written));
    }

    [Fact]
    public void ALanguageThatCannotBeReadStaysInTheComments()
    {
        var conllu = Lines("# sent_id = s1", "# text = a", "# lang = not a tag", Row("1", "a"), "", "");
        var sentence = Sentence.FromConllu(conllu);
        Assert.Null(sentence.Language);
        Assert.Equal(["# lang = not a tag"], sentence.Comments);
        Assert.Equal(conllu, sentence.ToString());
    }

    [Fact]
    public void ToStringRefusesAnUninitializedLanguage()
    {
        var sentence = Sentence.FromConllu(Row("1", "a")) with { Language = default(LanguageTag) };

        Assert.Throws<FormatException>(() => sentence.ToString());
        Assert.Throws<FormatException>(() => sentence.TryFormat([], out _, default, null));
    }

    [Fact]
    public void OnlyValidLanguageCommentsSetOrRepeatTheLanguage()
    {
        var sentence = Sentence.FromConllu(Lines(
            "# sent_id = s1", "# lang = not a tag", "# lang = de", "# lang = fr", "# lang = ?", Row("1", "a")));

        Assert.Equal("de", sentence.Language?.ToString());
        Assert.Equal(["# lang = not a tag", "# lang = ?"], sentence.Comments);
        Assert.Equal(sentence, Sentence.FromConllu(sentence.ToString()));
    }

    [Fact]
    public void PropertiesReplaceCommentsWithTheSameName()
    {
        var sentence = new Sentence
        {
            Index = 7,
            Text = "a",
            Language = LanguageTag.EnglishUk,
            Tokens = [Token.ParseInvariant(Row("1", "a"))],
            Comments = ["# sent_id = old", "#text=old", "# LANG = fr", "# note = kept"],
        };

        Assert.Equal(
            Lines("# sent_id = 7", "# lang = en-GB", "# text = a", "# note = kept", Row("1", "a"), "", ""),
            sentence.ToString());
    }

    [Theory]
    [InlineData("#text = Go now.")]
    [InlineData("# text  =  Go now.")]
    [InlineData("#  Text=Go now.")]
    public void FromConlluAllowsOtherSpacingInTheTextComment(string comment)
    {
        var sentence = Sentence.FromConllu(Lines(comment, Row("1", "Go")));
        Assert.Equal("Go now.", sentence.Text);
        Assert.Empty(sentence.Comments);
    }

    [Fact]
    public void FromConlluIgnoresAByteOrderMark()
    {
        Assert.Equal("Hi", Sentence.FromConllu("\uFEFF# text = Hi\n" + Row("1", "Hi")).Text);
        Assert.Equal("Hi", Sentence.FromConllu("\uFEFF" + Row("1", "Hi")).Text);
    }

    [Fact]
    public void WithoutATextCommentTheTokensAreJoinedAsSpaceAfterSays()
    {
        var sentence = Sentence.FromConllu(Lines(
            Row("1", "I"), "2-3\tcan't\t_\t_\t_\t_\t_\t_\t_\tSpaceAfter=No", Row("2", "ca"), Row("3", "n't"), Row("4", ","),
            Row("5", "sorry", "SpaceAfter=No"), Row("6", ".", "SpaceAfter=No")));

        Assert.Equal("I can't, sorry.", sentence.Text);
    }

    // NEL, FF and the Unicode line and paragraph separators can occur inside a field.
    [Theory]
    [InlineData("a\u0085b")]
    [InlineData("a\fb")]
    [InlineData("a\u2028b")]
    [InlineData("a\u2029b")]
    public void OnlyCarriageReturnsAndLineFeedsEndARow(string gloss)
    {
        var row = Row("1", "a", "Gloss=" + gloss);
        Assert.Equal(row, Token.ParseInvariant(row).ToString());

        foreach (var newLine in new[] { "\n", "\r", "\r\n" })
        {
            var sentence = Sentence.FromConllu(string.Join(newLine, "# text = " + gloss, row, Row("2", "b")));
            Assert.Equal(gloss, sentence.Text);
            Assert.Equal(row, sentence.Tokens[0].ToString());
            Assert.Equal(2, sentence.Tokens.Count);

            var multiword = string.Join(newLine, "1-2\tab\t_\t_\t_\t_\t_\t_\t_\t_", row, Row("2", "b"));
            Assert.Equal(2, Token.ParseInvariant(multiword).Words.Count);
        }
    }

    [Theory]
    [InlineData("\t")]
    [InlineData("\r")]
    [InlineData("\n")]
    [InlineData("\n2\tb\tb\tNOUN\t_\t_\t_\t_\t_\t_")]
    public void ToStringRefusesAFieldThatWouldAddAColumnOrARow(string terminator)
    {
        var word = Word.Parse(Row("1", "a"), CultureInfo.InvariantCulture);
        var next = word with { Index = 2 };
        var text = "a" + terminator;
        const string message = "A CoNLL-U field cannot contain a tab or a line break.";

        AssertCannotBeWritten(new Token { Text = (TokenText)text, Words = [word with { Form = (TokenText)text }] }, message);
        AssertCannotBeWritten(new Token { Text = word.Form, Words = [word with { Lemma = (TokenText)text }] }, message);
        AssertCannotBeWritten(new Token { Text = word.Form, Words = [word with { AltPos = (PosTag)text }] }, message);
        AssertCannotBeWritten(new Token { Text = (TokenText)text, Words = [word, next] }, message);
    }

    [Theory]
    [InlineData("\r")]
    [InlineData("\n")]
    public void ToStringRefusesALineBreakInTheId(string lineBreak)
    {
        var sentence = Sentence.FromConllu(Row("1", "a")) with { Id = "a" + lineBreak + "b" };
        Assert.Throws<FormatException>(() => sentence.ToString());
    }

    [Fact]
    public void AnIdWithATabRoundTrips()
    {
        var conllu = Lines("# sent_id = doc\t7", "# text = a", Row("1", "a"), "", "");
        Assert.Equal(conllu, Sentence.FromConllu(conllu).ToString());
    }

    [Theory]
    [InlineData("1,3")]
    [InlineData("2,3")]
    [InlineData("2,1")]
    [InlineData("1,1")]
    [InlineData("4-5")]
    [InlineData("1,2,3,5")]
    [InlineData("1,2,3,4-5,5")]
    public void ToStringRefusesWordsThatAreNotNumberedInOrderFromOne(string ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var sentence = Sentence.FromConllu(Row("1", "a")) with { Tokens = [.. ids.Split(',').Select(CreateToken)] };

        Assert.Throws<FormatException>(() => sentence.ToString());
        Assert.Throws<FormatException>(() => sentence.TryFormat(new char[1000], out _, default, null));
        Assert.Equal(sentence, JsonSerializer.Deserialize<Sentence>(JsonSerializer.Serialize(sentence)));

        static Token CreateToken(string id)
        {
            return Token.ParseInvariant(id is "4-5"
                ? Lines("4-5\tab\t_\t_\t_\t_\t_\t_\t_\t_", Row("4", "a"), Row("5", "b"))
                : Row(id, "a"));
        }
    }

    [Theory]
    [InlineData("2,3-4")]
    [InlineData("1")]
    [InlineData("")]
    public void ToStringWritesWhatFromConlluReads(string rest)
    {
        ArgumentNullException.ThrowIfNull(rest);
        var tokens = new List<Token> { Token.ParseInvariant(Row("1", "a")) };
        if (rest is "2,3-4")
        {
            tokens.Add(Token.ParseInvariant(Row("2", "b")));
            tokens.Add(Token.ParseInvariant(Lines("3-4\tcd\t_\t_\t_\t_\t_\t_\t_\t_", Row("3", "c"), Row("4", "d"))));
        }
        else if (rest.Length == 0)
        {
            tokens.Clear();
        }

        var sentence = new Sentence { Id = "s", Text = "a", Tokens = [.. tokens], Comments = [] };
        Assert.Equal(sentence, Sentence.FromConllu(sentence.ToString()));
    }

    [Fact]
    public void ToStringRefusesAnEmptyFieldOrANegativeHead()
    {
        var word = Word.Parse(Row("1", "a"), CultureInfo.InvariantCulture);
        const string message = "A CoNLL-U field cannot be empty.";

        AssertCannotBeWritten(new Token { Text = default, Words = [word with { Form = default }] }, message);
        AssertCannotBeWritten(new Token { Text = word.Form, Words = [word with { Lemma = default(TokenText) }] }, message);
        AssertCannotBeWritten(new Token { Text = word.Form, Words = [word with { Pos = default }] }, message);
        AssertCannotBeWritten(new Token { Text = word.Form, Words = [word with { AltPos = default(PosTag) }] }, message);
        AssertCannotBeWritten(
            new Token { Text = word.Form, Words = [word with { HeadIndex = -5 }] }, "CoNLL-U cannot represent a negative head.");
        AssertCannotBeWritten(
            new Token { Text = word.Form, Words = [word with { Relation = default(UniversalRelationTag) }] }, message);
        AssertCannotBeWritten(new Token { Text = default, Words = [word, word with { Index = 2 }] }, message);
    }

    // The rows have the form that UD Japanese-GSD and UD Classical Chinese-Kyoto use.
    [Theory]
    [InlineData(
        "# sent_id = 1\n" +
        "# text = 鳥が鳴かない。\n" +
        "# newdoc id = example\n" +
        "1\t鳥\t鳥\tNOUN\t名詞-普通名詞-一般\t_\t3\tnsubj\t_\tBunsetuPositionType=SEM_HEAD|LUWPOS=名詞-普通名詞-一般|SpaceAfter=No\n" +
        "2\tが\tが\tADP\t助詞-格助詞\t_\t1\tcase\t_\tLUWPOS=助詞-格助詞|SpaceAfter=No|UnidicInfo=ガ,が,が,が,ガ,,,ガ,ガ,が\n" +
        "3\t鳴か\t鳴く\tVERB\t動詞-一般-五段-カ行\t_\t0\troot\t_\tSpaceAfter=No\n" +
        "4\tない\tない\tAUX\t助動詞-助動詞-ナイ\tPolarity=Neg\t3\taux\t_\tSpaceAfter=No\n" +
        "5\t。\t。\tPUNCT\t補助記号-句点\t_\t3\tpunct\t_\tUnidicInfo=,。,。,。,,,,,,。")]
    [InlineData(
        "# sent_id = 1\n" +
        "# text = 顏淵不是君子\n" +
        "# 顏淵 is a name\n" +
        "1\t顏\t顏\tPROPN\tn,名詞,人,姓氏\tNameType=Sur\t5\tnsubj\t_\tGloss=[surname]|SpaceAfter=No\n" +
        "2\t淵\t淵\tPROPN\tn,名詞,人,名\tNameType=Giv\t1\tflat\t_\tGloss=[given name]|SpaceAfter=No\n" +
        "3\t不\t不\tADV\tv,副詞,否定,無界\tPolarity=Neg\t5\tadvmod\t_\tGloss=don't|SpaceAfter=No\n" +
        "4\t是\t是\tAUX\tv,動詞,存在,存在\tVerbType=Cop\t5\tcop\t_\tGloss=be|SpaceAfter=No\n" +
        "5\t君子\t君子\tNOUN\tn,名詞,人,役割\t_\t0\troot\t_\tSpacesAfter=\\n")]
    public void ReadsJapaneseAndClassicalChineseTreebanks(string conllu)
    {
        var sentence = Sentence.FromConllu(conllu);

        Assert.Equal(5, sentence.Words.Count);
        Assert.Equal(conllu, sentence.ToString().TrimEnd());
        Assert.Equal(sentence, JsonSerializer.Deserialize<Sentence>(JsonSerializer.Serialize(sentence)));
    }

    private static void AssertCannotBeWritten(Token token, string message)
    {
        Assert.Equal(message, Assert.Throws<FormatException>(() => token.ToString()).Message);
        Assert.Equal(message, Assert.Throws<FormatException>(() => token.TryFormat(new char[1000], out _)).Message);
        Assert.Equal(
            message,
            Assert.Throws<FormatException>(() => new Sentence { Text = "a", Tokens = [token], Comments = [] }.ToString()).Message);
    }

    [Theory]
    [InlineData("# a\nb")]
    [InlineData("# a\rb")]
    [InlineData("1\ta\ta\tNOUN\t_\t_\t_\t_\t_\t_")]
    [InlineData("")]
    public void ToStringRefusesACommentThatIsNotOneCommentLine(string comment)
    {
        var sentence = Sentence.FromConllu(Row("1", "a")) with { Comments = [comment] };
        Assert.Throws<FormatException>(() => sentence.ToString());
    }

    [Fact]
    public void ACommentCanContainATab()
    {
        var conllu = Lines("# sent_id = s1", "# text = a", "# table = x\ty", Row("1", "a"), "", "");
        Assert.Equal(conllu, Sentence.FromConllu(conllu).ToString());
    }

    [Theory]
    [InlineData("\r\n", " ")]
    [InlineData("\nFirst.\r\n\rLast.\n", " First.  Last. ")]
    [InlineData("a\u2028b\u0085c", "a\u2028b\u0085c")]
    public void TryFormatKeepsOneSpaceForEachLineBreak(string text, string expected)
    {
        var sentence = new Sentence { Text = text, Tokens = [], Comments = [] };
        var output = "# sent_id = 1\n# text = " + expected + "\n\n";
        var buffer = new char[output.Length];

        Assert.True(sentence.TryFormat(buffer, out var written, default, null));
        Assert.Equal(output, new string(buffer, 0, written));
        Assert.False(sentence.TryFormat(buffer.AsSpan(0, written - 1), out written, default, null));
        Assert.Equal(0, written);
    }

    [Theory]
    [InlineData("Hi.\nThere.")]
    [InlineData("Hi.\rThere.")]
    [InlineData("Hi.\r\nThere.")]
    public void ALineBreakInTheTextIsWrittenAsASpace(string text)
    {
        var sentence = Sentence.FromConllu(Row("1", "a")) with { Text = text };
        Assert.Equal("Hi. There.", Sentence.FromConllu(sentence.ToString()).Text);
    }
}
