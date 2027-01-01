// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.RegularExpressions;

namespace Axiotypic.Content.Tests;

/// <summary>The pages that a <see cref="ConsoleContentWriter"/> saves for its figures. The settings describe the terminal.</summary>
public sealed partial class SavedFigureTests : IDisposable
{
    private static readonly TerminalSettings s_terminal = new() { Width = 20, UsesEscapes = true };
    private static readonly TerminalSettings s_terminalWithoutEscapes = new() { Width = 20 };
    private static readonly TerminalSettings s_redirected = new();

    private readonly string _root = Directory.CreateTempSubdirectory("axiotypic-content-").FullName;

    private string Temporary => Path.Combine(_root, "temporary");

    private string Chosen => Path.Combine(_root, "reports", "figures");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void ATerminalGetsTheDescriptionAndALinkWhoseTextIsTheFullPath()
    {
        var text = Write(s_terminal, page =>
        {
            page.WriteLine("Before.");
            page.Write(Figure("Response by dose"));
            page.WriteLine("After.");
        });

        // The path is wider than the terminal and stays whole.
        var path = Path.Combine(Temporary, "response-by-dose.html");
        var address = Sequence.Match(text).Groups["address"].Value;
        Assert.Equal(
            $"Before.\n\n\e[1mResponse by dose\e[22m\nPoints rise with the\ndose.\n\e]8;;{address}\e\\{path}\e]8;;\e\\\n\nAfter.\n",
            text);
        Assert.Equal(new Uri(path).AbsoluteUri, address);
        Assert.Equal([path], AllFiles());
    }

    [Fact]
    public void ATerminalWithoutEscapesGetsThePathAlone() =>
        Assert.Equal(
            $"Points rise with the\ndose.\n{Path.Combine(Temporary, "figure.html")}\n",
            Write(s_terminalWithoutEscapes, page => page.Write(Figure(null))));

