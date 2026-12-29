// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Content.Tests;

/// <summary>
/// The layout of a table in plain text and the escaping of its values.
/// </summary>
public sealed class TableTextTests
{
    [Fact]
    public void ColumnsLineUpAndNoLineEndsWithASpace() =>
        AssertWrites(
            Table([("a.txt", 5, "short"), ("longer.txt", 1200, null)]),
            null,
            "File        Lines  Note",
            "----------  -----  -----",
            "a.txt           5  short",
            "longer.txt   1200");

    [Theory]
    [InlineData("東京", 4)]
    [InlineData("ＡＢ", 4)]
    [InlineData("한글", 4)]
    [InlineData("e\u0301te\u0301", 3)] // two letters with a separate accent
    [InlineData("क्षि", 2)] // two consonants with their signs
    [InlineData("👍", 2)]
    [InlineData("👍🏽", 2)] // with a skin tone
    [InlineData("👨‍👩‍👧", 2)] // three people that a joiner makes one
    [InlineData("🇫🇷🇯🇵", 4)] // two flags
    [InlineData("❤\uFE0F", 2)] // shown as a picture
    [InlineData("a\u200Bb", 2)] // a space without width
    [InlineData("a\u00ADb", 3)] // a soft hyphen, which terminals show
    [InlineData("a\nb", 4)] // a line break, which is escaped
    [InlineData("né", 2)]
    public void TheNextColumnStartsAtTheSamePlaceWhateverTheCharacters(string value, int width) =>
        AssertWrites(
            Table([(value, 1, null)]),
            null,
            "File  Lines  Note",
            "----  -----  ----",
            $"{DisplayText.Escape(value)}{new string(' ', 4 - width)}      1");

    // This encoding writes a question mark for each part of a character that it lacks, and narrows wide Latin letters.
    [Fact]
    public void ColumnsLineUpInAnEncodingThatLacksSomeCharacters()
    {
        using var bytes = new MemoryStream();
        using (var page = new TextContentWriter(new StreamWriter(bytes, Encoding.Latin1) { NewLine = "\n" }) { CloseOutput = true })
        {
            page.Write(new TableBlock(
                [new("File"), new("Lines", CellAlignment.End), new("Note")],
                [["東京", "1", ""], ["te\u0301", "2", ""], ["👍🏽", "3", ""], ["ＡＢ", "4", ""], ["né", "5", ""]])
            { Title = "東京" });
        }

        Assert.Equal(
            ["??", "", "File  Lines  Note", "----  -----  ----", "??        1", "te?       2", "????      3", "AB        4", "né        5", ""],
            Encoding.Latin1.GetString(bytes.ToArray()).Split('\n'));
    }

    [Fact]
    public void ATitleComesBeforeTheRowsAndNotesAfterThem() =>
        AssertWrites(
            Table([("a.txt", 5, null)], "Files of\n1", ["One is hidden.", "It is\tempty."], "No files."),
            null,
            @"Files of\n1",
            "",
            "File   Lines  Note",
            "-----  -----  ----",
            "a.txt      5",
            "",
            "One is hidden.",
            @"It is\tempty.");

    [Fact]
    public void AMessageTakesThePlaceOfTheColumnsWhenThereAreNoRows()
    {
        AssertWrites(Table([], "Files", ["Looked in ."], "No files."), null, "Files", "", "No files.", "", "Looked in .");
        AssertWrites(Table([]), null, "File  Lines  Note", "----  -----  ----");
    }

    [Fact]
    public void ATableThatIsNotForATerminalNeverWraps()
    {
        var value = string.Join(' ', Enumerable.Repeat("word", 500));

        AssertWrites(Table([(value, 1, null)]), null, $"File{new string(' ', 2495)}  Lines  Note", $"{new string('-', 2499)}  -----  ----", $"{value}      1");
    }

