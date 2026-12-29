// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Tests;

/// <summary>Text with styles and links.</summary>
public sealed class RichTextTests
{
    [Theory]
    [InlineData("https://example.com/a?b=c")]
    [InlineData("HTTP://example.com")]
    [InlineData("mailto:a@example.com")]
    public void AWebOrMailAddressCanBeALink(string address) =>
        Assert.Equal(new Uri(address), Assert.Single(RichText.Link("a", new Uri(address)).Runs).Target);

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    [InlineData("file://server/share")]
    [InlineData("data:text/html,a")]
    [InlineData("ftp://example.com")]
    [InlineData("/relative")]
    public void AnyOtherAddressIsRefusedWhereTheCallerMakesIt(string address)
    {
        var target = new Uri(address, address is "/relative" ? UriKind.Relative : UriKind.Absolute);

        Assert.Throws<ArgumentException>("target", () => RichText.Link("a", target));
        Assert.Throws<ArgumentException>("target", () => new TextRun("a", Target: target));
        Assert.Throws<ArgumentException>("target", () => new TextRun("a") with { Target = target });
    }

    [Fact]
    public void LinksToDifferentSectionsStaySeparate()
    {
        var first = new TextRun("Part", Target: new Uri("https://example.com/book#one"));
        var second = first with { Target = new Uri("https://example.com/book#two") };
        var text = RichText.FromRuns(first, second, second with { Text = " two" });

        Assert.NotEqual(first, second);
        Assert.Equal([first, second with { Text = "Part two" }], text.Runs);
        Assert.Equal("Part (https://example.com/book#one)Part two (https://example.com/book#two)\n", TextContentWriter.Render(text));
    }

    [Fact]
    public void JoiningManyRunsKeepsTheMarksOfEachNumberInPlace()
    {
        var number = TextRun.Formatted("\u200E-1");
        var runs = Enumerable.Repeat(number, 1000).Append(new TextRun("\u200E")).Append(new TextRun("end", RunStyle.Strong));
        var text = RichText.FromRuns([.. runs]);

        Assert.Equal(2, text.Runs.Length);
        Assert.Equal(string.Concat(Enumerable.Repeat(number.Text, 1000)) + "\\u200Eend\n", TextContentWriter.Render(text));
    }

    [Fact]
    public void PartsWithTheSameStyleBecomeOne()
    {
        var text = "a" + RichText.Strong("b") + RichText.Strong("c") + "" + RichText.Strong("") + "d" + "e";

        Assert.Equal([new("a"), new("bc", RunStyle.Strong), new("de")], text.Runs);
        Assert.Equal("abcde", text.ToString());
        Assert.Empty(((RichText)"").Runs);
        Assert.Empty(RichText.FromRuns(new TextRun(""), new TextRun("", RunStyle.Code)).Runs);
        Assert.Equal("ab", Assert.Single(RichText.FromRuns(new("a"), new("", RunStyle.Code), new("b")).Runs).Text);
    }

    [Fact]
    public void ANullPartIsRefused()
    {
        Assert.Throws<ArgumentException>("runs", () => RichText.FromRuns(null!, new("a")));
        Assert.Throws<ArgumentNullException>(() => (RichText)(string)null!);
        Assert.Throws<ArgumentNullException>(() => new TextRun(null!));
        Assert.Throws<ArgumentException>("blocks", () => RichContent.Create([null!]));
        Assert.Throws<ArgumentException>("items", () => new ListBlock(ListKind.Bulleted, "a", null!));
    }
}
