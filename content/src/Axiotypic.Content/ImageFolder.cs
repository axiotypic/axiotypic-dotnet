// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Content;

/// <summary>Where a <see cref="MarkdownContentWriter"/> puts its images, and how the document links to them.</summary>
/// <param name="Directory">
/// The directory for the files. The writer makes it if it does not exist. Use it for these files alone, because the writer replaces
/// a file that has the name of a new image. A relative path starts from the current directory at the first image, or at the call of
/// <see cref="MarkdownContentWriter.SaveAsync"/> or <see cref="MarkdownContentWriter.SaveWithImagesAsync"/>.
/// </param>
/// <param name="LinkPath">
/// The path from the document to that directory, with <c>/</c> between its parts. For <c>docs/report.md</c> with images in
/// <c>docs/images</c>, it is <c>images</c>. It is empty if they are in the same directory. The writer preserves escapes such as
/// <c>%20</c>, escapes colons and reduces multiple leading slashes to one.
/// </param>
/// <exception cref="ArgumentException">The directory is empty or has a null character.</exception>
public sealed record ImageFolder(string Directory, string LinkPath)
{
    /// <summary>The directory for the files.</summary>
    /// <exception cref="ArgumentException">The directory is empty or has a null character.</exception>
    public string Directory { get; init => field = PathOf(value); } = PathOf(Directory);

    /// <summary>The path from the document to that directory.</summary>
    public string LinkPath { get; init => field = NotNull(value); } = NotNull(LinkPath);

    // The compiler gives the name that the caller knows: that of the constructor's parameter, or value for a property.
    private static string PathOf(string directory, [CallerArgumentExpression(nameof(directory))] string? name = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory, name);

        // The path stays relative until the first image, so check now for what Path.GetFullPath refuses then.
        return directory.Contains('\0', StringComparison.Ordinal)
            ? throw new ArgumentException("A path cannot have a null character.", name)
            : directory;
    }

    private static string NotNull(string linkPath, [CallerArgumentExpression(nameof(linkPath))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(linkPath, name);
        return linkPath;
    }
}
