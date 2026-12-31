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

    private static ImageBlock Figure(string content) =>
        new("Points rise.", ImageSource.Svg(output => output.Write(System.Text.Encoding.UTF8.GetBytes(content)))) { Title = "Dose" };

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

    private sealed class Failure : IContentSource
    {
        public RichContent ToContent(ContentOptions options) => throw new InvalidOperationException();
    }
}
