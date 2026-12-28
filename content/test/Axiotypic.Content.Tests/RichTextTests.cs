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
    public void PartsWithTheSameStyleBecomeOne()
    {
        var text = "a" + RichText.Strong("b") + RichText.Strong("c") + "" + RichText.Strong("") + "d" + "e";

        Assert.Equal([new("a"), new("bc", RunStyle.Strong), new("de")], text.Runs);
        Assert.Equal("abcde", text.ToString());
        Assert.Empty(((RichText)"").Runs);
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
