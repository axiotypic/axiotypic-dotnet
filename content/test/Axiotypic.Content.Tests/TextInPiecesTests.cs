// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Tests;

/// <summary>Characters and spans give what a string with the same text gives, in every format.</summary>
public sealed class TextInPiecesTests
{
    private static readonly Func<TextWriter, ContentOptions?, ContentWriter>[] s_formats =
    [
        (output, options) => new TextContentWriter(output, options),
        (output, options) => new ConsoleContentWriter(output, options) { Terminal = new() { Width = 12, UsesEscapes = true } },
        (output, options) => new MarkdownContentWriter(output, options),
        (output, options) => new HtmlContentWriter(output, options),
    ];

    public static TheoryData<string> Texts { get; } =
    [
        "", "a", "a b", "\n", "\r\n", "\r", "\n\n", "\r\n\r\n", "\r\r\n", "\n\r", "a\nb", "a\r\nb", "a\rb", "a\n", "a\r\n", "a\r", "a\n\nb\r\n\r\nc",
        "<b>x</b> & *y* `z` [q](r)", "# 1\r\n- 2\n1. 3", "\e[1mred\u202E\0", "\U0001F600\n\U0001F600", " a  b ", "one two three four five\r\nsix",
    ];

    [Theory]
    [MemberData(nameof(Texts))]
    public void CharactersAndSpansGiveWhatTheStringGives(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var array = text.ToCharArray();
        var padded = $"({text})".ToCharArray();
        Action<ContentWriter>[] calls =
        [
            page => page.Write(array),
            page => page.Write(array.AsSpan()),
            page => page.Write(text.AsSpan()),
            page => page.Write(padded.AsSpan(1, text.Length)),
            page => page.Write(new ArraySegment<char>(padded, 1, text.Length)),
            page => page.Write([.. text]),
            page => Array.ForEach(array, character => page.Write(character)),
            page => Array.ForEach(array, character => page.Write([character])),
            page => Array.ForEach(array, character => page.Write(character.ToString())),
        ];

        AssertSame(page => page.Write(text), calls);
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void WriteLineEndsTheLineAfterASpanAsItDoesAfterAString(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var array = text.ToCharArray();

        AssertSame(
            page => page.WriteLine(text),
            page => page.WriteLine(array),
            page => page.WriteLine(text.AsSpan()),
            page => page.WriteLine(new ArraySegment<char>(array)),
            page => page.WriteLine([.. text]));
    }

    [Theory]
    [InlineData('a')]
    [InlineData('\n')]
    [InlineData('\r')]
    [InlineData('<')]
    public void WriteLineEndsTheLineAfterACharacterAsItDoesAfterAString(char character) =>
        AssertSame(page => page.WriteLine(character.ToString()), page => page.WriteLine(character));

    [Theory]
    [MemberData(nameof(Texts))]
    public void TextInTwoCallsGivesWhatItGivesInOne(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        for (var split = 0; split <= text.Length; split++)
        {
            var (first, second) = (text[..split], text[split..]);
            AssertSame(
                page => page.Write(text),
                page =>
                {
                    page.Write(first);
                    page.Write(second);
                },
                page =>
                {
                    page.Write(first.AsSpan());
                    page.Write("");
                    page.Write(second.AsSpan());
                });
        }
    }

    [Fact]
    public void TheLinesOfTheIssueEndWhereTheyShould()
    {
        char[] letters = ['a', 'b'];

        Assert.Equal("a\nb\nab\n", Written(s_formats[0], page =>
        {
            page.Write("a");
            page.Write('\n');
            page.WriteLine("b");
            page.WriteLine(letters);
        }));
        Assert.Equal("a\nb\n\nc\n", Written(s_formats[0], page =>
        {
            page.Write("a\r");
            page.Write('\n');
            page.Write(['b', '\r']);
            page.Write("\n\r");
            page.Write($"\n{"c"}");
        }));
    }

    [Fact]
    public void AValueCannotBePartOfALineBreak()
    {
        // The caller's own line feed still ends the line, and the carriage return of the value shows.
        const string Expected = "a\\r\nb\n";
        var value = "a\r";

        Assert.Equal(Expected, Written(s_formats[0], page =>
        {
            page.Write($"{value}");
            page.Write("\nb");
        }));
        Assert.Equal(Expected, Written(s_formats[0], page => page.Write($"{value}\nb")));
        Assert.Equal(Expected, Written(s_formats[0], page => page.WriteFormat($"{value}\nb")));
        Assert.Equal(Expected, Written(s_formats[0], page =>
        {
            page.Write((RichText)value);
            page.Write('\n');
            page.Write('b');
        }));
        Assert.Equal(Expected, Written(s_formats[0], page =>
        {
            page.Write((object)value);
            page.Write('\n');
            page.Write('b');
        }));
        Assert.Equal("a\\r\\nb\n", Written(s_formats[0], page =>
        {
            page.Write("a\r");
            page.Write($"{"\nb"}");
        }));
        Assert.Equal("a\\r\\n\nb\n", Written(s_formats[0], page =>
        {
            page.Write("a\r");
            page.Write((RichText)"\n");
            page.Write("\nb");
        }));
    }

    [Fact]
    public void AReturnAtTheEndOfALineDoesNotJoinTheNextLine() =>
        Assert.Equal("a\\r\n\nb\n", Written(s_formats[0], page =>
        {
            page.WriteLine("a\r");
            page.Write("\nb");
        }));

    [Fact]
    public void AReturnAtTheEndOfAParagraphDoesNotJoinTheNextLine() =>
        Assert.Equal("a\\r\n\nb\n", Written(s_formats[0], page =>
        {
            page.Write("a\r");
            page.EndParagraph();
            page.Write("\nb");
        }));

    [Fact]
    public void AReturnInALineFromAReportIsPartOfAValue()
    {
        using var live = new StringWriter { NewLine = "\n" };
        using var page = new TextContentWriter(live);
        var report = new ContentReport("Report", page);
        var section = report.AddSection("Section");
        section.WriteLine("a\r");
        var saved = Assert.IsType<ParagraphBlock>(report.ToContent(section.Options).Blocks[^1]).Lines[0];
        section.Write(saved);
        section.Write('\n');

        var lines = Assert.IsType<ParagraphBlock>(report.ToContent(section.Options).Blocks[^1]).Lines;
        Assert.Equal("a\r|a\r", string.Join('|', lines));
    }

    [Fact]
    public void AMethodThatTakesAnArrayCanBeTheWriter() =>
        Assert.Equal("ab\nc\nd\n", Written(s_formats[0], page =>
        {
            Action<char[]> write = page.Write;
            char[][] lines = [['b'], ['c']];
            string[] strings = ["d"];
            write(['a']);
            Array.ForEach(lines, page.WriteLine);
            Array.ForEach(strings, page.WriteLine);
        }));

    [Fact]
    public void TheWriterKeepsACopyOfASpan()
    {
        Span<char> buffer = ['a', 'b'];
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new TextContentWriter(output))
        {
            page.Write(buffer);
            buffer.Fill('x');
        }

        Assert.Equal("ab\n", output.ToString());
    }

