// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

namespace Axiotypic.Content.Tests;

/// <summary>Each block as plain text.</summary>
public sealed class TextContentWriterTests
{
    [Fact]
    public void EachBlockHasATextForm()
    {
        var content = RichContent.Create(
            new HeadingBlock(1, "東京"),
            new HeadingBlock(2, "Second"),
            new ParagraphBlock("A " + RichText.Strong("b") + " " + RichText.Link("c", new Uri("https://example.com/"))),
            new ParagraphBlock(RichText.Link("https://example.com", new Uri("https://example.com"))),
            new ListBlock(ListKind.Bulleted, "one", "two"),
            new ListBlock(ListKind.Numbered, "one", "two"),
            new ListBlock(ListKind.Numbered),
            new CodeBlock("if a:\n\tb\n\n    c\n", "python"),
            new CalloutBlock(CalloutKind.Note, "Read this."),
            new CalloutBlock(CalloutKind.Warning, "Stop."),
            new ImageBlock("Points rise.", ImageSource.Svg(_ => throw new InvalidOperationException("Text needs no image."))) { Title = "Dose" },
            new ImageBlock("Points fall.", ImageSource.Png(_ => throw new InvalidOperationException("Text needs no image."))),
            new RawBlock("text/plain", "raw", RichContent.Create(new ParagraphBlock("other"), new ParagraphBlock("more"))),
            new RawBlock("text/html", "<b>", RichContent.Empty));

        Assert.Equal(
            """
            東京
            ====

            Second
            ------

            A b c (https://example.com/)

            https://example.com

            - one
            - two

            1. one
            2. two

                if a:
                	b

                    c

            Note: Read this.

            Warning: Stop.

            Dose
            Points rise.

            Points fall.

            other

            more

            """.ReplaceLineEndings("\n"),
            TextContentWriter.Render(content));
        Assert.Equal(TextContentWriter.Render(content), content.ToString());
        Assert.Equal("- a\n", new ListBlock(ListKind.Bulleted, "a").ToString());
    }

    [Fact]
    public void RenderEndsLinesTheSameOnEverySystemAndAWriterUsesItsOutput()
    {
        Assert.Equal("a\nb\n", TextContentWriter.Render("a\r\nb"));
        Assert.Equal("", TextContentWriter.Render(null));

        using var output = new StringWriter { NewLine = "\r\n" };
        using (var page = new TextContentWriter(output))
        {
            page.WriteLine("a\nb");
        }

        Assert.Equal("a\r\nb\r\n", output.ToString());
    }

    [Fact]
    public void NoCharacterThatActsOnATerminalReachesTheOutput()
    {
        const string Active = "\u001B\u0007\u009B\r\b\u202E\u2066\u200F\u2028\uD800\0";
        var random = new Random(20261228);
        for (var trial = 0; trial < 20_000; trial++)
        {
            var value = string.Create(random.Next(1, 12), random, (span, source) =>
            {
                foreach (ref var character in span)
                {
                    character = source.Next(2) is 0 ? Active[source.Next(Active.Length)] : (char)source.Next(1, 0x3000);
                }
            });
            var text = TextContentWriter.Render(RichContent.Create(
                new HeadingBlock(1, value),
                new ParagraphBlock(value),
                new ListBlock(ListKind.Bulleted, value),
                new CodeBlock(value, value),
                new CalloutBlock(CalloutKind.Note, value),
                new ImageBlock("a" + value, ImageSource.Svg(_ => { })) { Title = value },
                new TableBlock([new(value)], [[value]]) { Title = value, Notes = [value] })
                .Add(ContentOptions.Default.GetContent(value)));

            Assert.DoesNotContain(text, character =>
                (char.IsControl(character) && character is not ('\n' or '\t')) || Active.Contains(character, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void AnEncodingThatLacksACharacterGetsAnotherOneAndTheColumnsStillLineUp()
    {
        using var bytes = new MemoryStream();
        using (var page = new TextContentWriter(new StreamWriter(bytes, Encoding.Latin1) { NewLine = "\n" }) { CloseOutput = true })
        {
            page.Write(new TableBlock([new("東京"), new("n", CellAlignment.End)], [["né", "1"], ["東", "2"]]));
        }

        Assert.Equal("??  n\n--  -\nn\u00E9  1\n?   2\n", Encoding.Latin1.GetString(bytes.ToArray()));
    }

    [Fact]
    public void AnImageIsMadeOnlyWhenAWriterAsks()
    {
        var calls = 0;
        var source = ImageSource.Png(output =>
        {
            calls++;
            output.WriteByte(1);
        });
        using var bytes = new MemoryStream();
        source.WriteTo(bytes);

        Assert.Equal((1, "image/png", 1L), (calls, source.MediaType, bytes.Length));
        Assert.Equal("image/svg+xml", ImageSource.Svg(_ => { }).MediaType);
    }
}
