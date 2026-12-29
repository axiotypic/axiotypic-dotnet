// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Content;

/// <summary>The pages that one writer saves for its figures, because its output cannot show them.</summary>
/// <param name="options">The culture and the limits for the tables in a page.</param>
/// <param name="directory">The full path of the directory that the caller chose, or <see langword="null"/> for a temporary one.</param>
/// <param name="makeTemporary">Makes a temporary directory and gives its full path.</param>
internal sealed class FigureFiles(ContentOptions options, string? directory, Func<string> makeTemporary)
{
    private readonly bool _isTemporary = directory is null;
    private string? _directory = directory;
    private ImageFiles? _files;

    /// <summary>Saves a page with the figure, its title, its description and its tables.</summary>
    /// <param name="figure">The figure.</param>
    /// <param name="path">The full path of the page.</param>
    /// <param name="problem">Why there is no page. If the caller chose the directory, the error reaches the caller instead.</param>
    public bool TrySave(ImageBlock figure, [NotNullWhen(true)] out string? path, [NotNullWhen(false)] out string? problem)
    {
        // An error of the figure itself is not about the file, so it reaches the caller, as it does from the other writers.
        var page = Page(figure);
        try
        {
            // Never make a temporary directory again under its old name. It would have ordinary permissions.
            _directory ??= makeTemporary();
            _files ??= new(_directory, makesDirectory: !_isTemporary);
            (path, problem) = (Path.Combine(_directory, _files.Save(figure.Title, ".html", page)), null);
            return true;
        }
        catch (Exception exception) when (_isTemporary && exception is IOException or UnauthorizedAccessException)
        {
            RemoveIfEmpty();
            (path, problem) = (null, exception.Message);
            return false;
        }
    }

    private ReadOnlySpan<byte> Page(ImageBlock figure)
    {
        using var bytes = new MemoryStream();
        var title = string.IsNullOrWhiteSpace(figure.Title) ? null : figure.Title;
        using (var output = new StreamWriter(bytes) { NewLine = "\n" })
        using (var page = new HtmlContentWriter(output, options) { Page = new HtmlPage(title ?? "Figure") })
        {
            if (title is not null)
            {
                page.WriteHeading(1, RichText.FromString(title));
            }

            // The heading shows the title. Text outside the image shows the description to a reader who can see.
            page.WriteBlock(new ImageBlock(figure.Description, figure.Source));
            page.WriteBlock(new ParagraphBlock(figure.Description));
            page.Write(figure.Data);
        }

        _ = bytes.TryGetBuffer(out var pageBytes);
        return pageBytes.AsSpan();
    }

    /// <summary>Leaves no empty temporary directory after a failure. The next figure then gets a new one.</summary>
    private void RemoveIfEmpty()
    {
        if (_directory is null)
        {
            return;
        }

        try
        {
            Directory.Delete(_directory);
        }
        catch (DirectoryNotFoundException)
        {
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It holds earlier figures.
            return;
        }

        (_directory, _files) = (null, null);
    }
}
