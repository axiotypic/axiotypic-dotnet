// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;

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
    public void EqualTextsHaveTheSamePartsStylesAndLinks()
    {
        var text = "a" + RichText.Strong("b");
        RichText[] others =
        [
            "ab", RichText.Strong("ab"), "a" + RichText.Emphasis("b"), "a" + RichText.Strong("c"), text + "c",
            "a" + RichText.Link("b", new Uri("https://example.com")), RichText.Empty,
        ];

        AssertEqual(text, RichText.FromRuns(new("a"), new("b", RunStyle.Strong)));
        AssertEqual(text, $"a{RichText.Strong("b")}");
        AssertEqual("a", "a");
        AssertEqual("", RichText.Empty);
        Assert.All(others, other => Assert.False(text == other || !(text != other) || text.Equals(other) || text.Equals((object)other)));
        Assert.False(text.Equals((object)"ab"));

        // A null comes from a variable, because the compiler knows the answer for the word.
        RichText?[] missing = [null, null];
        Assert.False(text.Equals(missing[0]) || text == missing[0] || missing[0] == text);
        Assert.True(missing[0] == missing[1]);

        static void AssertEqual(RichText left, RichText right)
        {
            Assert.True(left == right && !(left != right) && left.Equals(right) && left.Equals((object)right));
            Assert.Equal(left.GetHashCode(), right.GetHashCode());
        }
    }

    [Fact]
    public void HeadingsWithTheSameTextAndAlignmentAreEqual()
    {
        Assert.Equal(new TableHeading("Dose", CellAlignment.End), new TableHeading("Dose", CellAlignment.End));
        Assert.NotEqual(new TableHeading("Dose"), new TableHeading("Dose", CellAlignment.End));
        Assert.NotEqual(new TableHeading("Dose"), new TableHeading("Response"));
        Assert.Single(new HashSet<TableHeading> { new("Dose"), new("Dose") });
    }

    // Each of these made a string first, in the culture of the machine, and lost the style of the name.
    [Fact]
    public void AnInterpolatedStringKeepsItsStylesWhereverTextIsExpected()
    {
        var name = RichText.Code("dose");
        string? unit = null;
        RichText expected = "The " + name + " in mg";

        RichText text = $"The {name} in {"mg"}{unit}{(RichText?)null}";
        var table = new TableBlock([new($"The {name} in mg")], [[$"The {name} in mg"]])
        {
            Title = $"The {name} in mg",
            EmptyText = $"The {name} in mg",
            Notes = [$"The {name} in mg"],
        };

        Assert.All(
            [
                text, table.Columns[0].Text, table.Rows[0][0], table.Title, table.EmptyText, table.Notes[0],
                new ListBlock(ListKind.Bulleted, "a", $"The {name} in mg").Items[1],
                new ParagraphBlock($"The {name} in mg").Lines[0],
                "The " + (RichText)$"{name} in mg",
            ],
            found => Assert.Equal(expected, found));
        Assert.Equal("{The} dose", ((RichText)$"{{The}} {name}").ToString());
        Assert.Same(RichText.Empty.Runs.GetType(), ((RichText)$"{unit}").Runs.GetType());
        Assert.Empty(((RichText)$"{unit}").Runs);
    }

    // The package check compiles such a program and expects the build to fail. This finds a lost message sooner.
    [Fact]
    public void ANumberInTextIsAnErrorThatNamesOptionsText()
    {
        var obsolete = typeof(RichText).GetMethods().Single(method => method.IsGenericMethod).GetCustomAttribute<ObsoleteAttribute>();

        Assert.NotNull(obsolete);
        Assert.True(obsolete.IsError);
        Assert.Contains("options.Text", obsolete.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NobodySeesATextChange()
    {
        RichText text = $"a{RichText.Strong("b")}";
        Assert.Equal("ab", text.ToString());

        Assert.All<Action>(
            [
                () => text.AppendLiteral("c"), () => text.AppendFormatted("c"), () => text.AppendFormatted(text),
                () => RichText.Empty.AppendLiteral("c"), () => ((RichText)"a").AppendLiteral("c"), () => RichText.Strong("a").AppendLiteral("c"),
            ],
            add => Assert.Throws<InvalidOperationException>(add));
        Assert.Equal("ab", text.ToString());
        Assert.Empty(RichText.Empty.Runs);
    }

    [Fact]
    public async Task ThreadsThatReadATextFirstAllFindTheWholeOfIt()
    {
        var expected = "a" + RichText.Strong("b") + "c";
        var texts = Enumerable.Range(0, 2000).Select(_ => (RichText)$"a{RichText.Strong("b")}c").ToArray();
        using var start = new Barrier(4);
        var readers = Enumerable.Range(0, 4).Select(_ => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait(TestContext.Current.CancellationToken);
                return texts.All(text => text.Runs.SequenceEqual(expected.Runs));
            },
            TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default));

        Assert.All(await Task.WhenAll(readers), Assert.True);
    }

    [Fact]
    public void AStyleOrALinkCanGoOnANumberInTheCultureOfTheOptions()
    {
        var german = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") };
        var hebrew = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("he-IL") };
        var address = new Uri("https://example.com");

        Assert.Equal([new("24,8", RunStyle.Strong)], RichText.Strong(german.Text($"{24.8167:F1}")).Runs);
        Assert.Equal([new("24,8", RunStyle.Emphasis)], RichText.Emphasis(german.Text($"{24.8167:F1}")).Runs);
        Assert.Equal([new("24,8", RunStyle.Code)], RichText.Code(german.Text($"{24.8167:F1}")).Runs);
        Assert.Equal([new("24,8", Target: address)], RichText.Link(german.Text($"{24.8167:F1}"), address).Runs);
        // The writer keeps the invisible mark that .NET puts before the sign, so it still knows where the text came from.
        Assert.Equal("**\u200E-1.5**\n", MarkdownContentWriter.Render(RichText.Strong(hebrew.Text($"{-1.5}"))));
    }

    [Fact]
    public void AStyleReplacesAnyOtherButCodeAndKeepsLinks()
    {
        var address = new Uri("https://example.com");
        var text = "a" + RichText.Emphasis("b") + RichText.Code("c") + RichText.Link("d", address);

        Assert.Equal([new("ab", RunStyle.Strong), new("c", RunStyle.Code), new("d", RunStyle.Strong, address)], RichText.Strong(text).Runs);
        Assert.Equal([new("ab", RunStyle.Emphasis), new("c", RunStyle.Code), new("d", RunStyle.Emphasis, address)], RichText.Emphasis(text).Runs);
        Assert.Equal([new("abc", RunStyle.Code), new("d", RunStyle.Code, address)], RichText.Code(text).Runs);

        var other = new Uri("https://example.org");
        Assert.Equal(
            [new("a", Target: other), new("b", RunStyle.Emphasis, other), new("c", RunStyle.Code, other), new("d", Target: other)],
            RichText.Link(text, other).Runs);
        Assert.Throws<ArgumentException>("target", () => RichText.Link(RichText.Empty, new Uri("javascript:alert(1)")));
        Assert.Throws<ArgumentNullException>("text", () => RichText.Strong((RichText)null!));
        Assert.Throws<ArgumentNullException>("text", () => RichText.Link((RichText)null!, other));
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