    [Fact]
    public void AFormatterGetsACharacterOrAnArrayOnlyAsAValue()
    {
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty
                .With<char>((_, _) => RichContent.Create(new ParagraphBlock("one")))
                .With<char[]>((_, _) => RichContent.Create(new ParagraphBlock("many"))),
        };
        char[] array = ['a', 'b'];

        Assert.Equal("a ab\n", Written(s_formats[0], page =>
        {
            page.Write('a');
            page.Write(' ');
            page.Write(array);
        }, options));
        Assert.Equal("one many\n", Written(s_formats[0], page => page.Write($"{'a'} {array}"), options));
        Assert.Equal("one\n", Written(s_formats[0], page => page.Write((char?)'a'), options));
        Assert.Equal("one\n\nmany\n", Written(s_formats[0], page =>
        {
            page.Write((object)'a');
            page.Write((object)array);
        }, options));
        Assert.Equal("aoneb\n", Written(s_formats[0], page => page.Write($"a{'x'}b"), options));
        Assert.Equal("a\n\none\n\nb\n", Written(s_formats[0], page =>
        {
            page.Write('a');
            page.Write((object)'x');
            page.Write('b');
        }, options));
    }

    [Fact]
    public void ACharacterOrAnArrayThatIsAValueKeepsItsOldText()
    {
        char[] array = ['a', 'b'];

        Assert.Equal("aSystem.Char[]b\n", Written(s_formats[0], page =>
        {
            page.Write((object)'a');
            page.Write((object)'\n');
            page.Write((object)array);
            page.Write('b');
        }));
    }

    [Fact]
    public void AnArgumentWithoutTextWritesNothing() =>
        Assert.Equal("ab\n", Written(s_formats[0], page =>
        {
            page.Write("a");
            page.Write(null);
            page.Write((char[]?)null);
            page.Write([]);
            page.Write(default(ReadOnlySpan<char>));
            page.WriteLine('b');
            page.WriteLine((char[]?)null);
            page.WriteLine(null);
        }));

    [Fact]
    public void OtherArgumentsStillGoToTheOverloadsThatTheyHad() =>
        Assert.Equal("a 65 1.5 x y z\n", Written(s_formats[0], page =>
        {
            var x = "x";
            page.Write("a ");
            page.Write(65);
            page.Write(" ");
            page.Write($"{1.5} ");
            page.Write(x + " ");
            page.Write($"y");
            page.Write(RichText.Strong(" z"));
        }));

    [Fact]
    public void AWriterThatHasEndedRefusesCharactersAndSpans()
    {
        using var output = new StringWriter();
        var page = new TextContentWriter(output);
        page.Dispose();

        Assert.Throws<ObjectDisposedException>(() => page.Write('a'));
        Assert.Throws<ObjectDisposedException>(() => page.Write(default(ReadOnlySpan<char>)));
        Assert.Throws<ObjectDisposedException>(() => page.WriteLine('a'));
        Assert.Throws<ObjectDisposedException>(() => page.WriteLine("a".AsSpan()));
    }

    /// <summary>Checks the calls in every format, with text before and after on the same line.</summary>
    private static void AssertSame(Action<ContentWriter> expected, params Action<ContentWriter>[] calls)
    {
        foreach (var format in s_formats)
        {
            var text = Written(format, Between(expected));
            Assert.All(calls, call => Assert.Equal(text, Written(format, Between(call))));
        }

        static Action<ContentWriter> Between(Action<ContentWriter> call) => page =>
        {
            page.Write("before ");
            call(page);
            page.Write(" after");
        };
    }

    private static string Written(Func<TextWriter, ContentOptions?, ContentWriter> format, Action<ContentWriter> action, ContentOptions? options = null)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = format(output, options))
        {
            action(page);
        }

        return output.ToString();
    }
}
