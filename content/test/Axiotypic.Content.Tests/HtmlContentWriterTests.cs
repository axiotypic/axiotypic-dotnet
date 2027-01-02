// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

namespace Axiotypic.Content.Tests;

/// <summary>Each block as HTML, read back with the decoder of .NET.</summary>
public sealed partial class HtmlContentWriterTests
{
    [Fact]
    public void EachBlockHasAnHtmlForm()
    {
        var content = RichContent.Create(
            new HeadingBlock(1, "Dose & time"),
            new ParagraphBlock("A " + RichText.Strong("b") + ", " + RichText.Emphasis("c") + ", " + RichText.Code("<d>") + " " + RichText.Link("e", new Uri("https://example.com/?c='1'&d=2"))),
            new ParagraphBlock(["one", "two", "", "", "three"]),
            new ListBlock(ListKind.Bulleted, "one", RichText.Strong("two")),
            new ListBlock(ListKind.Numbered, "one"),
            new ListBlock(ListKind.Numbered),
            new CodeBlock("\nif a < b:\r\n\tc\n", "python"),
            new CodeBlock("a", "\" onload=\"x"),
            new CalloutBlock(CalloutKind.Note, "Read this."),
            new CalloutBlock(CalloutKind.Warning, "Stop."),
            new ImageBlock("Points \"rise\".", ImageSource.Svg(output => output.Write("<svg/>"u8))) { Title = "Dose" },
            new ImageBlock("Points fall.", ImageSource.Png(output => output.WriteByte(1))),
            new RawBlock("text/HTML; charset=utf-8", "<hr>\n<b>x</b>\n", RichContent.Create(new ParagraphBlock("other"))),
            new RawBlock("text/markdown", "*", RichContent.Create(new ParagraphBlock("other"), new ParagraphBlock("more"))));

        Assert.Equal(
            """
            <h1>Dose &amp; time</h1>
            <p>A <strong>b</strong>, <em>c</em>, <code>&lt;d&gt;</code> <a href="https://example.com/?c=&#39;1&#39;&amp;d=2">e</a></p>
            <p>one<br>
            two</p>
            <p>three</p>
            <ul>
            <li>one</li>
            <li><strong>two</strong></li>
            </ul>
            <ol>
            <li>one</li>
            </ol>
            <pre><code class="language-python">
            if a &lt; b:
            	c</code></pre>
            <pre><code>a</code></pre>
            <p class="content-note"><strong>Note:</strong> Read this.</p>
            <p class="content-warning"><strong>Warning:</strong> Stop.</p>
            <figure><img alt="Points &quot;rise&quot;." src="data:image/svg+xml;base64,PHN2Zy8+"><figcaption>Dose</figcaption></figure>
            <figure><img alt="Points fall." src="data:image/png;base64,AQ=="></figure>
            <hr>
            <b>x</b>
            <p>other</p>
            <p>more</p>

            """.ReplaceLineEndings("\n"),
            HtmlContentWriter.Render(content));
        Assert.Equal("", HtmlContentWriter.Render(null));
    }

    [Fact]
    public void ATableCarriesTheAlignmentOfItsNumbers()
    {
        var table = new TableBlock([new("Name"), new("n", CellAlignment.End)], [["a", "1"], ["</td>", ""]])
        {
            Title = "Doses",
            OmittedRows = new OmittedRows(1, 1000),
            Notes = ["A note."],
            RoundedDigits = 6,
        };

        Assert.Equal(
            """
            <table>
            <caption>Doses</caption>
            <thead>
            <tr><th scope="col" style="text-align:start">Name</th><th scope="col" style="text-align:end">n</th></tr>
            </thead>
            <tbody>
            <tr><td>a</td><td style="text-align:end">1</td></tr>
            <tr><td colspan="2"><em>(1,000 rows not shown)</em></td></tr>
            <tr><td>&lt;/td&gt;</td><td style="text-align:end"></td></tr>
            </tbody>
            </table>
            <p class="content-table-notes">A note.<br>
            Some numbers are rounded to 6 significant digits or to a whole number.</p>

            """.ReplaceLineEndings("\n"),
            HtmlContentWriter.Render(table));
        Assert.Equal(
            "<p><strong>Doses</strong><br>\nNothing.</p>\n",
            HtmlContentWriter.Render(new TableBlock([new("a")], []) { Title = "Doses", EmptyText = "Nothing." }));
    }

    [Fact]
    public void ACompletePageHasATitleALanguageAndAPolicy()
    {
        var html = Write(page => page.WriteLine("Text"), new HtmlPage("</title><script>") { Language = "\"><b>" });

        Assert.StartsWith("<!DOCTYPE html>\n<html lang=\"&quot;&gt;&lt;b&gt;\">\n<head>\n<meta charset=\"utf-8\">\n", html, StringComparison.Ordinal);
        Assert.Contains("<title>&lt;/title&gt;&lt;script&gt;</title>", html, StringComparison.Ordinal);
        Assert.EndsWith("<body>\n<p>Text</p>\n</body>\n</html>\n", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.Ordinal);

        // The policy must come before the first thing that it covers.
        var policy = html.IndexOf("default-src 'none'; img-src data:; style-src 'unsafe-inline';", StringComparison.Ordinal);
        Assert.InRange(policy, 1, html.IndexOf("<style>", StringComparison.Ordinal));
    }

