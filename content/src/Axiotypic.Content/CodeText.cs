// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;

namespace Axiotypic.Content;

/// <summary>What the writers of Markdown and HTML share about code.</summary>
internal static class CodeText
{
    private static readonly SearchValues<char> s_language =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+#._-");

    /// <summary>
    /// The name of the language, or <see langword="null"/> if it does not look like one. Other text beside a fence can have a
    /// meaning. In Quarto, <c>{r}</c> runs the code.
    /// </summary>
    public static string? Language(CodeBlock code) =>
        code.Language is { Length: > 0 } language && char.IsAsciiLetterOrDigit(language[0]) && !language.AsSpan().ContainsAnyExcept(s_language)
            ? language
            : null;

    /// <summary>The lines, without a line break at the end of the text.</summary>
    public static IEnumerable<string> Lines(string text) => LineBreaks.Split(LineBreaks.TrimLast(text));
}
