// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Causal;

/// <summary>Writes a graph as a Mermaid flowchart in a Markdown code block.</summary>
internal static class MermaidDiagram
{
    // The defaults of Mermaid 11, which draws an error in place of a larger diagram. Later versions allow more arrows.
    private const int MaxLength = 50_000;
    private const int MaxArrows = 500;

    /// <summary>The code block, or null if the graph is empty or is larger than Mermaid draws by default.</summary>
    public static string? TryWrite(Dag graph)
    {
        if (graph.Variables.Count == 0 || graph.Variables.Sum(variable => (long)graph.Children(variable).Count) > MaxArrows)
        {
            return null;
        }

        var text = new StringBuilder("flowchart LR\n");
        foreach (var variable in graph.Variables)
        {
            text.Append(CultureInfo.InvariantCulture, $"    v{variable.Index}[\"");
            // Escaping can only expand an ID. Skip the temporary label and its encoding
            // when even the original text would put the diagram over the limit.
            if (variable.Id.Length > MaxLength - text.Length)
            {
                return null;
            }

            AppendLabel(text, GraphText.Shown(variable));
            text.Append(variable.IsLatent ? "\"]:::latent\n" : "\"]\n");
            if (text.Length > MaxLength)
            {
                return null;
            }
        }

        foreach (var from in graph.Variables)
        {
            foreach (var to in graph.Children(from))
            {
                text.Append(CultureInfo.InvariantCulture, $"    v{from.Index} --> v{to.Index}\n");
            }
        }

        if (graph.Variables.Any(variable => variable.IsLatent))
        {
            text.Append("    classDef latent stroke-dasharray: 5 5\n");
        }

        return text.Length > MaxLength ? null : $"```mermaid\n{text}```";
    }

    /// <summary>
    /// Adds a label that shows this text. Only ASCII letters and digits, and a space, hyphen or underscore between two of them,
    /// stay as they are. Any other character becomes its number, such as <c>#34;</c>.
    /// </summary>
    /// <remarks>
    /// Quotation marks alone do not protect a label. Before Mermaid 11 parses a diagram, it looks everywhere for settings such as
    /// <c>%%{init: ...}%%</c>, and for <c>style</c>, a colon and a number sign on one line. It then reads the text of a label as
    /// Markdown, so <c>1. age</c> would be a list. It replaces the numbers last of all. The syntax is at
    /// https://mermaid.js.org/syntax/flowchart.html#entity-codes-to-escape-characters. Mermaid 11 marks a number with U+FB02 and
    /// U+00B0, so an ID that holds both in a row can show other text there. It still cannot act as markup.
    /// </remarks>
    private static void AppendLabel(StringBuilder text, string label)
    {
        var index = 0;
        foreach (var rune in label.EnumerateRunes())
        {
            var isPlain = IsWord(label, index)
                || (rune.Value is ' ' or '-' or '_' && IsWord(label, index - 1) && IsWord(label, index + 1));
            _ = isPlain ? text.Append((char)rune.Value) : text.Append(CultureInfo.InvariantCulture, $"#{rune.Value};");
            if (text.Length > MaxLength)
            {
                break;
            }

            index += rune.Utf16SequenceLength;
        }
    }

    private static bool IsWord(string text, int index) =>
        (uint)index < (uint)text.Length && char.IsAsciiLetterOrDigit(text[index]);
}
