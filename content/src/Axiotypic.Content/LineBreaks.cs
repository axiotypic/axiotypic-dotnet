// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>Finds the line breaks in text: <c>\n</c>, or <c>\r\n</c>. A carriage return on its own is not one.</summary>
internal static class LineBreaks
{
    /// <summary>The lines of the text. Text that ends with a line break has an empty last line.</summary>
    public static IEnumerable<string> Split(string text)
    {
        for (var start = 0; ;)
        {
            var end = text.IndexOf('\n', start, StringComparison.Ordinal);
            if (end < 0)
            {
                yield return text[start..];
                yield break;
            }

            yield return text[start..(end > start && text[end - 1] is '\r' ? end - 1 : end)];
            start = end + 1;
        }
    }

    /// <summary>The text without a line break at its end.</summary>
    public static string TrimLast(string text) =>
        text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2] : text.EndsWith('\n', StringComparison.Ordinal) ? text[..^1] : text;
}
