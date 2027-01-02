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

    /// <summary>
    /// Saves plain text to a file. The file takes the place of any old one only after <paramref name="write"/> returns. If
    /// something fails before then, the old file stays as it was.
    /// </summary>
    /// <param name="path">The file, in a directory that exists.</param>
    /// <param name="write">Writes the text. The writer is of no use after it returns.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <remarks>
    /// <para>
    /// The file is in UTF-8, and each line ends with <c>\n</c> on every system. On Linux and macOS it keeps the permissions of the
    /// old one.
    /// </para>
    /// <para>
    /// <b>No async lambda.</b> The document is complete when <paramref name="write"/> returns. C# accepts an <c>async</c> lambda here,
    /// but it returns at its first <c>await</c> that has to wait. The file then has only what came before, and an error after it can
    /// end the program. Get the data before you call this method, or use <see cref="SaveAsync"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="IOException">The directory does not exist, or the file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The path is that of a directory, or the file cannot be replaced.</exception>
    public static void Save(string path, Action<TextContentWriter> write, ContentOptions? options = null) =>
        SavedDocument.Save(path, write, (output, _) => new TextContentWriter(output, options));

    /// <summary>
    /// Saves plain text to a file with a function that can wait for its data. The file takes the place of any old one only after the
    /// task from <paramref name="write"/> has completed. If something fails before then, the old file stays as it was.
    /// </summary>
    /// <param name="path">The file, in a directory that exists.</param>
    /// <param name="write">Writes the text. The writer is of no use after the task completes.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <param name="cancellationToken">
    /// Goes to <paramref name="write"/>. If it is canceled before the file takes its place, the old file stays.
    /// </param>
    /// <returns>A task that completes when the new file is in its place.</returns>
    /// <remarks>
    /// <para>
    /// The file is in UTF-8, and each line ends with <c>\n</c> on every system. On Linux and macOS it keeps the permissions of the
    /// old one.
    /// </para>
    /// <para>
    /// This method awaits the task before it ends the document, so C# and F# can both wait for data in the middle of one. After an
    /// error, the task has the exception that <paramref name="write"/> threw.
    /// </para>
    /// <para>
    /// Only an <c>await</c> in your function frees the thread. Each call to the writer does all of its work before it returns, and
    /// this method blocks a thread while it ends the document and moves the file to its place. Let one call to the writer end before
    /// you make the next.
    /// </para>
    /// <para>
    /// A cancellation does not interrupt <paramref name="write"/>. The function gets the token and passes it to what it awaits. If
    /// it ignores the token, this method still waits for it, and then discards the document. Once the file starts to take its
    /// place, a cancellation has no effect.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="IOException">The directory does not exist, or the file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The path is that of a directory, or the file cannot be replaced.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled. The old file stays as it was.</exception>
    public static Task SaveAsync(
        string path,
        Func<TextContentWriter, CancellationToken, Task> write,
        ContentOptions? options = null,
        CancellationToken cancellationToken = default) =>
        SavedDocument.SaveAsync(path, write, (output, _) => new TextContentWriter(output, options), cancellationToken);

    /// <summary>Writes one value as text.</summary>
    /// <param name="value">The value. A <see langword="null"/> gives no text.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <returns>The text. Each line ends with <c>\n</c> on every system.</returns>
    /// <remarks>
    /// An interpolated string becomes a plain one before this method gets it. Its styles and links are then gone, and its numbers
    /// have the culture of the machine in C# or the invariant culture in F#. To keep them, give the same options to both calls:
    /// <c>Render(options.Text($"..."), options)</c> in C#, or <c>Render(options.Format $"...", options)</c> in F#. See
    /// <see cref="ContentOptions.Text(OptionsTextHandler)"/> and <see cref="ContentOptions.Format"/>.
    /// A variable of the type <see cref="FormattableString"/> still has its values, so it needs no such call.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The value is a <see cref="FormattableString"/>, and the content of a value in it does not fit on one line of a paragraph.
    /// </exception>
    /// <exception cref="FormatException">The value is a <see cref="FormattableString"/> with an invalid format.</exception>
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
