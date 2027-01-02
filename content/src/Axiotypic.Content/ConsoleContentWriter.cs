// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.Versioning;

namespace Axiotypic.Content;

/// <summary>Writes text to a terminal, with bold and underlined text and lines wrapped to its width.</summary>
/// <remarks>
/// <para>
/// <b>When it applies.</b> The output must be <see cref="Console.Out"/> and must show on a terminal. For any other output, such
/// as a file, a pipe or a <see cref="StringWriter"/>, the text is the same as from <see cref="TextContentWriter"/>. Set
/// <see cref="Terminal"/> to choose.
/// </para>
/// <para>
/// <b>Width.</b> Long lines wrap, and so do the widest columns of a table. The writer stops narrowing a column at 10 terminal
/// cells. It keeps right-aligned numbers up to 32 cells wide on one line if they have no spaces or letters other than <c>E</c>.
/// A table can still be wider than the terminal. If the table has <see cref="TableBlock.CanDropColumns"/>, the writer then
/// leaves out columns from the middle and says how many.
/// </para>
/// <para>
/// <b>Values.</b> A character that could act on the terminal shows as an escape such as <c>\u001B</c>, and one that the encoding
/// of the terminal lacks is replaced. A link shows its address after its text.
/// </para>
/// <para>
/// <b>Figures.</b> A terminal cannot show an image, so the writer saves a web page with the image, its title, its description and
/// its <see cref="ImageBlock.Data"/>. The text has the title, the description and the full path of the page, which is a link if the
/// terminal supports links. The path stays on one line, so that it can be copied. If the output has no links and cannot show the
/// path exactly, for example because its encoding lacks a character, the text has a <c>file:</c> address instead. The writer never
/// opens the page and never deletes it, and the page can hold private data. By default the writer saves nothing if output is
/// redirected. Set <see cref="Files"/> and <see cref="FileDirectory"/> to choose.
/// </para>
/// <para>
/// <b>Errors.</b> If the writer cannot save a page in its temporary directory, the reason takes the place of the path. If you chose
/// the directory, the error reaches you. An error from the <see cref="ImageSource"/> always does. After an error that reaches you,
/// the output has nothing of the figure.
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

    /// <summary>
    /// When to save the figures. The default is <see cref="SavedFiles.AtTerminal"/>. It applies with or without a
    /// <see cref="FileDirectory"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of those of <see cref="SavedFiles"/>.</exception>
    public SavedFiles Files
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)value, (uint)SavedFiles.Never, nameof(value));
            field = value;
        }
    }

    /// <summary>
    /// The full path of the directory for the figures. A relative path starts from the current directory when you set it. The
    /// default is <see langword="null"/>, for a new temporary directory. On Linux and macOS only the user can read that one.
    /// </summary>
    /// <remarks>
    /// <para>The writer makes the directory when it saves its first figure, and only if <see cref="Files"/> lets it save one.</para>
    /// <para>
    /// Use a directory of your own for these files alone. The name of a file comes from the title of its figure, and the writer
    /// replaces a file from an earlier writer that has that name. Two figures with one title get two files.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty or not valid.</exception>
    public string? FileDirectory
    {
        get;
        init
        {
            if (value is not null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(value);
                // Path.GetFullPath would name its own parameter.
                value = value.Contains('\0', StringComparison.Ordinal)
                    ? throw new ArgumentException("A path cannot have a null character.", nameof(value))
                    : Path.GetFullPath(value);
            }

            field = value;
        }
    }

    /// <summary>Makes the temporary directory. A test can put one that fails in its place.</summary>
    internal Func<string> MakeTemporaryDirectory { get; init; } = () => Directory.CreateTempSubdirectory("axiotypic-").FullName;

    private TextLayout Layout => _layout ??= new(Output, Options, Terminal, SavesFigures ? new(Options, FileDirectory, MakeTemporaryDirectory) : null);

    private bool SavesFigures => Files is SavedFiles.Always || (Files is SavedFiles.AtTerminal && Terminal.IsTerminal);

    private protected override bool WritesPreviews => true;

    /// <inheritdoc/>
    protected override void WriteCore(Block block) => Layout.WriteBlock(block);

    private protected override void WriteParagraphLine(RichText line, bool isFirst) => Layout.WriteParagraphLine(line, isFirst);

    private protected override void WriteParagraphEnd()
    {
    }
}
