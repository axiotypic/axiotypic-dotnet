// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>What a complete page from an <see cref="HtmlContentWriter"/> needs besides its content.</summary>
/// <param name="Title">The title of the page, which a browser shows on its tab.</param>
/// <exception cref="ArgumentException">The title is empty.</exception>
public sealed record HtmlPage(string Title)
{
    /// <summary>The title of the page.</summary>
    /// <exception cref="ArgumentException">The title is empty.</exception>
    public string Title { get; init => field = NotEmpty(value); } = NotEmpty(Title);

    /// <summary>
    /// The language of the content, as a tag such as <c>en</c> or <c>pt-BR</c>. A screen reader uses it to choose a voice. The
    /// default is <c>en</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The language is empty.</exception>
    public string Language { get; init => field = NotEmpty(value); } = "en";

    private static string NotEmpty(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return value;
    }
}
