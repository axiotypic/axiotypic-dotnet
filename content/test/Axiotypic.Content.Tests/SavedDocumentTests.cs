// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.Versioning;

namespace Axiotypic.Content.Tests;

/// <summary>A document that takes its place only when it is complete.</summary>
public sealed class SavedDocumentTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("axiotypic-content-").FullName;

    public static TheoryData<string> Formats => ["report.txt", "report.md", "report.html"];

    private string Images => Path.Combine(_root, "images");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [MemberData(nameof(Formats))]
    public void AFailureKeepsTheOldFileAndLeavesNoOther(string name)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, "old");

        var error = Assert.Throws<InvalidOperationException>(() => Save(path, page =>
        {
            page.WriteHeading(1, "Results");
            page.WriteLine(new string('a', 100_000));
            throw new InvalidOperationException("The data is missing.");
        }));

        Assert.Equal("The data is missing.", error.Message);
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal([name], Files());
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void AFailureMakesNoFileIfThereWasNone(string name)
    {
        Assert.Throws<InvalidOperationException>(() => Save(Path.Combine(_root, name), page =>
        {
            page.WriteLine("a");
            page.Write(new Failure());
        }));

        Assert.Empty(Files());
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void TheNewFileTakesItsPlaceAtTheEnd(string name)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, new string('o', 1000));
        Save(path, page =>
        {
            page.WriteLine("Größe");
            Assert.Equal(new string('o', 1000), File.ReadAllText(path));
        });

        using var output = new StringWriter { NewLine = "\n" };
        using (ContentWriter page = Path.GetExtension(name) switch
        {
            ".md" => new MarkdownContentWriter(output),
            ".html" => new HtmlContentWriter(output) { Page = new HtmlPage("Dose study") },
            _ => new TextContentWriter(output),
        })
        {
            page.WriteLine("Größe");
        }

        // The bytes show that there is no mark at the start and that each line ends in the same way on every system.
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(output.ToString()), File.ReadAllBytes(path));
        Assert.Equal([name], Files());
        using var other = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Fact]
    public void ADocumentHasTheFormOfCalloutThatTheCallerChose()
    {
        var path = Path.Combine(_root, "report.qmd");
        MarkdownContentWriter.Save(path, Write, callouts: CalloutForm.Quarto);
        Assert.Equal("::: {.callout-note}\na\n:::\n", File.ReadAllText(path));

        // Programs that were compiled before there was a choice call this overload.
        MarkdownContentWriter.Save(path, Write, null, null);
        Assert.Equal("> **Note:** a\n", File.ReadAllText(path));

        // A form that does not exist fails before the work, and keeps the old file.
        Assert.Throws<ArgumentOutOfRangeException>("callouts", () => MarkdownContentWriter.Save(
            path, _ => Assert.Fail("The document was written."), callouts: (CalloutForm)3));
        Assert.Equal("> **Note:** a\n", File.ReadAllText(path));

        static void Write(MarkdownContentWriter page) => page.WriteBlock(new CalloutBlock(CalloutKind.Note, "a"));
    }

    [Fact]
    public void AFailureAlsoKeepsTheOldImages()
    {
        var path = Path.Combine(_root, "report.md");
        var images = new ImageFolder(Images, "images");
        MarkdownContentWriter.Save(path, page => page.Write(Figure("old")), images);
        var document = File.ReadAllText(path);

        Assert.Throws<InvalidOperationException>(() => MarkdownContentWriter.Save(
            path,
            page =>
            {
                page.Write(Figure("new"));
                page.Write(Figure("new"));
                throw new InvalidOperationException();
            },
            images));

        Assert.Equal("**Dose**\n\n![Points rise.](images/dose.svg)\n", document);
        Assert.Equal(document, File.ReadAllText(path));
        Assert.Equal("old", File.ReadAllText(Path.Combine(Images, "dose.svg")));
        Assert.Equal(["images/dose.svg", "report.md"], Files());

        MarkdownContentWriter.Save(path, page => page.Write(Figure("new")), images);
        Assert.Equal("new", File.ReadAllText(Path.Combine(Images, "dose.svg")));
        Assert.Equal(["images/dose.svg", "report.md"], Files());
    }

    [Fact]
    public void AnImageThatTheCallerSkipsLeavesNoPartAndTakesNoName()
    {
        var path = Path.Combine(_root, "report.md");
        MarkdownContentWriter.Save(
            path,
            page =>
            {
                Assert.Throws<InvalidOperationException>(() => page.Write(
                    new ImageBlock("a", ImageSource.Svg(_ => throw new InvalidOperationException())) { Title = "Dose" }));
                page.Write(Figure("new"));
            },
            new ImageFolder(Images, "images"));

        Assert.Equal(["images/dose.svg", "report.md"], Files());
    }

    [Fact]
    public void AnImageThatCannotTakeItsPlaceKeepsTheOldDocument()
    {
        // A directory has the name that the image needs.
        _ = Directory.CreateDirectory(Path.Combine(Images, "dose.svg", "x"));
        var path = Path.Combine(_root, "report.md");
        File.WriteAllText(path, "old");

        var error = Record.Exception(() => MarkdownContentWriter.Save(path, page => page.Write(Figure("new")), new ImageFolder(Images, "images")));

        Assert.True(error is IOException or UnauthorizedAccessException, $"{error}");
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(["report.md"], Files());
    }

    /// <summary>The images take their places from the last to the first, so image B is new when image A fails.</summary>
    [Fact]
    public void AnImageThatCannotTakeItsPlaceBringsBackTheImagesThatDid()
    {
        var (path, images) = (Path.Combine(_root, "report.md"), new ImageFolder(Images, "images"));
        MarkdownContentWriter.Save(path, page => page.Write(Figure("old", "B")), images);
        File.WriteAllText(Path.Combine(Images, "other.svg"), "other");
        var before = Contents();

        // A directory has the name that the first image needs.
        _ = Directory.CreateDirectory(Path.Combine(Images, "a.svg"));
        var error = Record.Exception(() => MarkdownContentWriter.SaveWithImages(path, WriteThree, images));

        // Image C had no old file, so it must go away again.
        Assert.True(error is IOException or UnauthorizedAccessException, $"{error}");
        Assert.Equal(["images/b.svg", "images/other.svg", "report.md"], before.Select(file => file.Name));
        Assert.Equal(before, Contents());

        Directory.Delete(Path.Combine(Images, "a.svg"));
        Assert.Equal(
            [Path.Combine(Images, "a.svg"), Path.Combine(Images, "b.svg"), Path.Combine(Images, "c.svg")],
            MarkdownContentWriter.SaveWithImages(path, WriteThree, images));
        Assert.Equal(
            [("images/a.svg", "new"), ("images/b.svg", "new"), ("images/c.svg", "new"), ("images/other.svg", "other")],
            Contents().Where(file => file.Name is not "report.md"));

        static void WriteThree(MarkdownContentWriter page)
        {
            page.Write(Figure("new", "A"));
            page.Write(Figure("new", "B"));
            page.Write(Figure("new", "C"));
        }
    }

    [Fact]
    public void ADocumentThatCannotTakeItsPlaceBringsBackEveryImage()
    {
        var (path, images) = (Path.Combine(_root, "report.md"), new ImageFolder(Images, "images"));
        MarkdownContentWriter.Save(path, WriteTwo("old"), images);
        var before = Contents();

        var error = Record.Exception(() => MarkdownContentWriter.Save(
            path,
            page =>
            {
                WriteTwo("new")(page);

                // A directory takes the name of the document after Save has checked it.
                File.Move(path, Path.Combine(_root, "moved.md"));
                _ = Directory.CreateDirectory(path);
            },
            images));

        Assert.True(error is IOException or UnauthorizedAccessException, $"{error}");
        Directory.Delete(path);
        File.Move(Path.Combine(_root, "moved.md"), path);
        Assert.Equal(["images/dose-2.svg", "images/dose.svg", "report.md"], before.Select(file => file.Name));
        Assert.Equal(before, Contents());

        static Action<MarkdownContentWriter> WriteTwo(string content) => page =>
        {
            page.Write(Figure(content));
            page.Write(Figure(content));
        };
    }

    /// <summary>The old image already has its second name when the new one turns out to be missing.</summary>
    [Fact]
    public void ANewImageThatIsGoneLeavesTheOldOne()
    {
        var (path, images) = (Path.Combine(_root, "report.md"), new ImageFolder(Images, "images"));
        MarkdownContentWriter.Save(path, page => page.Write(Figure("old")), images);
        var before = Contents();

        Assert.Throws<FileNotFoundException>(() => MarkdownContentWriter.Save(
            path,
            page =>
            {
                page.Write(Figure("new"));
                File.Delete(Assert.Single(Directory.GetFiles(Images, "*.tmp")));
            },
            images));

        Assert.Equal(before, Contents());
    }

    [Fact]
    public void AFailureBringsBackALinkAsALink()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets only some users make a symbolic link.");
        var path = Path.Combine(_root, "report.md");
        File.WriteAllText(path, "old");
        File.WriteAllText(Path.Combine(_root, "shared.svg"), "shared");
        _ = Directory.CreateDirectory(Path.Combine(Images, "a.svg"));
        var link = Path.Combine(Images, "b.svg");
        _ = File.CreateSymbolicLink(link, Path.Combine("..", "shared.svg"));

        Assert.NotNull(Record.Exception(() => MarkdownContentWriter.Save(path, Write, new ImageFolder(Images, "images"))));

        Assert.Equal(Path.Combine("..", "shared.svg"), new FileInfo(link).LinkTarget);
        Assert.Equal([("images/b.svg", "shared"), ("report.md", "old"), ("shared.svg", "shared")], Contents());

        Directory.Delete(Path.Combine(Images, "a.svg"));
        MarkdownContentWriter.Save(path, Write, new ImageFolder(Images, "images"));
        Assert.Null(new FileInfo(link).LinkTarget);
        Assert.Equal(["images/a.svg", "images/b.svg", "report.md", "shared.svg"], Files());
        Assert.Equal("shared", File.ReadAllText(Path.Combine(_root, "shared.svg")));

        static void Write(MarkdownContentWriter page)
        {
            page.Write(Figure("new", "A"));
            page.Write(Figure("new", "B"));
        }
    }

    /// <summary>An image cannot replace a link to a directory, as it cannot replace a directory.</summary>
    [Theory]
    [InlineData("a.svg", "b.svg")]
    [InlineData("b.svg", "a.svg")]
    public void ALinkToADirectoryStaysAndTheOtherImageComesBack(string linked, string other)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets only some users make a symbolic link.");
        var path = Path.Combine(_root, "report.md");
        File.WriteAllText(path, "old");
        _ = Directory.CreateDirectory(Images);
        File.WriteAllText(Path.Combine(Images, other), "old");
        _ = Directory.CreateDirectory(Path.Combine(_root, "shared"));
        var link = Path.Combine(Images, linked);
        _ = File.CreateSymbolicLink(link, Path.Combine("..", "shared"));

        Assert.Throws<IOException>(() => MarkdownContentWriter.Save(
            path,
            page =>
            {
                page.Write(Figure("new", "A"));
                page.Write(Figure("new", "B"));
            },
            new ImageFolder(Images, "images")));

        Assert.Equal(Path.Combine("..", "shared"), new FileInfo(link).LinkTarget);
        Assert.Equal([($"images/{other}", "old"), ("report.md", "old")], Contents());
    }

    [Fact]
    public void AnImageThatAnotherProgramHasOpenKeepsEveryOldFileOnWindows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Other systems replace a file that is open.");
        var (path, images) = (Path.Combine(_root, "report.md"), new ImageFolder(Images, "images"));
        MarkdownContentWriter.Save(path, page => WriteTwo(page, "old"), images);
        var before = Contents();

        // The images take their places from the last to the first, so the second image is new when the first fails.
        using (new FileStream(Path.Combine(Images, "dose.svg"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = Record.Exception(() => MarkdownContentWriter.Save(path, page => WriteTwo(page, "new"), images));
            Assert.True(error is IOException or UnauthorizedAccessException, $"{error}");
        }

        Assert.Equal(before, Contents());

        static void WriteTwo(MarkdownContentWriter page, string content)
        {
            page.Write(Figure(content));
            page.Write(Figure(content));
        }
    }

    [Fact]
    public void AnImageThatIsReadOnlyKeepsEveryOldFileOnWindows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Other systems replace a file that is read-only.");
        var (path, images) = (Path.Combine(_root, "report.md"), new ImageFolder(Images, "images"));
        MarkdownContentWriter.Save(path, page => page.Write(Figure("old")), images);
        var before = Contents();
        var image = Path.Combine(Images, "dose.svg");
        File.SetAttributes(image, FileAttributes.ReadOnly);
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => MarkdownContentWriter.Save(path, page => page.Write(Figure("new")), images));
        }
        finally
        {
            File.SetAttributes(image, FileAttributes.Normal);
        }

        Assert.Equal(before, Contents());
    }

    [Fact]
    public void APathThatCannotWorkFailsBeforeTheWork()
    {
        var missing = Path.Combine(_root, "missing", "report.txt");
        _ = Directory.CreateDirectory(Images);

        var error = Assert.Throws<DirectoryNotFoundException>(() => TextContentWriter.Save(missing, _ => Assert.Fail("The work started.")));
        Assert.Contains(missing, error.Message, StringComparison.Ordinal);
        Assert.Throws<UnauthorizedAccessException>(() => TextContentWriter.Save(Images, _ => Assert.Fail("The work started.")));
        Assert.Throws<ArgumentException>("path", () => TextContentWriter.Save(" ", _ => Assert.Fail("The work started.")));
        Assert.Throws<ArgumentNullException>("path", () => HtmlContentWriter.Save(null!, null, _ => Assert.Fail("The work started.")));
        Assert.Throws<ArgumentNullException>("write", () => MarkdownContentWriter.Save(Path.Combine(_root, "report.md"), null!));
        Assert.Empty(Files());
    }

    [Fact]
    public void AFileThatNobodyCanWriteFailsBeforeTheWork()
    {
        Assert.SkipWhen(!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess, "This user can write any file.");
        var path = Path.Combine(_root, "report.txt");
        File.WriteAllText(path, "old");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => TextContentWriter.Save(path, _ => Assert.Fail("The work started.")));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(["report.txt"], Files());
    }

    [Theory]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite)]
    [UnsupportedOSPlatform("windows")]
    public void TheNewFileKeepsThePermissionsOfTheOldOne(UnixFileMode mode)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has other permissions.");
        var path = Path.Combine(_root, "report.txt");
        File.WriteAllText(path, "old");
        File.SetUnixFileMode(path, mode);
        TextContentWriter.Save(path, page =>
        {
            page.WriteLine("new");
            Assert.All(Directory.GetFiles(_root), file => Assert.Equal(mode, File.GetUnixFileMode(file)));
        });

        Assert.Equal("new\n", File.ReadAllText(path));
        Assert.Equal(mode, File.GetUnixFileMode(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALinkLeadsToTheNewFile(bool exists)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets only some users make a symbolic link.");
        var place = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "site")).FullName, "report.txt");
        var link = Path.Combine(_root, "latest.txt");
        _ = File.CreateSymbolicLink(link, Path.Combine("site", "report.txt"));
        if (exists)
        {
            File.WriteAllText(place, "old");
        }

        TextContentWriter.Save(link, page => page.WriteLine("new"));

        Assert.Equal("new\n", File.ReadAllText(place));
        Assert.Equal(Path.Combine("site", "report.txt"), new FileInfo(link).LinkTarget);
        Assert.Equal(["latest.txt", "site/report.txt"], Files());
    }

    [Fact]
    public void TheWriterHasTheOptionsAndRefusesMoreAfterTheEnd()
    {
        var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") };
        var path = Path.Combine(_root, "report.html");
        HtmlContentWriter? kept = null;
        HtmlContentWriter.Save(
            path,
            page: null,
            page =>
            {
                kept = page;
                page.WriteLine($"{1.5}");
            },
            options);

        Assert.Equal("<p>1,5</p>\n", File.ReadAllText(path));
        Assert.Throws<ObjectDisposedException>(() => kept!.WriteLine("a"));
    }

    private static ImageBlock Figure(string content, string title = "Dose") =>
        new("Points rise.", ImageSource.Svg(output => output.Write(System.Text.Encoding.UTF8.GetBytes(content)))) { Title = title };

    private static void Save(string path, Action<ContentWriter> write)
    {
        switch (Path.GetExtension(path))
        {
            case ".md":
                MarkdownContentWriter.Save(path, write);
                break;
            case ".html":
                HtmlContentWriter.Save(path, new HtmlPage("Dose study"), write);
                break;
            default:
                TextContentWriter.Save(path, write);
                break;
        }
    }

    private string[] Files() =>
        [.. Directory.GetFiles(_root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(_root, path).Replace('\\', '/')).Order(StringComparer.Ordinal)];

    /// <summary>Each file below the root, in order, with its text.</summary>
    private (string Name, string Text)[] Contents() => [.. Files().Select(name => (name, File.ReadAllText(Path.Combine(_root, name))))];

    private sealed class Failure : IContentSource
    {
        public RichContent ToContent(ContentOptions options) => throw new InvalidOperationException();
    }
}
