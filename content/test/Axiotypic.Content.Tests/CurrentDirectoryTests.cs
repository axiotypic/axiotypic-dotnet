// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Content.Tests;

/// <summary>A program that changes its directory while a save waits for data. No other test may run at the same time.</summary>
[Collection(nameof(CurrentDirectoryTests))]
[CollectionDefinition(nameof(CurrentDirectoryTests), DisableParallelization = true)]
public sealed class CurrentDirectoryTests : IDisposable
{
    private readonly string _previous = Environment.CurrentDirectory;
    private readonly string _root = Directory.CreateTempSubdirectory("axiotypic-content-").FullName;

    public void Dispose()
    {
        Environment.CurrentDirectory = _previous;
        Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADocumentAndItsImagesStartFromTheDirectoryOfTheCall(bool givesImages)
    {
        var token = TestContext.Current.CancellationToken;
        var start = Directory.CreateDirectory(Path.Combine(_root, "start")).FullName;
        var later = Directory.CreateDirectory(Path.Combine(_root, "later")).FullName;
        var images = new ImageFolder("images", "images");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Environment.CurrentDirectory = start;
        var saved = givesImages
            ? MarkdownContentWriter.SaveWithImagesAsync("report.md", WriteAsync, images, cancellationToken: token)
            : MarkdownContentWriter.SaveAsync("report.md", WriteAsync, images, cancellationToken: token);
        Environment.CurrentDirectory = later;
        gate.SetResult();
        await saved.WaitAsync(TimeSpan.FromSeconds(30), token);

        Assert.Equal("![Points rise.](images/figure.svg)\n", Read("report.md"));
        Assert.Equal("new", Read("images/figure.svg"));
        Assert.Empty(Directory.GetFileSystemEntries(later));
        if (saved is Task<System.Collections.Immutable.ImmutableArray<string>> withImages)
        {
            // Each path has the form that the caller gave, as from SaveWithImages.
            var paths = await withImages.ConfigureAwait(true);
            Assert.Equal([Path.Combine("images", "figure.svg")], paths);
        }

        string Read(string name) => File.ReadAllText(Path.Combine(start, name));

        async Task WriteAsync(MarkdownContentWriter page, CancellationToken cancellationToken)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            Assert.Same(images, page.Images);
            page.Write(new ImageBlock("Points rise.", ImageSource.Svg(output => output.Write(Encoding.UTF8.GetBytes("new")))));
        }
    }
}
