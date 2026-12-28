// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Content;

namespace Axiotypic.CommandLine.Tests;

/// <summary>Tables as this library writes them.</summary>
public sealed class TableTests
{
    [Fact]
    public async Task Columns_line_up_and_no_line_ends_with_a_space() =>
        await AssertWritesAsync(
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
    public async Task The_next_column_starts_at_the_same_place_whatever_the_characters(string value, int width) =>
        await AssertWritesAsync(
            Table([(value, 1, null)]),
            null,
            "File  Lines  Note",
            "----  -----  ----",
            $"{DisplayText.Escape(value)}{new string(' ', 4 - width)}      1");

    // This encoding writes a question mark for each part of a character that it lacks, and narrows wide Latin letters.
    [Fact]
    public async Task Columns_line_up_in_an_encoding_that_lacks_some_characters()
    {
        using var bytes = new MemoryStream();
        await using (var output = new StreamWriter(bytes, Encoding.Latin1) { NewLine = "\n" })
        {
            await new ResultWriter<TableBlock> { Content = (value, options) => options.GetContent(value) }.WriteAsync(
                Table([("東京", 1, null), ("te\u0301", 2, null), ("👍🏽", 3, null), ("ＡＢ", 4, null), ("né", 5, null)], "東京"),
                OutputFormat.Text,
                output,
                TestContext.Current.CancellationToken);
        }

        Assert.Equal(
            ["??", "", "File  Lines  Note", "----  -----  ----", "??        1", "te?       2", "????      3", "AB        4", "né        5", ""],
            Encoding.Latin1.GetString(bytes.ToArray()).Split('\n'));
    }

    [Fact]
    public async Task A_title_comes_before_the_rows_and_notes_after_them() =>
        await AssertWritesAsync(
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
    public async Task A_message_takes_the_place_of_the_columns_when_there_are_no_rows()
    {
        await AssertWritesAsync(Table([], "Files", ["Looked in ."], "No files."), null, "Files", "", "No files.", "", "Looked in .");
        await AssertWritesAsync(Table([]), null, "File  Lines  Note", "----  -----  ----");
    }

    [Fact]
    public async Task A_narrow_table_wraps_the_title_message_and_notes() =>
        await AssertWritesAsync(
            Table([], "The full list of files", ["Looked in the given folder."], "There are no files."),
            10,
            "The full",
            "list of",
            "files",
            "",
            "There are",
            "no files.",
            "",
            "Looked in",
            "the given",
            "folder.");

    [Fact]
    public async Task A_table_that_is_not_for_a_terminal_never_wraps()
    {
        var value = string.Join(' ', Enumerable.Repeat("word", 500));

        await AssertWritesAsync(Table([(value, 1, null)]), null, $"File{new string(' ', 2495)}  Lines  Note", $"{new string('-', 2499)}  -----  ----", $"{value}      1");
    }

    [Fact]
    public async Task Only_the_rows_that_exceed_the_limit_in_cells_wrap() =>
        await AssertWritesAsync(
            Table([("東京東京東", 1, null), ("東京東京東京", 2, "ok"), ("short", 3, null)]),
            23,
            "File        Lines  Note",
            "----------  -----  ----",
            "東京東京東      1",
            "東京東京東      2  ok",
            "京",
            "short           3");

    [Fact]
    public async Task A_table_for_a_narrow_terminal_wraps_its_widest_columns_and_keeps_every_character() =>
        await AssertWritesAsync(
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
    public void Text_wraps_at_a_space_or_between_whole_characters(string text, int width, params string[] lines) =>
        Assert.Equal(lines, DisplayText.Wrap(text, width));

    [Theory]
    [InlineData("one two three")]
    [InlineData(" a  b   c ")]
    [InlineData("abcdefghij")]
    public void ASCII_and_single_cell_Unicode_text_wrap_at_the_same_places(string text)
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
    public async Task A_terminal_that_is_too_narrow_leaves_columns_that_can_be_read() =>
        await AssertWritesAsync(
            Table([("a-long-file-name", 5, "a long note here")]),
            8,
            "File        Lines  Note",
            "----------  -----  ----------",
            "a-long-fil      5  a long",
            "e-name             note here");

    [Fact]
    public void A_table_needs_a_column() => Assert.Throws<ArgumentException>(() => TableBlock.Create<int>(new(), [1]));

    [Fact]
    public void A_null_column_is_refused_before_the_table_is_read() =>
        Assert.Throws<ArgumentException>("columns", () => TableBlock.Create<int>(new(), [1], [null!]));

    [Fact]
    public void A_null_note_is_refused_when_the_notes_are_set() =>
        Assert.Throws<ArgumentException>("value", () => new TableBlock(Table([])) { Notes = [null!] });

    [Fact]
    public async Task A_table_that_fits_its_limit_matches_one_without_a_limit()
    {
        var rows = Table([("東京", 10, null), ("a", 1, "abc")]);
        using var expected = new StringWriter();
        using var actual = new StringWriter();
        await new ResultWriter<TableBlock> { Content = (value, options) => options.GetContent(value) }
            .WriteAsync(rows, OutputFormat.Text, expected, TestContext.Current.CancellationToken);
        await new ResultWriter<TableBlock> { Content = (value, options) => options.GetContent(value), TableWidth = 17 }
            .WriteAsync(rows, OutputFormat.Text, actual, TestContext.Current.CancellationToken);

        Assert.Equal(expected.ToString(), actual.ToString());
    }

    [Fact]
    public async Task A_reader_cannot_replace_a_column_or_escaped_text()
    {
        var source = Table([("a\nb", 1, null)], notes: ["First"]);
        TableBlock? table = null;
        var results = new ResultWriter<TableBlock>
        {
            Content = (value, options) => options.GetContent(value),
            TableWriter = (display, _) => table = display,
        };
        await results.WriteAsync(source, OutputFormat.Text, TextWriter.Null, TestContext.Current.CancellationToken);
        Assert.NotNull(table);
        Assert.Equal(@"a\nb", table.Rows[0][0].ToString());
        Assert.Equal("a\nb", source.Rows[0][0].ToString());

        Assert.Multiple(
            () => Check(table.Columns),
            () => Check(table.Rows),
            () => Check(table.Rows[0]),
            () => Check(table.Notes));

        static void Check<T>(IReadOnlyList<T> values)
        {
            if (values is IList<T> list)
            {
                Assert.Throws<NotSupportedException>(() => list[0] = values[0]);
            }

            if (values is System.Collections.ICollection collection)
            {
                // A read-only wrapper can still expose the array it wraps.
                try
                {
                    if (collection.SyncRoot is System.Collections.IList storage)
                    {
                        Assert.Throws<NotSupportedException>(() => storage[0] = values[0]);
                    }
                }
                catch (NotSupportedException)
                {
                    // The collection has no synchronization object.
                }
            }
        }
    }

    private static TableBlock Table(
        (string File, int Lines, string? Note)[] rows, string? title = null, string[]? notes = null, string? message = null) => new(
        TableBlock.Create(new(), rows, new("File", row => row.File), new("Lines", row => row.Lines), new("Note", row => row.Note)))
        {
            Title = title is null ? null : RichText.FromString(title),
            Notes = [.. (notes ?? []).Select(RichText.FromString)],
            EmptyText = message is null ? null : RichText.FromString(message),
        };

    private static async Task AssertWritesAsync(TableBlock table, int? width, params string[] lines)
    {
        using var output = new StringWriter { NewLine = "\n" };
        await new ResultWriter<TableBlock> { Content = (value, options) => options.GetContent(value), TableWidth = width }
            .WriteAsync(table, OutputFormat.Text, output, TestContext.Current.CancellationToken);
        Assert.Equal(string.Concat(lines.Select(line => line + "\n")), output.ToString());
    }
}