    [Fact]
    public void OnlyTheRowsThatExceedTheLimitInCellsWrap() =>
        AssertWrites(
            Table([("東京東京東", 1, null), ("東京東京東京", 2, "ok"), ("short", 3, null)]),
            23,
            "File        Lines  Note",
            "----------  -----  ----",
            "東京東京東      1",
            "東京東京東      2  ok",
            "京",
            "short           3");

    [Fact]
    public void ATableForANarrowTerminalWrapsItsWidestColumnsAndKeepsEveryCharacter() =>
        AssertWrites(
            Table([("a.txt", 5, "one two three four"), ("no-space-anywhere-東京", 6, "x")]),
            31,
            "File         Lines  Note",
            "-----------  -----  -----------",
            "a.txt            5  one two",
            "                    three four",
            "no-space-an      6  x",
            "ywhere-東京");

    [Theory]
    [InlineData("abc def", 3, "abc", "def")]
    [InlineData("abc  def", 4, "abc ", "def")] // the line stands for only one space
    [InlineData("abcdef", 3, "abc", "def")]
    [InlineData("ab cdef", 3, "ab", "cde", "f")]
    [InlineData("abc ", 3, "abc")]
    [InlineData(" abcd", 3, " ab", "cd")]
    [InlineData("東京都", 5, "東京", "都")]
    [InlineData("ae\u0301e\u0301", 2, "ae\u0301", "e\u0301")]
    [InlineData("ab \u0301cd", 2, "ab", " \u0301c", "d")]
    [InlineData("a \u0301bc", 2, "a \u0301", "bc")]
    [InlineData("", 3, "")]
    public void TextWrapsAtASpaceOrBetweenWholeCharacters(string text, int width, params string[] lines) =>
        Assert.Equal(lines, DisplayText.Wrap(text, width));

    [Theory]
    [InlineData("one two three")]
    [InlineData(" a  b   c ")]
    [InlineData("abcdefghij")]
    public void ASCIIAndSingleCellUnicodeTextWrapAtTheSamePlaces(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var accented = text.Replace('a', 'á').Replace('o', 'ó');
        for (var width = 1; width <= text.Length; width++)
        {
            var lines = DisplayText.Wrap(accented, width).Select(line => line.Replace('á', 'a').Replace('ó', 'o'));
            Assert.Equal(lines, DisplayText.Wrap(text, width));
        }
    }

    [Fact]
    public void ATerminalThatIsTooNarrowLeavesColumnsThatCanBeRead() =>
        AssertWrites(
            Table([("a-long-file-name", 5, "a long note here")]),
            8,
            "File        Lines  Note",
            "----------  -----  ----------",
            "a-long-fil      5  a long",
            "e-name             note here");

    [Fact]
    public void ANumberNeverBreaksAcrossLinesButItsHeadingCan() =>
        AssertWrites(
            Table([("a-long-file-name", 1234567890, "a long note here")]) with { Headings = ["File", "Number of lines", "Note"] },
            34,
            "File         Number of  Note",
            "                 lines",
            "----------  ----------  ----------",
            "a-long-fil  1234567890  a long",
            "e-name                  note here");

    [Theory]
    [InlineData(10)]
    [InlineData(35)]
    [InlineData(36)]
    [InlineData(80)]
    public void ANumberThatIsWiderThanTheNarrowestColumnStaysWhole(int width)
    {
        var table = Table([("a-long-file-name", 0, "a long note here")]);
        table.Rows[0][1] = "-0.000123457";

        Assert.Contains("  -0.000123457  ", Write(table, width), StringComparison.Ordinal);
    }

    // The first is longer than any double or decimal. The second goes to the end but is not a number.
    [Theory]
    [InlineData("123456789012345678901234567890123")]
    [InlineData("incomprehensibilities")]
    public void ALongerNumberAndATextAtTheEndStillBreak(string value)
    {
        var table = Table([("a.txt", 0, "x")]);
        table.Rows[0][1] = value;

        Assert.DoesNotContain(value, Write(table, 20), StringComparison.Ordinal);
    }

