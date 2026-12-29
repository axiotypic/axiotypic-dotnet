// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>Where a <see cref="MarkdownContentWriter"/> puts its images, and how the document links to them.</summary>
/// <param name="Directory">
/// The directory for the files. The writer makes it if it does not exist. Use it for these files alone, because the writer replaces
/// a file that has the name of a new image. A relative path starts from the current directory at the first image.
/// </param>
/// <param name="LinkPath">
/// The path from the document to that directory, with <c>/</c> between its parts. For <c>docs/report.md</c> with images in
/// <c>docs/images</c>, it is <c>images</c>. It is empty if they are in the same directory. The writer preserves escapes such as
/// <c>%20</c>, escapes colons and reduces multiple leading slashes to one.
/// </param>
/// <exception cref="ArgumentException">The directory is empty.</exception>
public sealed record ImageFolder(string Directory, string LinkPath)
{
    /// <summary>The directory for the files.</summary>
    /// <exception cref="ArgumentException">The directory is empty.</exception>
    public string Directory { get; init => field = NotEmpty(value); } = NotEmpty(Directory);

    /// <summary>The path from the document to that directory.</summary>
    public string LinkPath { get; init => field = NotNull(value); } = NotNull(LinkPath);

    private static string NotEmpty(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        return directory;
    }

    private static string NotNull(string linkPath)
    {
        ArgumentNullException.ThrowIfNull(linkPath);
        return linkPath;
    }
}
