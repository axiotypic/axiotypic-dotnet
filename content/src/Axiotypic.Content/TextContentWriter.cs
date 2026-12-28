// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Content;

/// <summary>Writes plain text, for a log, a test or <see cref="object.ToString"/>.</summary>
/// <remarks>
/// A blank line comes between two blocks. Nothing wraps, because the output has no width. A character that could act on a
/// terminal, or that reverses the direction of the text, shows as an escape such as <c>\u001B</c>. An image shows its title and
/// description, and a link shows its address after its text. A table that has <see cref="TableBlock.CanDropColumns"/> shows at
/// most <see cref="ContentOptions.MaxColumns"/> columns.
/// </remarks>
public sealed class TextContentWriter : ContentWriter
{
    private readonly TextLayout _layout;

    /// <param name="output">Gets the text. Its <see cref="TextWriter.NewLine"/> ends each line.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    public TextContentWriter(TextWriter output, ContentOptions? options = null)
        : base(output, options) => _layout = new TextLayout(Output, Options, new TerminalSettings());

    /// <summary>Writes one value as text.</summary>
    /// <param name="value">The value. A <see langword="null"/> gives no text.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <returns>The text. Each line ends with <c>\n</c> on every system.</returns>
    public static string Render(object? value, ContentOptions? options = null)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var writer = new TextContentWriter(output, options))
        {
            writer.Write(value);
        }

        return output.ToString();
    }

    /// <summary>Writes blocks as text. Unlike <see cref="Render"/>, it does not make a trimmed program keep the content of other types.</summary>
    internal static string RenderBlocks(ImmutableArray<Block> blocks)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var writer = new TextContentWriter(output))
        {
            foreach (var block in blocks)
            {
                writer.WriteBlock(block);
            }
        }

        return output.ToString();
    }

    /// <inheritdoc/>
    protected override void WriteCore(Block block) => _layout.WriteBlock(block);

    private protected override void WriteParagraphLine(RichText line, bool isFirst) => _layout.WriteParagraphLine(line, isFirst);

    private protected override void WriteParagraphEnd()
    {
    }
}