    [Fact]
    public void TheWidestColumnsShareTheSpaceLeftByShortColumnsAndNumbers()
    {
        var table = Table([(new string('a', 80), 0, new string('b', 60))]);
        table.Rows[0][1] = "12345678901234567890";

        for (var width = 1; width <= 170; width++)
        {
            var share = Math.Max(10, (width - 24) / 2);
            var first = Math.Clamp(width - 84, share, 80);
            var last = Math.Min(60, share);
            var rule = Write(table, width).Split('\n')[1];
            Assert.Equal($"{new string('-', first)}  --------------------  {new string('-', last)}", rule);
        }
    }

    [Fact]
    public void ATableThatFitsItsLimitMatchesOneWithoutALimit()
    {
        var rows = Table([("東京", 10, null), ("a", 1, "abc")]);

        Assert.Equal(Write(rows, null), Write(rows, 17));
    }

    [Fact]
    public void DirectionalMarksAndControlCharactersAreEscaped()
    {
        Assert.Equal("a\\u061C\\u200E\\u200Fb", DisplayText.Escape("a\u061C\u200E\u200Fb"));
        Assert.Equal(
            """red\u001B[31m\r\n\tC:\new\u0085\u202Etxt\u2028é""",
            DisplayText.Escape("red\e[31m\r\n\tC:\\new\u0085\u202Etxt\u2028é"));
    }

    // The code pages of a Windows console, such as the first four, write an arrow or a note as a control character.
    [Theory]
    [InlineData(437)]
    [InlineData(850)]
    [InlineData(852)]
    [InlineData(866)]
    [InlineData(932)]
    [InlineData(1252)]
    public void NoCharacterOfAValueBecomesAControlCharacterInTheEncodingOfTheOutput(int codePage)
    {
        var value = string.Concat(Enumerable.Range(0, 0x10000).Select(number => (char)number).Where(character => !char.IsSurrogate(character))) + "🏛";
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(codePage)!;
        var text = DisplayText.In(encoding, DisplayText.Escape(value));

        Assert.DoesNotContain(encoding.GetString(encoding.GetBytes(text)), char.IsControl);

        // An encoding that refuses what it lacks gets an escape in its place.
        var strict = CodePagesEncodingProvider.Instance.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!;
        text = DisplayText.In(strict, DisplayText.Escape(value));
        Assert.DoesNotContain(strict.GetString(strict.GetBytes(text)), char.IsControl);
        Assert.EndsWith("\\uD83C\\uDFDB", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ACharacterThatWouldBecomeAControlCharacterIsShownAsAnEscapeAndOthersAsTheEncodingHasThem()
    {
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(437)!;

        Assert.Equal("\\u2190[31mé\\u266A Ω ??", DisplayText.In(encoding, "←[31mé♪ Ω 東京"));
        Assert.Equal("←[31mé♪ Ω 東京", DisplayText.In(Encoding.UTF8, "←[31mé♪ Ω 東京"));
        Assert.Equal("a\\u2190[31mred\\u266Aover\n\té ?", DisplayText.Message(encoding, "a←[31mred♪over\n\té 東"));
    }

    private static TextTable Table(
        (string File, int Lines, string? Note)[] rows, string? title = null, string[]? notes = null, string? message = null) => new()
        {
            Title = title is null ? default(StyledText?) : DisplayText.Escape(title),
            Headings = ["File", "Lines", "Note"],
            AlignsEnd = [false, true, false],
            Rows = [.. rows.Select(row => (StyledText[])[DisplayText.Escape(row.File), $"{row.Lines}", row.Note ?? ""])],
            Notes = [.. (notes ?? []).Select(note => (StyledText)DisplayText.Escape(note))],
            EmptyMessage = message is null ? default(StyledText?) : message,
        };

    private static void AssertWrites(TextTable table, int? width, params string[] lines) =>
        Assert.Equal(string.Concat(lines.Select(line => line + "\n")), Write(table, width));

    private static string Write(TextTable table, int? width)
    {
        using var output = new StringWriter { NewLine = "\n" };
        TableText.Write(table, output, width);
        return output.ToString();
    }
}
