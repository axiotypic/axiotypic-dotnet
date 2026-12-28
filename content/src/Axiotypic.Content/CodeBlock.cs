// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>Text that keeps its line breaks and spaces, such as part of a program.</summary>
public sealed class CodeBlock : Block
{
    /// <param name="text">The text. It can have several lines.</param>
    /// <param name="language">The name of the language, such as <c>csharp</c>, or <see langword="null"/>.</param>
    public CodeBlock(string text, string? language = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        (Text, Language) = (text, language);
    }

    /// <summary>The text.</summary>
    public string Text { get; }

    /// <summary>The name of the language, or <see langword="null"/>.</summary>
    public string? Language { get; }
}