    [Fact]
    public void ThePageHasTheFigureItsTitleItsDescriptionAndItsTablesAndNoScript()
    {
        var figure = new ImageBlock("Points <rise>.", ImageSource.Svg(output => output.Write("<svg><script>alert(1)</script></svg>"u8)))
        {
            Title = "A <script>alert(1)</script>",
            Data = RichContent.Create(
                new HeadingBlock(1, "Layer 1"),
                new TableBlock([new("Dose"), new("Mean", CellAlignment.End)], [["10", "<b>"]])),
        };
        _ = Write(s_terminal, page => page.Write(figure));

        var html = File.ReadAllText(Assert.Single(AllFiles()));
        Assert.StartsWith("<!DOCTYPE html>\n", html, StringComparison.Ordinal);
        Assert.Contains("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:;", html, StringComparison.Ordinal);
        Assert.Contains("<title>A &lt;script&gt;alert(1)&lt;/script&gt;</title>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        var image = Convert.ToBase64String("<svg><script>alert(1)</script></svg>"u8);
        Assert.Equal(
            $"""
            <body>
            <h1>A &lt;script&gt;alert(1)&lt;/script&gt;</h1>
            <figure><img alt="Points &lt;rise&gt;." src="data:image/svg+xml;base64,{image}"></figure>
            <p>Points &lt;rise&gt;.</p>
            <h2>Layer 1</h2>
            <table>
            <thead>
            <tr><th scope="col" style="text-align:start">Dose</th><th scope="col" style="text-align:end">Mean</th></tr>
            </thead>
            <tbody>
            <tr><td>10</td><td style="text-align:end">&lt;b&gt;</td></tr>
            </tbody>
            </table>
            </body>
            </html>

            """.ReplaceLineEndings("\n"),
            html[html.IndexOf("<body>", StringComparison.Ordinal)..]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void AFigureWithoutATitleGivesAPageWithoutAHeading(string? title)
    {
        _ = Write(s_terminal, page => page.Write(Figure(title)));

        var html = File.ReadAllText(Path.Combine(Temporary, "figure.html"));
        Assert.Contains("<title>Figure</title>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<h1>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void FiguresWithOneTitleGetFilesOfTheirOwnInOneTemporaryDirectory()
    {
        var made = 0;
        var text = Write(
            s_terminal,
            page =>
            {
                page.Write(Figure("Dose"));
                page.Write(Figure("Dose"));

                // A page can hold markup that a terminal cannot show, with a figure in its place.
                page.Write(new RawBlock("text/html", "<hr>", RichContent.Create(Figure("dose!"))));
            },
            makeTemporary: () =>
            {
                made++;
                return Directory.CreateDirectory(Temporary).FullName;
            });

        Assert.Equal(1, made);
        string[] expected = [Path.Combine(Temporary, "dose-2.html"), Path.Combine(Temporary, "dose-3.html"), Path.Combine(Temporary, "dose.html")];
        Assert.Equal(expected, AllFiles());
        Assert.All(expected, path => Assert.Contains(path, text, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RedirectedOutputSavesNothingAndMakesNoDirectoryOrImage(bool choosesDirectory)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new ConsoleContentWriter(output)
        {
            FileDirectory = choosesDirectory ? Chosen : null,
            MakeTemporaryDirectory = () => throw new InvalidOperationException("No directory is needed."),
        })
        {
            page.Write(FailingFigure());
        }

        Assert.Equal("Dose\nPoints rise.\n", output.ToString());
        Assert.Empty(Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public void NeverSavesNothingAtATerminal()
    {
        Assert.Equal("Dose\nPoints rise.\n", Write(s_terminalWithoutEscapes, page => page.Write(FailingFigure()), SavedFiles.Never, Chosen));
        Assert.Empty(Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public void AlwaysSavesFromRedirectedOutputToo()
    {
        Assert.Equal(
            $"Points rise with the dose.\n{Path.Combine(Temporary, "figure.html")}\n",
            Write(s_redirected, page => page.Write(Figure(null)), SavedFiles.Always));
        Assert.Equal(
            $"Points rise with the dose.\n{Path.Combine(Chosen, "figure.html")}\n",
            Write(s_redirected, page => page.Write(Figure(null)), SavedFiles.Always, Chosen));
    }

    [Fact]
    public void AWriterWithoutFiguresMakesNoDirectory()
    {
        _ = Write(s_terminal, page => page.WriteLine("Text."), SavedFiles.Always, Chosen);
        _ = Write(s_terminal, page => page.WriteLine("Text."), SavedFiles.Always);

        Assert.Empty(Directory.GetFileSystemEntries(_root));
    }

    // This is the only test that uses the real temporary directory.
    [Fact]
    public void OnlyTheUserCanReadTheTemporaryDirectory()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new ConsoleContentWriter(output) { Files = SavedFiles.Always })
        {
            page.Write(Figure(null));
        }

        var path = output.ToString().Split('\n')[1];
        var directory = Path.GetDirectoryName(path)!;
        try
        {
            Assert.True(File.Exists(path));
            Assert.StartsWith("axiotypic-", Path.GetFileName(directory), StringComparison.Ordinal);
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(directory));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ATemporaryDirectoryThatCannotBeMadeGivesTheReasonInPlaceOfThePath()
    {
        // A file has the name that a directory on the way needs.
        var blocked = Path.Combine(_root, "file");
        File.WriteAllText(blocked, "");
        var text = Write(
            s_redirected,
            page =>
            {
                page.Write(Figure("Dose"));
                page.WriteLine("After.");
            },
            SavedFiles.Always,
            makeTemporary: () => Directory.CreateDirectory(Path.Combine(blocked, "a")).FullName);

        Assert.Matches(@"^Dose\nPoints rise with the dose\.\nThe figure could not be saved\. [^\n]+\n\nAfter\.\n$", text);
        Assert.Equal([blocked], AllFiles());
    }

    // A program that cleans up can remove the directory. Making it again under its name would give it ordinary permissions.
    [Fact]
    public void ATemporaryDirectoryThatIsGoneIsNotMadeAgainAndTheNextFigureGetsAnother()
    {
        var made = 0;
        var text = Write(
            s_redirected,
            page =>
            {
                page.Write(Figure("a"));
                Directory.Delete(Temporary + "1", recursive: true);
                page.Write(Figure("b"));
                Assert.False(Directory.Exists(Temporary + "1"));
                page.Write(Figure("c"));
            },
            SavedFiles.Always,
            makeTemporary: () => Directory.CreateDirectory($"{Temporary}{++made}").FullName);

        Assert.Contains("\n\nb\nPoints rise with the dose.\nThe figure could not be saved. ", text, StringComparison.Ordinal);
        Assert.Equal([Path.Combine(Temporary + "2", "c.html")], AllFiles());
    }

    [Fact]
    public void AFileThatCannotBeSavedInATemporaryDirectoryLeavesNoPartAndTheNextFigureIsSaved()
    {
        // A directory has the name of the first page, so the error comes after the whole page is on the disk.
        _ = Directory.CreateDirectory(Path.Combine(Temporary, "a.html"));
        var text = Write(s_redirected, page =>
        {
            page.Write(Figure("a"));
            Assert.Empty(AllFiles());
            page.Write(Figure("b"));
        }, SavedFiles.Always);

        Assert.Matches(@"^a\nPoints rise with the dose\.\nThe figure could not be saved\. [^\n]+\n\nb\n", text);
        Assert.Equal([Path.Combine(Temporary, "b.html")], AllFiles());
    }

    [Fact]
    public void AnErrorInAChosenDirectoryReachesTheCallerAndLeavesNoPartOfTheFigure()
    {
        _ = Directory.CreateDirectory(Path.Combine(Chosen, "a.html"));
        var text = Write(
            s_redirected,
            page =>
            {
                page.WriteLine("Before.");
                var error = Record.Exception(() => page.Write(Figure("a")));
                Assert.True(error is IOException or UnauthorizedAccessException, $"{error}");
                page.WriteLine("After.");
            },
            SavedFiles.Always,
            Chosen);

        Assert.Equal("Before.\n\nAfter.\n", text);
        Assert.Empty(AllFiles());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnErrorOfTheFigureReachesTheCallerAndMakesNoDirectory(bool choosesDirectory)
    {
        var text = Write(
            s_terminal,
            page =>
            {
                Assert.Throws<IOException>(() => page.Write(FailingFigure()));
                page.WriteLine("After.");
            },
            directory: choosesDirectory ? Chosen : null);

        Assert.Equal("After.\n", text);
        Assert.Empty(Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public void AnotherWriterReplacesTheFilesInAChosenDirectory()
    {
        for (var run = 1; run <= 2; run++)
        {
            var description = $"Run {run}.";
            _ = Write(s_terminal, page => page.Write(new ImageBlock(description, ImageSource.Svg(_ => { }))), directory: Chosen);
        }

        Assert.Contains("<p>Run 2.</p>", File.ReadAllText(Assert.Single(AllFiles())), StringComparison.Ordinal);
    }

    // Windows allows neither name.
    [Fact]
    public void APathCannotActOnTheTerminal()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows does not allow a control character in a name.");
        var directory = Path.Combine(_root, "a\e]0;x\a\u202E\n b#%41?\\");
        var text = Write(s_terminal, page => page.Write(Figure(null)), directory: directory);

        var link = Sequence.Match(text);
        Assert.Equal($"file://{_root}/a%1B%5D0%3Bx%07%E2%80%AE%0A%20b%23%2541%3F%5C/figure.html", link.Groups["address"].Value);
        Assert.Equal($"{_root}/a\\u001B]0;x\\u0007\\u202E\\n b#%41?\\/figure.html", link.Groups["text"].Value);
        Assert.Equal("Points rise with the\ndose.\n\n", text.Remove(link.Index, link.Length));
        Assert.Equal(Path.Combine(directory, "figure.html"), Uri.UnescapeDataString(link.Groups["address"].Value["file://".Length..]));
        Assert.True(File.Exists(Path.Combine(directory, "figure.html")));
    }

    [Theory]
    [InlineData("/tmp/a b/x.html", false, "file:///tmp/a%20b/x.html")]
    [InlineData(@"C:\Users\Zoë\50%25\x.html", true, "file:///C:/Users/Zo%C3%AB/50%2525/x.html")]
    [InlineData(@"\\server\share\x.html", true, null)]
    [InlineData(@"\\?\C:\x.html", true, null)]
    public void OnlyAFileOnThisComputerHasAnAddress(string path, bool isWindows, string? expected) =>
        Assert.Equal(expected, LinkAddress.OfSavedFile(path, isWindows));

    [Fact]
    public void ACharacterThatTheTerminalLacksIsReplacedInThePath()
    {
        var text = Write(new() { Encoding = Encoding.ASCII, UsesEscapes = true }, page => page.Write(Figure(null)), directory: Path.Combine(_root, "é"));

        Assert.EndsWith(Path.Combine(_root, "?", "figure.html"), Sequence.Match(text).Groups["text"].Value, StringComparison.Ordinal);
        Assert.Contains("/%C3%A9/figure.html", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("us-ascii", "caf\u00E9", false)]
    [InlineData("iso-8859-1", "caf\u00E9", true)]
    [InlineData("utf-8", "caf\u00E9", true)]
    [InlineData("us-ascii", "50% #1", true)]
    [InlineData("utf-8", "a\u202Eb", false)]
    public void WithoutALinkAPathThatCannotBeShownGivesWayToAnAddressThatOpensThePage(string encoding, string name, bool isShown)
    {
        var directory = Path.Combine(_root, name);
        var text = Write(
            new() { Encoding = Encoding.GetEncoding(encoding) }, page => page.Write(Figure(null)), SavedFiles.Always, directory);

        var shown = text.Split('\n')[^2];
        Assert.Equal(!isShown, shown.StartsWith("file:///", StringComparison.Ordinal));
        Assert.Equal(!isShown, shown.Contains('%', StringComparison.Ordinal) && !shown.Contains("50% #1", StringComparison.Ordinal));
        var path = isShown ? shown : new Uri(shown).LocalPath;
        Assert.Equal(Path.Combine(directory, "figure.html"), path);
        Assert.Contains("<figure>", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void TheDirectoryIsAFullPathAndTheSettingsAreChecked()
    {
        using var page = new ConsoleContentWriter(TextWriter.Null) { FileDirectory = "figures" };

        Assert.Equal(Path.Combine(Environment.CurrentDirectory, "figures"), page.FileDirectory);
        Assert.Equal(SavedFiles.AtTerminal, page.Files);
        Assert.Throws<ArgumentException>("value", () => new ConsoleContentWriter(TextWriter.Null) { FileDirectory = " " });
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new ConsoleContentWriter(TextWriter.Null) { Files = (SavedFiles)3 });
    }

    private static ImageBlock Figure(string? title) =>
        new("Points rise with the dose.", ImageSource.Svg(output => output.Write("<svg/>"u8))) { Title = title };

    /// <summary>A figure whose own function fails, with the type of error that a full disk gives.</summary>
    private static ImageBlock FailingFigure() =>
        new("Points rise.", ImageSource.Svg(_ => throw new IOException("The figure failed."))) { Title = "Dose" };

    private string[] AllFiles() => [.. Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    private string Write(
        TerminalSettings terminal,
        Action<ConsoleContentWriter> write,
        SavedFiles files = SavedFiles.AtTerminal,
        string? directory = null,
        Func<string>? makeTemporary = null)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new ConsoleContentWriter(output)
        {
            Terminal = terminal,
            Files = files,
            FileDirectory = directory,
            MakeTemporaryDirectory = makeTemporary ?? (() => Directory.CreateDirectory(Temporary).FullName),
        })
        {
            write(page);
        }

        return output.ToString();
    }

    [GeneratedRegex(@"\x1B\]8;;(?<address>[!-~]+)\x1B\\(?<text>[^\x00-\x1F\x7F-\x9F]+)\x1B\]8;;\x1B\\")]
    private static partial Regex Sequence { get; }
}
