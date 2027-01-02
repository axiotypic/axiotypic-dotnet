// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Content.Tests;

/// <summary>A document whose function waits for data. Nothing takes its place before the function has finished.</summary>
public sealed class AwaitedDocumentTests : IDisposable
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private readonly string _root = Directory.CreateTempSubdirectory("axiotypic-content-").FullName;

    public static TheoryData<string> Formats => ["report.txt", "report.md", "report.html"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Images => Path.Combine(_root, "images");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task TheOldFileStaysUntilTheFunctionHasFinished(string name)
    {
        var path = Path.Combine(_root, name);
        Write(path, "old");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var saved = SaveAsync(
            path,
            async (page, token) =>
            {
                page.WriteLine("before");
                page.EndParagraph();
                await gate.Task.WaitAsync(token).ConfigureAwait(false);
                page.WriteLine("after");
            },
            Token);

        // The function has written its first line and now waits.
        Assert.False(saved.IsCompleted);
        Assert.Equal("old", Read(path));
        Assert.Equal(2, Files().Length);

        gate.SetResult();
        await saved.WaitAsync(s_limit, Token);

        // The same work without a wait gives the same bytes.
        var other = Path.Combine(_root, "other" + Path.GetExtension(name));
        Save(other, page =>
        {
            page.WriteLine("before");
            page.EndParagraph();
            page.WriteLine("after");
        });
        Assert.Contains("after", Read(path), StringComparison.Ordinal);
        Assert.Equal(ReadBytes(other), ReadBytes(path));
        File.Delete(other);
        Assert.Equal([name], Files());
        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheOldImagesStayUntilTheFunctionHasFinished(bool succeeds)
    {
        var (path, images) = (Path.Combine(_root, "report.md"), new ImageFolder(Images, "images"));
        MarkdownContentWriter.Save(path, page => page.Write(Figure("old")), images);
        var before = Contents();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var saved = MarkdownContentWriter.SaveWithImagesAsync(
            path,
            async (page, token) =>
            {
                page.Write(Figure("new"));
                await gate.Task.WaitAsync(token).ConfigureAwait(false);
                page.Write(Figure("second"));
            },
            images,
            cancellationToken: Token);

        // The new document and its first image wait beside the old ones.
        Assert.False(saved.IsCompleted);
        Assert.Equal(before, Contents().Where(file => !file.Name.EndsWith(".tmp", StringComparison.Ordinal)));
        Assert.Equal(before.Length + 2, Files().Length);

        if (succeeds)
        {
            gate.SetResult();
            Assert.Equal(
                [Path.Combine(Images, "dose.svg"), Path.Combine(Images, "dose-2.svg")], await saved.WaitAsync(s_limit, Token));
            Assert.Equal(
                [
                    ("images/dose-2.svg", "second"),
                    ("images/dose.svg", "new"),
                    ("report.md", "**Dose**\n\n![Points rise.](images/dose.svg)\n\n**Dose**\n\n![Points rise.](images/dose-2.svg)\n"),
                ],
                Contents());
        }
        else
        {
            var error = new InvalidOperationException("The data is missing.");
            gate.SetException(error);
            Assert.Same(error, await Record.ExceptionAsync(() => saved.WaitAsync(s_limit, Token)));
            Assert.Equal(before, Contents());
        }
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task AFailureAfterAWaitKeepsTheOldFileAndReachesTheCaller(string name)
    {
        var path = Path.Combine(_root, name);
        Write(path, "old");
        var error = new InvalidOperationException("The data is missing.");

        Assert.Same(error, await Record.ExceptionAsync(() => SaveAsync(
            path,
            async (page, _) =>
            {
                page.WriteLine(new string('a', 100_000));
                await Task.Yield();
                throw error;
            },
            Token)));
        Assert.Equal([(name, "old")], Contents());

        // A function can also fail before it gives a task. The error is still in the task of SaveAsync.
        var saved = SaveAsync(path, (_, _) => throw error, Token);
        Assert.Same(error, await Record.ExceptionAsync(() => saved));
        Assert.Equal([(name, "old")], Contents());
    }

    [Fact]
    public async Task TheCallerSeesTheFirstErrorIfTheCleanupFailsToo()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows does not delete a file that is open.");
        var path = Path.Combine(_root, "report.txt");
        Write(path, "old");
        var error = new InvalidOperationException("The data is missing.");

        Assert.Same(error, await Record.ExceptionAsync(() => TextContentWriter.SaveAsync(
            path,
            async (_, _) =>
            {
                // A directory takes the name of the new file, so the file cannot be deleted.
                var pending = Assert.Single(Directory.GetFiles(_root, "*.tmp"));
                File.Delete(pending);
                _ = Directory.CreateDirectory(pending);
                await Task.Yield();
                throw error;
            },
            cancellationToken: Token)));

        Assert.Equal([("report.txt", "old")], Contents());
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task ACanceledTokenStopsTheSaveBeforeTheWork(string name)
    {
        var path = Path.Combine(_root, name);
        var saved = SaveAsync(
            path,
            (_, _) =>
            {
                Assert.Fail("The work started.");
                return Task.CompletedTask;
            },
            new CancellationToken(canceled: true));

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => saved);
        Assert.True(saved.IsCanceled);
        Assert.Empty(Files());
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task ACancellationDuringAWaitKeepsTheOldFile(string name)
    {
        var path = Path.Combine(_root, name);
        Write(path, "old");
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var saved = SaveAsync(
            path,
            async (page, token) =>
            {
                page.WriteLine("new");
                await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
            },
            source.Token);

        Assert.False(saved.IsCompleted);
        await source.CancelAsync();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => saved.WaitAsync(s_limit, Token));

        Assert.Equal(source.Token, error.CancellationToken);
        Assert.True(saved.IsCanceled);
        Assert.Equal([(name, "old")], Contents());
    }

    /// <summary>A function can ignore its token, or return early without an error. The document is discarded either way.</summary>
    [Fact]
    public async Task ACancellationThatTheFunctionDoesNotReportKeepsEveryOldFile()
    {
        var (path, images) = (Path.Combine(_root, "report.md"), new ImageFolder(Images, "images"));
        MarkdownContentWriter.Save(path, page => page.Write(Figure("old")), images);
        var before = Contents();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var saved = MarkdownContentWriter.SaveAsync(
            path,
            async (page, _) =>
            {
                page.Write(Figure("new"));
                await gate.Task.ConfigureAwait(false);
            },
            images,
            cancellationToken: source.Token);

        // The save waits for the function, which may still use the writer.
        await source.CancelAsync();
        Assert.False(saved.IsCompleted);
        Assert.Equal(before.Length + 2, Files().Length);

        gate.SetResult();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => saved.WaitAsync(s_limit, Token));
        Assert.Equal(before, Contents());
    }

    /// <summary>The end of a document that is discarded does not matter, so an error in it must not hide the cancellation.</summary>
    [Fact]
    public async Task ACancellationComesBeforeAnErrorAtTheEndOfTheDocument()
    {
        var path = Path.Combine(_root, "report.md");
        Write(path, "old");

        // UTF-8 has no form for half of a surrogate pair, so the text fails when the writer flushes it at the end.
        _ = await Assert.ThrowsAsync<EncoderFallbackException>(() => MarkdownContentWriter.SaveAsync(path, WriteHalfAPair, cancellationToken: Token));

        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var saved = MarkdownContentWriter.SaveAsync(
            path,
            async (page, token) =>
            {
                await WriteHalfAPair(page, token).ConfigureAwait(false);
                await source.CancelAsync().ConfigureAwait(false);
            },
            cancellationToken: source.Token);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => saved);
        Assert.True(saved.IsCanceled);
        Assert.Equal([("report.md", "old")], Contents());

        static Task WriteHalfAPair(MarkdownContentWriter page, CancellationToken token)
        {
            page.WriteBlock(new RawBlock("text/markdown", "\uD800", RichContent.Empty));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task ACancellationWhileTheDocumentEndsKeepsTheOldFile()
    {
        var path = Path.Combine(_root, "report.txt");
        Write(path, "old");
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var saved = SavedDocument.SaveAsync<ContentWriter>(
            path, (_, _) => Task.CompletedTask, (output, _) => new EndingWriter(output, source.Cancel), source.Token);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => saved);
        Assert.Equal([("report.txt", "old")], Contents());
    }

    [Fact]
    public async Task AnImageThatCannotTakeItsPlaceKeepsTheOldDocument()
    {
        // A directory has the name that the image needs.
        _ = Directory.CreateDirectory(Path.Combine(Images, "dose.svg", "x"));
        var path = Path.Combine(_root, "report.md");
        Write(path, "old");

        var error = await Record.ExceptionAsync(() => MarkdownContentWriter.SaveAsync(
            path,
            async (page, _) =>
            {
                await Task.Yield();
                page.Write(Figure("new"));
            },
            new ImageFolder(Images, "images"),
            cancellationToken: Token));

        Assert.True(error is IOException or UnauthorizedAccessException, $"{error}");
        Assert.Equal([("report.md", "old")], Contents());
    }

    /// <summary>An argument that is wrong fails at the call. Each of these calls drops the task, so an error in it would not show.</summary>
    [Fact]
    public async Task AnArgumentThatIsWrongFailsAtTheCall()
    {
        var path = Path.Combine(_root, "report.md");
        var images = new ImageFolder(Images, "images");
        Assert.Throws<ArgumentException>("path", () => { _ = TextContentWriter.SaveAsync(" ", Fail, cancellationToken: Token); });
        Assert.Throws<ArgumentNullException>("path", () => { _ = HtmlContentWriter.SaveAsync(null!, null, Fail, cancellationToken: Token); });
        Assert.Throws<ArgumentNullException>("write", () => { _ = MarkdownContentWriter.SaveAsync(path, null!, cancellationToken: Token); });
        Assert.Throws<ArgumentNullException>("write", () => { _ = MarkdownContentWriter.SaveWithImagesAsync(path, null!, images, cancellationToken: Token); });
        Assert.Throws<ArgumentNullException>("images", () => { _ = MarkdownContentWriter.SaveWithImagesAsync(path, Fail, null!, cancellationToken: Token); });
        Assert.Throws<ArgumentOutOfRangeException>(
            "callouts", () => { _ = MarkdownContentWriter.SaveAsync(path, Fail, callouts: (CalloutForm)3, cancellationToken: Token); });
        Assert.Throws<ArgumentOutOfRangeException>(
            "callouts", () => { _ = MarkdownContentWriter.SaveWithImagesAsync(path, Fail, images, callouts: (CalloutForm)3, cancellationToken: Token); });

        // Only the file system knows that a directory is missing, so that error is in the task. The work has not started either.
        var missing = TextContentWriter.SaveAsync(Path.Combine(_root, "missing", "report.txt"), Fail, cancellationToken: Token);
        _ = await Assert.ThrowsAsync<DirectoryNotFoundException>(() => missing);
        Assert.Empty(Files());

        static Task Fail(ContentWriter page, CancellationToken token)
        {
            Assert.Fail("The work started.");
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task EachFormatHasItsOptionsAndRefusesMoreAfterTheEnd()
    {
        var german = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") };
        var (text, part, document) = (Path.Combine(_root, "a.txt"), Path.Combine(_root, "b.html"), Path.Combine(_root, "c.qmd"));
        ContentWriter? kept = null;

        await TextContentWriter.SaveAsync(text, WriteNumber, german, Token);
        await HtmlContentWriter.SaveAsync(part, null, WriteNumber, german, Token);
        await MarkdownContentWriter.SaveAsync(document, WriteCallout, null, german, CalloutForm.Quarto, Token);
        Assert.Equal("::: {.callout-note}\n1,5\n:::\n", Read(document));
        Assert.Empty(await MarkdownContentWriter.SaveWithImagesAsync(
            document, WriteCallout, new ImageFolder(Images, "images"), german, CalloutForm.GitHub, Token));

        Assert.Equal("1,5\n", Read(text));
        Assert.Equal("<p>1,5</p>\n", Read(part));
        Assert.Equal("> [!NOTE]\n> 1,5\n", Read(document));
        Assert.Throws<ObjectDisposedException>(() => kept!.WriteLine("a"));

        async Task WriteNumber(ContentWriter page, CancellationToken token)
        {
            Assert.Equal(Token, token);
            await Task.Yield();
            kept = page;
            page.WriteLine($"{1.5}");
        }

        static async Task WriteCallout(ContentWriter page, CancellationToken token)
        {
            await Task.Yield();
            page.WriteBlock(new CalloutBlock(CalloutKind.Note, page.Options.Text($"{1.5}")));
        }
    }

    private static ImageBlock Figure(string content) =>
        new("Points rise.", ImageSource.Svg(output => output.Write(Encoding.UTF8.GetBytes(content)))) { Title = "Dose" };

    private static Task SaveAsync(string path, Func<ContentWriter, CancellationToken, Task> write, CancellationToken cancellationToken) =>
        Path.GetExtension(path) switch
        {
            ".md" => MarkdownContentWriter.SaveAsync(path, write, cancellationToken: cancellationToken),
            ".html" => HtmlContentWriter.SaveAsync(path, new HtmlPage("Dose study"), write, cancellationToken: cancellationToken),
            _ => TextContentWriter.SaveAsync(path, write, cancellationToken: cancellationToken),
        };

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

    /// <summary>Each file below the root, in order, with its text. A new file can still be open for writing.</summary>
    private (string Name, string Text)[] Contents() => [.. Files().Select(name => (name, Read(Path.Combine(_root, name))))];

    private static void Write(string path, string text) => File.WriteAllText(path, text);

    private static byte[] ReadBytes(string path) => File.ReadAllBytes(path);

    private static string Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(file);
        return reader.ReadToEnd();
    }

    /// <summary>Does something while the document ends.</summary>
    private sealed class EndingWriter(TextWriter output, Action end) : ContentWriter(output, null)
    {
        protected override void WriteCore(Block block)
        {
        }

        protected override void WriteEnd() => end();
    }
}