    [Fact]
    public void AnEmptyPageIsStillAPage()
    {
        Assert.EndsWith("<body>\n</body>\n</html>\n", Write(_ => { }, new HtmlPage("a")), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("Title", () => new HtmlPage(" "));
        Assert.Throws<ArgumentException>("value", () => new HtmlPage("a") { Language = "" });
    }

    [Fact]
    public void TwoFiguresThatUseTheSameNamesKeepTheirOwnTitleAndDescription()
    {
        var html = Write(
            page =>
            {
                page.Write(Figure("Rise"));
                page.Write(Figure("Fall"));
            },
            new HtmlPage("Figures"));

        var images = Image.Matches(html);
        Assert.Equal(2, images.Count);
        Assert.DoesNotContain("<svg", html, StringComparison.Ordinal);
        foreach (var (image, name) in images.Zip(["Rise", "Fall"]))
        {
            Assert.Equal((name + " with dose", name), (image.Groups["alt"].Value, image.Groups["caption"].Value));

            // Each image is a document of its own, so the names in one cannot reach the other.
            var svg = XDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(image.Groups["data"].Value))).Root!;
            XElement Named(string attribute) => svg.Elements().Single(element => (string?)element.Attribute("id") == (string?)svg.Attribute(attribute));
            Assert.Equal((name, name + " with dose"), (Named("aria-labelledby").Value, Named("aria-describedby").Value));
        }

        static ImageBlock Figure(string name) => new(name + " with dose", ImageSource.Svg(output =>
            output.Write(Encoding.UTF8.GetBytes(
                $"""<svg xmlns="http://www.w3.org/2000/svg" aria-labelledby="t" aria-describedby="d"><title id="t">{name}</title><desc id="d">{name} with dose</desc></svg>"""))))
        {
            Title = name,
        };
    }

    [Fact]
    public void AnImageThatFailsLeavesTheTextBeforeItAndNothingOfItsOwn()
    {
        var html = Write(page =>
        {
            page.WriteLine("Before.");
            Assert.Throws<InvalidOperationException>(() => page.Write(new ImageBlock("a", ImageSource.Svg(output =>
            {
                output.Write("<svg>"u8);
                throw new InvalidOperationException();
            }))));
            page.WriteLine("After.");
        });

        Assert.Equal("<p>Before.</p>\n<p>After.</p>\n", html);
    }

    // A page says that it is UTF-8, so a byte of another encoding would show as another character.
    [Fact]
    public void AnOutputThatIsNotUnicodeGetsReferences()
    {
        using var bytes = new MemoryStream();
        using (var page = new HtmlContentWriter(new StreamWriter(bytes, Encoding.Latin1) { NewLine = "\n" }) { CloseOutput = true })
        {
            page.WriteLine("né 👍");
            page.WriteBlock(new CodeBlock("東"));
        }

        Assert.Equal("<p>n&#xE9; &#x1F44D;</p>\n<pre><code>&#x6771;</code></pre>\n", Encoding.ASCII.GetString(bytes.ToArray()));
    }

    [Trait("Tier", "Slow")]
    [Fact]
    public void RandomTextComesBackUnchangedInTextAndInAnAttribute()
    {
        const int Seed = 902;
        var random = new Random(Seed);
        for (var round = 0; round < 200_000; round++)
        {
            var value = HostileText.Next(random);
            var expected = DisplayText.Escape(value);
            var html = HtmlContentWriter.Render(new ImageBlock("a" + value, ImageSource.Svg(_ => { })) { Title = value });
            var image = Image.Match(html);

            // The pattern covers the whole of the output and lets no mark through, so the value cannot have added anything.
            Assert.True(image.Success && image.Length == html.Length - 1, $"Seed {Seed}, round {round}: {html}");
            Assert.Equal("a" + expected, WebUtility.HtmlDecode(image.Groups["alt"].Value));
            Assert.Equal(expected, WebUtility.HtmlDecode(image.Groups["caption"].Value));
        }
    }

    [Trait("Tier", "Slow")]
    [Fact]
    public void RandomTextInEveryBlockAddsNoElement()
    {
        const int Seed = 903;
        var random = new Random(Seed);
        string[]? tags = null;
        for (var round = 0; round < 10_000; round++)
        {
            var value = HostileText.Next(random);
            RichText text = "a" + value;
            var html = HtmlContentWriter.Render(RichContent.Create(
                new HeadingBlock(1, text),
                new ParagraphBlock(text + RichText.Strong(value) + RichText.Code(value) + RichText.Link(value, new Uri("https://a.example/?q=" + Uri.EscapeDataString(DisplayText.Escape(value)) + "'&\"<"))),
                new ListBlock(ListKind.Bulleted, text),
                new CodeBlock("a" + value, value + "\""),
                new CalloutBlock(CalloutKind.Note, text),
                new TableBlock([new(text)], [[text]]) { Title = text, Notes = [text] }));

            // The names of the elements, without their attributes, are the same for every value.
            var found = Tag.Matches(html).Select(tag => tag.Groups["name"].Value).ToArray();
            tags ??= found;
            Assert.True(tags.AsSpan().SequenceEqual(found), $"Seed {Seed}, round {round}: {html}");
            Assert.Equal(html.Count(character => character is '<'), found.Length);
        }

        Assert.NotNull(tags);
        Assert.Equal(["h1", "/h1", "p", "strong", "/strong", "code", "/code", "a", "/a", "/p", "ul", "li", "/li", "/ul"], tags[..14]);
    }

    private static string Write(Action<HtmlContentWriter> write, HtmlPage? kind = null)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new HtmlContentWriter(output) { Page = kind })
        {
            write(page);
        }

        return output.ToString();
    }

    [GeneratedRegex("""<figure><img alt="(?<alt>[^"<>']*)" src="data:image/svg\+xml;base64,(?<data>[A-Za-z0-9+/=]*)"><figcaption>(?<caption>[^"<>']*)</figcaption></figure>""")]
    private static partial Regex Image { get; }

    [GeneratedRegex("""<(?<name>/?[a-z][a-z0-9]*)( [a-z]+="[^"<>]*")*>""")]
    private static partial Regex Tag { get; }
}
