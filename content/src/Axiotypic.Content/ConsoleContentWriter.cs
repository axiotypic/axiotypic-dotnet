// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.Versioning;

namespace Axiotypic.Content;

/// <summary>Writes text to a terminal, with bold and underlined text, and lines that fit its width.</summary>
/// <remarks>
/// <para>
/// <b>When it applies.</b> The output must be <see cref="Console.Out"/> and must show on a terminal. For any other output, such
/// as a file, a pipe or a <see cref="StringWriter"/>, the text is the same as from <see cref="TextContentWriter"/>. Set
/// <see cref="Terminal"/> to choose.
/// </para>
/// <para>
/// <b>Width.</b> Long lines wrap, and so do the widest columns of a table. No column gets narrower than 10 characters, and a
/// number never breaks across lines, so a table with many columns can still be wider than the terminal. If the table has
/// <see cref="TableBlock.CanDropColumns"/>, the writer then leaves out columns from the middle and says how many.
/// </para>
/// <para>
/// <b>Values.</b> A character that could act on the terminal shows as an escape such as <c>\u001B</c>, and one that the encoding
/// of the terminal lacks is replaced. An image shows its title and description, and a link shows its address after its text.
/// </para>
/// </remarks>
[UnsupportedOSPlatform("browser")]
public sealed class ConsoleContentWriter : ContentWriter
{
    private TextLayout? _layout;

    /// <param name="output">Gets the text, usually <see cref="Console.Out"/>. Its <see cref="TextWriter.NewLine"/> ends each line.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    public ConsoleContentWriter(TextWriter output, ContentOptions? options = null)
        : base(output, options)
    {
    }

    /// <summary>
    /// What the terminal can show. If you do not set it, the writer asks the output when it first needs to know, and does not
    /// ask again if the window changes.
    /// </summary>
    public TerminalSettings Terminal
    {
        get => field ??= TerminalSettings.For(Output);
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    }

    private TextLayout Layout => _layout ??= new(Output, Options, Terminal);

    /// <inheritdoc/>
    protected override void WriteCore(Block block) => Layout.WriteBlock(block);

    private protected override void WriteParagraphLine(RichText line, bool isFirst) => Layout.WriteParagraphLine(line, isFirst);

    private protected override void WriteParagraphEnd()
    {
    }
}
