// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Tests;

/// <summary>The files that a Markdown document puts beside itself, and the links to them.</summary>
public sealed class ImageFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("axiotypic-content-").FullName;

    private string Images => Path.Combine(_root, "docs", "images");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void AnImageIsAFileAndTheDocumentLinksToIt()
    {
        var markdown = Write("images", page =>
        {
            page.WriteLine("Before.");
            page.Write(new ImageBlock("Points [rise] at a@b.example.", ImageSource.Svg(output => output.Write("<svg/>"u8))) { Title = "Response by dose" });
            page.Write(new ImageBlock("Points fall.", ImageSource.Png(output => output.WriteByte(1))));
        });

        Assert.Equal(
            """
            Before.

            **Response by dose**

            ![Points \[rise\] at a\@b.example.](images/response-by-dose.svg)

            ![Points fall.](images/figure.png)

            """.ReplaceLineEndings("\n"),
            markdown);
        Assert.Equal(["figure.png", "response-by-dose.svg"], Files());
        Assert.Equal("<svg/>", File.ReadAllText(Path.Combine(Images, "response-by-dose.svg")));
    }

    [Theory]
    [InlineData("con", "figure-con")]
    [InlineData("COM1", "figure-com1")]
    [InlineData("LPT9.txt", "lpt9-txt")]
    [InlineData("../../x", "x")]
    [InlineData("/etc/passwd", "etc-passwd")]
    [InlineData(@"C:\Windows\x", "c-windows-x")]
    [InlineData("a.svg\0.exe", "a-svg-exe")]
    [InlineData("!?*<>|:\"", "figure")]
    [InlineData("東京", "figure")]
    [InlineData("", "figure")]
    [InlineData(null, "figure")]
    public void ATitleGivesASafeNameInsideTheDirectory(string? title, string expected)
    {
        _ = Write("images", page => page.Write(Figure(title)));

        Assert.Equal([expected + ".svg"], Files());
        Assert.Equal([Path.Combine(Images, expected + ".svg")], Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void ALongTitleGivesANameOf60Characters()
    {
        var title = new string('a', 300);
        _ = Write("images", page =>
        {
            page.Write(Figure(title));
            page.Write(Figure(title));
            page.Write(Figure(new string('b', 59) + " c"));
        });

        Assert.Equal([new string('a', 58) + "-2.svg", new string('a', 60) + ".svg", new string('b', 59) + ".svg"], Files());
    }

    [Fact]
    public void ImagesWithOneTitleGetFilesOfTheirOwnEvenIfAnotherTitleHasTheNumber()
    {
        var markdown = Write("images", page =>
        {
            page.Write(Figure("a 2"));
            page.Write(Figure("A"));
            page.Write(Figure("a"));
            page.Write(Figure("a!"));
            page.Write(Figure("a-2"));
        });

        Assert.Equal(["a-2-2.svg", "a-2.svg", "a-3.svg", "a-4.svg", "a.svg"], Files());
        Assert.All(Files(), name => Assert.Contains($"](images/{name})", markdown, StringComparison.Ordinal));
    }

    [Fact]
    public void AnotherRunReplacesTheFiles()
    {
        for (var run = 1; run <= 2; run++)
        {
            var text = $"<svg>{run}</svg>";
            _ = Write("images", page => page.Write(new ImageBlock("a", ImageSource.Svg(output => output.Write(System.Text.Encoding.UTF8.GetBytes(text))))));
        }

        Assert.Equal(["figure.svg"], Files());
        Assert.Equal("<svg>2</svg>", File.ReadAllText(Path.Combine(Images, "figure.svg")));
    }

    [Fact]
    public void ALinkInTheDirectoryIsReplacedAndNotFollowed()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets only some users make a symbolic link.");
        var outside = Path.Combine(_root, "outside.txt");
        File.WriteAllText(outside, "kept");
        _ = Directory.CreateDirectory(Images);
        _ = File.CreateSymbolicLink(Path.Combine(Images, "figure.svg"), outside);
        _ = Write("images", page => page.Write(Figure(null)));

        Assert.Equal("kept", File.ReadAllText(outside));
        Assert.Equal("<svg/>", File.ReadAllText(Path.Combine(Images, "figure.svg")));
    }

    [Theory]
    [InlineData("", "figure.svg")]
    [InlineData("images/", "images/figure.svg")]
    [InlineData("../my images", "../my%20images/figure.svg")]
    [InlineData("a%20b/50%", "a%20b/50%25/figure.svg")]
    [InlineData("report:2026", "report%3A2026/figure.svg")]
    [InlineData("//images", "/images/figure.svg")]
    [InlineData("///", "/figure.svg")]
    [InlineData("a&copy;", "a&amp;copy;/figure.svg")]
    [InlineData("C#/a?(b)", @"C%23/a%3F\(b\)/figure.svg")]
    [InlineData("a)<b>\"\n\\é", @"a\)%3Cb%3E%22%0A%5C%C3%A9/figure.svg")]
    public void ThePathInTheLinkIsEscaped(string path, string expected) =>
        Assert.Equal($"![a]({expected})\n", Write(path, page => page.Write(new ImageBlock("a", ImageSource.Svg(_ => { })))));

    [Fact]
    public void AnImageThatFailsLeavesTheTextBeforeItAndNothingOfItsOwn()
    {
        var markdown = Write("images", page =>
        {
            page.WriteLine("Before.");
            page.Write("An open line");
            Assert.Throws<InvalidOperationException>(() => page.Write(new ImageBlock("Points rise.", ImageSource.Svg(output =>
            {
                output.Write("<svg>"u8);
                throw new InvalidOperationException();
            }))
            {
                Title = "Dose",
            }));
            page.WriteLine("After.");
        });

        Assert.Equal("Before.\\\nAn open line\n\nAfter.\n", markdown);
        Assert.False(Directory.Exists(Images));
    }

    [Fact]
    public void AFileThatCannotBeSavedLeavesNoPartOfIt()
    {
        // A directory has the name that the image needs.
        _ = Directory.CreateDirectory(Path.Combine(Images, "figure.svg", "x"));
        var markdown = Write("images", page =>
        {
            page.WriteLine("Before.");
            Assert.ThrowsAny<Exception>(() => page.Write(Figure(null)));
        });

        Assert.Equal("Before.\n", markdown);
        Assert.Empty(Directory.GetFiles(Images));
    }

    [Fact]
    public void AFailedSaveLeavesTheNameAvailableForAnotherAttempt()
    {
        var blocked = Directory.CreateDirectory(Path.Combine(Images, "dose-2.svg"));
        var markdown = Write("images", page =>
        {
            page.Write(Figure("Dose"));
            var error = Record.Exception(() => page.Write(Figure("Dose")));
            Assert.True(error is IOException or UnauthorizedAccessException, $"{error}");

            blocked.Delete();
            page.Write(Figure("Dose"));
        });

        Assert.Equal(["dose-2.svg", "dose.svg"], Files());
        Assert.Contains("](images/dose-2.svg)", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void AFunctionThatClosesTheStreamDoesNoHarm()
    {
        _ = Write("images", page => page.Write(new ImageBlock("a", ImageSource.Svg(output =>
        {
            using (output)
            {
                output.Write("<svg/>"u8);
            }
        }))));

        Assert.Equal("<svg/>", File.ReadAllText(Path.Combine(Images, "figure.svg")));
    }

    [Fact]
    public void AFolderNeedsADirectoryAndAPath()
    {
        Assert.Throws<ArgumentException>("directory", () => new ImageFolder(" ", "images"));
        Assert.Throws<ArgumentNullException>("linkPath", () => new ImageFolder("images", null!));
    }

    private static ImageBlock Figure(string? title) => new("a", ImageSource.Svg(output => output.Write("<svg/>"u8))) { Title = title };

    private string[] Files() => [.. Directory.GetFiles(Images).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    /// <summary>Writes a document whose images go in the directory of this test.</summary>
    private string Write(string linkPath, Action<MarkdownContentWriter> write)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new MarkdownContentWriter(output) { Images = new ImageFolder(Images, linkPath) })
        {
            write(page);
        }

        return output.ToString();
    }
}
