// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Content;

/// <summary>
/// Writes text, tables, figures and any <see cref="IContentSource"/> to a <see cref="TextWriter"/>. The derived class chooses the
/// format.
/// </summary>
/// <remarks>
/// <para>
/// <b>Lines.</b> <c>Write</c> adds to the current line and <c>WriteLine</c> ends it. The lines form one paragraph.
/// <see cref="EndParagraph"/> ends it, and so do <see cref="WriteLine()"/> on an empty line and a heading, a table or any other
/// block.
/// </para>
/// <para>
/// <b>When a reader sees the text.</b> Every writer keeps a line until it ends. <see cref="TextContentWriter"/> and
/// <see cref="ConsoleContentWriter"/> then give it to the output at once. Any other writer keeps the whole paragraph until the
/// paragraph ends. The output can have a buffer of its own, as a <see cref="StreamWriter"/> does. So to show everything so far,
/// call <see cref="EndParagraph"/> and then <see cref="TextWriter.Flush()"/> on the output. To flush the output alone never changes
/// the document, and does not show what the writer still keeps.
/// </para>
/// <para>
/// <b>Escaping.</b> Text shows as it is in every format, so <c>Write("&lt;b&gt;")</c> shows <c>&lt;b&gt;</c>. Only a
/// <see cref="RawBlock"/> writes markup. A line break in a string, a character or a span that you give to <c>Write</c>, or in
/// your own part of an interpolated string, ends the line. One inside a value or a <see cref="RichText"/> shows as an escape.
/// </para>
/// <para>
/// <b>Text in pieces.</b> A line break is <c>\n</c> or <c>\r\n</c>. Text that you write in pieces, such as the blocks that you
/// read from a file, gives the same result as the whole text in one call, even if a piece ends between <c>\r</c> and <c>\n</c>.
/// </para>
/// <para>
/// <b>Text or a value.</b> The type of the argument at compile time chooses the overload of <c>Write</c>. A string, a
/// <see cref="RichText"/>, a character, an array of characters or a span is text, which the writer adds as it is. So is an
/// argument that the compiler converts to one of these, such as an <see cref="ArraySegment{T}"/> of characters. Anything else is
/// a value, which goes to the <see cref="ContentOptions.Formatters"/> first. So a generic method that calls <c>Write</c> writes a
/// string as a value. To send a value to the formatters whatever its type, call <see cref="WriteValue"/>. In an interpolated
/// string, your own part is text and the rest are values.
/// </para>
/// <para>
/// <b>The end.</b> <see cref="Dispose()"/> ends the document. It leaves the output open unless <see cref="CloseOutput"/> is
/// <see langword="true"/>. It cannot tell whether an error cut the document short. To write a file, call <c>Save</c> on the
/// class for the format, which keeps the old file after an error.
/// </para>
/// <para>An instance is not safe for use by several threads at once.</para>
/// </remarks>
#pragma warning disable CA1063 // A derived class writes its end in WriteEnd and releases what it owns in Dispose(bool). This class keeps the order.
public abstract class ContentWriter : IDisposable
{
    private readonly List<TextRun> _line = [];
    private KeptParagraph _paragraph = new();
    private int _level;
    private bool _isInParagraph;
    private bool _isEnding;
    private bool _isDisposed;

    /// <summary>The last text from the caller, if it ends with a carriage return. A line feed in the next call completes it.</summary>
    private TextRun? _openReturn;

    /// <param name="output">Gets the text. Its <see cref="TextWriter.NewLine"/> ends each line.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    protected ContentWriter(TextWriter output, ContentOptions? options)
    {
        ArgumentNullException.ThrowIfNull(output);
        (Output, Options) = (output, options ?? ContentOptions.Default);
    }

    /// <summary>Starts a writer that is part of another document, so it has no output of its own.</summary>
    /// <param name="options">The culture and the limits.</param>
    /// <param name="level">The level of the heading above, which the headings of each value go below.</param>
    private protected ContentWriter(ContentOptions options, int level)
        : this(TextWriter.Null, options) => _level = level;

    /// <summary>The culture, the limits and the formatters.</summary>
    public ContentOptions Options { get; }

    /// <summary>
    /// Whether <see cref="Dispose()"/> also closes the output. The default is <see langword="false"/>, because whoever creates an
    /// output closes it. Set it when you create the output in the same line.
    /// </summary>
    public bool CloseOutput { get; init; }

    /// <summary>Whether the document has ended.</summary>
    internal bool IsDisposed => _isDisposed;

    /// <summary>Whether <see cref="Dispose()"/> has started.</summary>
    private protected bool IsEnding => _isEnding;

    /// <summary>What the writer keeps of the open paragraph. A writer that writes each line at once keeps nothing and never rejects it.</summary>
    internal virtual KeptParagraph OpenParagraph => _paragraph;

    /// <summary>Whether a report with this live writer must leave out the lines of a paragraph, because it could not be written.</summary>
    /// <param name="paragraph">The <see cref="OpenParagraph"/> when the writer got the lines.</param>
    internal virtual bool Rejected(KeptParagraph paragraph) => paragraph.IsRejected;

    /// <summary>Gets the text.</summary>
    protected TextWriter Output { get; }

    /// <summary>Adds text to the line. Each line break in it ends a line.</summary>
    /// <param name="text">The text. A <see langword="null"/> writes nothing.</param>
    /// <remarks>
    /// This does not ask the <see cref="ContentOptions.Formatters"/>, also if one is for a string. To ask them, call
    /// <see cref="WriteValue"/>.
    /// </remarks>
    public void Write(string? text)
    {
        ThrowIfDisposed();
        Append(text ?? "");
    }

    /// <summary>Adds a character to the line, as a string that holds it would. A line feed ends the line.</summary>
    /// <param name="character">The character.</param>
    /// <remarks>
    /// This does not ask the <see cref="ContentOptions.Formatters"/>. To write the character as a value, call
    /// <see cref="WriteValue"/>.
    /// </remarks>
    public void Write(char character) => Write(character.ToString());

    /// <summary>Adds text to the line, as a string with the same characters would. Each line break in it ends a line.</summary>
    /// <param name="text">The text, such as a part of a string or of an array. The writer copies it during the call.</param>
    /// <remarks>This does not ask the <see cref="ContentOptions.Formatters"/>.</remarks>
    // C# must choose the array for an array, because a method that takes a span cannot be an Action<char[]>.
    [OverloadResolutionPriority(-1)]
    public void Write(ReadOnlySpan<char> text) => Write(text.ToString());

    /// <summary>Adds text to the line, as a string with the same characters would. Each line break in it ends a line.</summary>
    /// <param name="text">The text, which the writer copies during the call. A <see langword="null"/> writes nothing.</param>
    /// <remarks>
    /// This does not ask the <see cref="ContentOptions.Formatters"/>. An array of characters that you give to
    /// <see cref="WriteValue"/> is a value, and without a formatter it gives the name of its type.
    /// </remarks>
    // Without the priority, C# cannot choose between this and the string for a null.
    [OverloadResolutionPriority(-1)]
    public void Write(char[]? text) => Write(text.AsSpan());

    /// <summary>Adds text with styles or links to the line.</summary>
    /// <param name="text">The text.</param>
    /// <remarks>
    /// This does not ask the <see cref="ContentOptions.Formatters"/>, also if one is for a <see cref="RichText"/>. To ask them, call
    /// <see cref="WriteValue"/>.
    /// </remarks>
    public void Write(RichText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfDisposed();
        _line.AddRange(text.Runs);
    }

    /// <summary>
    /// Writes any value. Text, a number or a date joins the line. A value that describes itself, or that has a formatter, starts
    /// on its own, with its headings below the last one from <c>WriteHeading</c> or <see cref="WriteBlock"/>.
    /// </summary>
    /// <param name="value">The value. A <see langword="null"/> writes nothing.</param>
    /// <remarks>
    /// <para>
    /// This does the same as <see cref="WriteValue"/>. The compiler chooses it only if no other overload fits the argument. So a
    /// string or a <see cref="RichText"/> gets here if you cast it to <see cref="object"/>, or from a generic method.
    /// </para>
    /// <para>
    /// Nothing is written if the value cannot give its content. If the text comes from <see cref="object.ToString"/>, a line break
    /// at its end is left out. So a line feed that you cast to <see cref="object"/> writes nothing.
    /// </para>
    /// <para>
    /// A <see cref="FormattableString"/> keeps its styles and links, as in <see cref="WriteFormat"/>, unless a formatter, or an
    /// <see cref="ICustomFormatter"/> in the <see cref="ContentOptions.FormatProvider"/>, gives the content of the whole string.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The value is a <see cref="FormattableString"/>, and the content of a value in it does not fit on one line of a paragraph.
    /// </exception>
    /// <exception cref="FormatException">The value is a <see cref="FormattableString"/> with an invalid format.</exception>
    // Without a priority below that of the span, C# cannot choose between the two for an ArraySegment<char>.
    [OverloadResolutionPriority(-2)]
    public void Write(object? value) => WriteValue(value);

    /// <summary>
    /// Writes any value, and asks the <see cref="ContentOptions.Formatters"/> about it first. The type of the argument at compile
    /// time makes no difference, so a string and a <see cref="RichText"/> go to the formatters too.
    /// </summary>
    /// <param name="value">
    /// The value. A <see langword="null"/> writes nothing, and no formatter gets it. A span cannot become an <see cref="object"/>, so
    /// make a string or an array from it first.
    /// </param>
    /// <remarks>
    /// <para>
    /// <b>Where the value goes.</b> If no formatter fits, text, a number or a date joins the line. The content from a formatter, and
    /// that of a value that describes itself, starts on its own, after the open line and paragraph. To end a line that the value
    /// joined, call <see cref="WriteLine()"/> afterwards. To keep the value inside a line, put it in an interpolated string.
    /// </para>
    /// <para>
    /// <b>Headings.</b> The headings of the content go below the last one from <c>WriteHeading</c> or <see cref="WriteBlock"/>. That
    /// also applies to a <see cref="HeadingBlock"/> that is itself the value. To keep its level, use <see cref="WriteBlock"/>,
    /// which asks no formatter.
    /// </para>
    /// <para>
    /// <b>Interpolated strings.</b> One that you pass here becomes a plain string first, as in
    /// <see cref="TextContentWriter.Render"/>. Its styles and links are then gone, and the formatters get the whole string. Use
    /// <see cref="Write(ContentWriterHandler)"/> in C# or <see cref="WriteFormat"/> in F#, which ask about each value in it.
    /// </para>
    /// <para>
    /// A <see cref="FormattableString"/> keeps its styles and links, unless a formatter, or an
    /// <see cref="ICustomFormatter"/> in the <see cref="ContentOptions.FormatProvider"/>, gives the content of the whole string.
    /// </para>
    /// <para>
    /// Nothing is written if the value cannot give its content. If the text comes from <see cref="object.ToString"/>, a line break
    /// at its end is left out.
    /// </para>
    /// </remarks>
    /// <example>
    /// This writes a string with the formatter for strings, in C# and then in F#. With <c>Write</c>, the string would stay as it is.
    /// <code>
    /// string file = "trial.csv";
    /// page.WriteValue(file);
    /// </code>
    /// <code>
    /// let file = "trial.csv"
    /// page.WriteValue file
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">
    /// The value is a <see cref="FormattableString"/>, and the content of a value in it does not fit on one line of a paragraph.
    /// </exception>
    /// <exception cref="FormatException">The value is a <see cref="FormattableString"/> with an invalid format.</exception>
    /// <exception cref="ObjectDisposedException">The document has ended.</exception>
    public void WriteValue(object? value) => _ = WriteValueCore(value);

    /// <summary>Adds an interpolated string to the line, with its values in the culture of the <see cref="Options"/>.</summary>
    /// <param name="text">The interpolated string. A <see cref="RichText"/> in it keeps its style.</param>
    /// <exception cref="ArgumentException">The content of a value does not fit on one line of a paragraph.</exception>
    [OverloadResolutionPriority(1)]
    public void Write([InterpolatedStringHandlerArgument("")] ContentWriterHandler text)
    {
        ThrowIfDisposed();
        Append(text.Parts);
    }

    /// <summary>Does the same as <see cref="Write(ContentWriterHandler)"/> for F#, which has no interpolated string handlers.</summary>
    /// <param name="text">The interpolated string. A <see cref="RichText"/> in it keeps its style.</param>
    /// <exception cref="ArgumentException">The content of a value does not fit on one line of a paragraph.</exception>
    /// <exception cref="FormatException">The composite format is invalid.</exception>
    public void WriteFormat(FormattableString text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfDisposed();
        Append(CompositeText.Parse(text, Options, nameof(text)));
    }

    /// <summary>Ends the line. If the line is empty, this ends the paragraph.</summary>
    public void WriteLine()
    {
        ThrowIfDisposed();
        EndLine();
    }

    /// <summary>
    /// Ends the line and the paragraph, if they have text, and gives them to the output. The next text starts another paragraph.
    /// If there is no open line and no open paragraph, this does nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Use it to show a paragraph before a long calculation. This does not flush the output, so if the output has a buffer, call
    /// <see cref="TextWriter.Flush()"/> on it afterwards.
    /// </para>
    /// <para>
    /// <see cref="WriteLine()"/> ends the paragraph if the current line is empty. Otherwise it ends only the line.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document has ended.</exception>
    public void EndParagraph()
    {
        ThrowIfDisposed();
        EndOpenParagraph();
    }

    /// <inheritdoc cref="Write(string?)"/>
    /// <remarks>
    /// This then ends the line. It does not ask the <see cref="ContentOptions.Formatters"/>. To ask them, call
    /// <see cref="WriteValue"/> and then <see cref="WriteLine()"/>.
    /// </remarks>
    public void WriteLine(string? text)
    {
        Write(text);
        EndLine();
    }

    /// <inheritdoc cref="Write(char)"/>
    /// <remarks>This then ends the line.</remarks>
    public void WriteLine(char character)
    {
        Write(character);
        EndLine();
    }

    /// <inheritdoc cref="Write(ReadOnlySpan{char})"/>
    /// <remarks>This then ends the line.</remarks>
    [OverloadResolutionPriority(-1)]
    public void WriteLine(ReadOnlySpan<char> text)
    {
        Write(text);
        EndLine();
    }

    /// <inheritdoc cref="Write(char[])"/>
    /// <remarks>This then ends the line.</remarks>
    [OverloadResolutionPriority(-1)]
    public void WriteLine(char[]? text)
    {
        Write(text);
        EndLine();
    }

    /// <inheritdoc cref="Write(RichText)"/>
    /// <remarks>
    /// This then ends the line. It does not ask the <see cref="ContentOptions.Formatters"/>. To ask them, call
    /// <see cref="WriteValue"/> and then <see cref="WriteLine()"/>.
    /// </remarks>
    public void WriteLine(RichText text)
    {
        Write(text);
        EndLine();
    }

    /// <inheritdoc cref="Write(object?)"/>
    /// <remarks>
    /// This then ends the line, if the value joined one. Nothing is written if the value cannot give its content. A
    /// <see cref="FormattableString"/> keeps its styles and links, as in <see cref="WriteLineFormat"/>, unless a formatter, or an
    /// <see cref="ICustomFormatter"/> in the <see cref="ContentOptions.FormatProvider"/>, gives the content of the whole string.
    /// </remarks>
    [OverloadResolutionPriority(-2)]
    public void WriteLine(object? value)
    {
        if (WriteValueCore(value))
        {
            EndLine();
        }
    }

    /// <inheritdoc cref="Write(ContentWriterHandler)"/>
    /// <remarks>This then ends the line.</remarks>
    [OverloadResolutionPriority(1)]
    public void WriteLine([InterpolatedStringHandlerArgument("")] ContentWriterHandler text)
    {
        Write(text);
        EndLine();
    }

    /// <inheritdoc cref="WriteFormat"/>
    /// <remarks>This then ends the line.</remarks>
    public void WriteLineFormat(FormattableString text)
    {
        WriteFormat(text);
        EndLine();
    }

    /// <summary>Writes a heading. The headings of each value that follows go below it.</summary>
    /// <param name="level">The level, from 1 to 6.</param>
    /// <param name="text">The text.</param>
    /// <remarks>
    /// F# makes an interpolated string into a plain one before this method gets it, so styles and links are gone. In F#, use
    /// <see cref="WriteHeadingFormat"/> for one that has a value in it.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The level is not from 1 to 6.</exception>
    public void WriteHeading(int level, RichText text) => WriteBlock(new HeadingBlock(level, text));

    /// <summary>Writes a heading. The headings of each value that follows go below it.</summary>
    /// <param name="level">The level, from 1 to 6.</param>
    /// <param name="text">The interpolated string, with its values in the culture of the <see cref="Options"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not from 1 to 6.</exception>
    /// <exception cref="ArgumentException">The content of a value does not fit on one line of a paragraph.</exception>
    [OverloadResolutionPriority(1)]
    public void WriteHeading(int level, [InterpolatedStringHandlerArgument("")] ContentWriterHandler text) =>
        WriteHeading(level, text.ToText());

    /// <summary>
    /// Does the same as <see cref="WriteHeading(int, ContentWriterHandler)"/> for F#, which has no interpolated string handlers.
    /// </summary>
    /// <param name="level">The level, from 1 to 6.</param>
    /// <param name="text">The interpolated string. A <see cref="RichText"/> in it keeps its style.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not from 1 to 6.</exception>
    /// <exception cref="ArgumentException">The content of a value does not fit on one line of a paragraph.</exception>
    /// <exception cref="FormatException">The composite format is invalid.</exception>
    public void WriteHeadingFormat(int level, FormattableString text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfDisposed(); // Before the format, which can run the caller's code.
        WriteHeading(level, Options.Format(text));
    }

    /// <summary>
    /// Writes a block as it is. A heading keeps its level, as one from <c>WriteHeading</c> does. To nest the headings of a value
    /// below your own, use <see cref="Write(object?)"/> or <see cref="WriteValue"/>.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <remarks>
    /// This does not ask the <see cref="ContentOptions.Formatters"/>. The headings of each value that follows a
    /// <see cref="HeadingBlock"/> go below it. One that you give to <see cref="WriteValue"/> does not change where later ones go.
    /// </remarks>
    public void WriteBlock(Block block)
    {
        ArgumentNullException.ThrowIfNull(block);
        ThrowIfDisposed();
        EndOpenParagraph();
        if (block is HeadingBlock heading)
        {
            _level = heading.Level;
        }

        WriteCore(block);
    }

    /// <summary>
    /// Writes a table with a row for each item. It is the table that <see cref="TableBlock.Create"/> makes with the
    /// <see cref="Options"/>.
    /// </summary>
    /// <typeparam name="TRow">What each row comes from.</typeparam>
    /// <param name="rows">The items, which are read once. The table shows them all.</param>
    /// <param name="columns">The columns, from left to right.</param>
    /// <remarks>Nothing is written if the table cannot be made. For a title or notes, use <see cref="WriteBlock"/>.</remarks>
    /// <exception cref="ArgumentException">
    /// There is no column, a column is null, or the content of a value does not fit on one line of a paragraph.
    /// </exception>
    public void WriteTable<TRow>(IEnumerable<TRow> rows, params ContentColumn<TRow>[] columns)
    {
        ThrowIfDisposed();
        WriteBlock(TableBlock.Create(Options, rows, columns));
    }

    /// <summary>
    /// Ends the document and flushes the output. It closes the output only if <see cref="CloseOutput"/> is
    /// <see langword="true"/>, and then also if writing the end fails. A second call does nothing, also from
    /// one of the steps.
    /// </summary>
    /// <remarks>
    /// The steps are the open paragraph, <see cref="WriteEnd"/>, the flush, <see cref="Dispose(bool)"/> and the close. If one of the
    /// first three fails, the next one is <see cref="Dispose(bool)"/>. The last two always follow. If several steps fail, the first
    /// error reaches the caller.
    /// </remarks>
    public void Dispose()
    {
        // A step can call this method again. The writer still takes text then, because WriteEnd can write the end with it.
        if (_isEnding)
        {
            return;
        }

        _isEnding = true;
        try
        {
            try
            {
                EndOpenParagraph();
                WriteEnd();
                Output.Flush();
            }
            catch
            {
                _isDisposed = true;
                AfterError(() => Dispose(disposing: true));
                throw;
            }

            _isDisposed = true;
            Dispose(disposing: true);
        }
        catch
        {
            if (CloseOutput)
            {
                AfterError(Output.Dispose);
            }

            throw;
        }

        if (CloseOutput)
        {
            Output.Dispose();
        }

        GC.SuppressFinalize(this);
    }
#pragma warning restore CA1063

    /// <summary>Writes one block. No paragraph is open, and the block has its final heading level.</summary>
    /// <param name="block">
    /// The block. For a <see cref="RawBlock"/> of another format, write the blocks in <see cref="RawBlock.Otherwise"/>.
    /// </param>
    protected abstract void WriteCore(Block block);

    /// <summary>Writes what ends the document, such as the end of a page. <see cref="Dispose()"/> calls it once.</summary>
    /// <remarks>
    /// <see cref="Dispose()"/> does not call it if the open paragraph cannot be written. So release what your class owns in
    /// <see cref="Dispose(bool)"/>, and not here.
    /// </remarks>
    protected virtual void WriteEnd()
    {
    }

    /// <summary>
    /// Releases what a derived class owns besides the output, such as a file or a buffer. <see cref="Dispose()"/> calls it once,
    /// also if the open paragraph, <see cref="WriteEnd"/> or the flush of the output fails. This implementation does nothing.
    /// </summary>
    /// <param name="disposing">
    /// <see langword="true"/> from <see cref="Dispose()"/>. This class has no finalizer. One in your class passes
    /// <see langword="false"/>.
    /// </param>
    /// <remarks>
    /// <para>
    /// The document has ended, so write nothing here. A call to <c>Write</c> throws an <see cref="ObjectDisposedException"/>, and
    /// nothing flushes what you write to the output. The output is still open. If <see cref="CloseOutput"/> is
    /// <see langword="true"/>, <see cref="Dispose()"/> closes it afterwards, also if this method fails. So do not close it here.
    /// </para>
    /// <para>An error from this method reaches the caller only if nothing failed before.</para>
    /// <para>
    /// If your class has a finalizer, a call with <see langword="false"/> can follow the one with <see langword="true"/>, because
    /// an error in any step leaves the finalizer active. So allow for a resource that is already released.
    /// </para>
    /// </remarks>
    /// <example>
    /// This writer owns a file, in C# and then in F#:
    /// <code>
    /// protected override void Dispose(bool disposing)
    /// {
    ///     if (disposing)
    ///     {
    ///         _file.Dispose();
    ///     }
    ///
    ///     base.Dispose(disposing);
    /// }
    /// </code>
    /// <code>
    /// override _.Dispose(disposing: bool) =
    ///     if disposing then
    ///         file.Dispose()
    ///
    ///     base.Dispose disposing
    /// </code>
    /// </example>
    protected virtual void Dispose(bool disposing)
    {
    }

    /// <summary>
    /// Writes a line of a paragraph as soon as the line ends, so that a reader sees it at once. This implementation keeps the
    /// lines and gives the whole paragraph to <see cref="WriteCore"/>.
    /// </summary>
    /// <param name="line">The line, which is not empty.</param>
    /// <param name="isFirst">Whether the line starts a paragraph.</param>
    private protected virtual void WriteParagraphLine(RichText line, bool isFirst) => _paragraph.Lines.Add(line);

    /// <summary>Writes what ends a paragraph, after its last line.</summary>
    private protected virtual void WriteParagraphEnd()
    {
        // The next paragraph must not get these lines, also if this one fails.
        var paragraph = _paragraph;
        _paragraph = new KeptParagraph();
        try
        {
            WriteCore(new ParagraphBlock([.. paragraph.Lines]));
        }
        catch
        {
            // A report keeps what its live writer fails to write while it ends, because the report goes on without it.
            paragraph.IsRejected = !_isEnding;
            throw;
        }
    }

    /// <summary>Ends the line if it has text. The paragraph stays open.</summary>
    private protected void EndOpenLine()
    {
        if (_line.Count > 0)
        {
            EndLine();
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_isDisposed, this);

    /// <summary>Writes a value, and says whether it joined the line.</summary>
    private bool WriteValueCore(object? value)
    {
        ThrowIfDisposed();
        if (value is null)
        {
            return true;
        }

        if (!Options.TryDescribe(value, out var content))
        {
            content = Options.GetText(value);
            if (content.Blocks is [ParagraphBlock paragraph])
            {
                Append(paragraph.Lines);
                return true;
            }
        }

        if (content.Blocks.IsEmpty)
        {
            return false;
        }

        EndOpenParagraph();
        foreach (var block in content.Nest(_level).Blocks)
        {
            WriteCore(block);
        }

        return false;
    }

    private void Append(IReadOnlyList<LinePart> parts)
    {
        foreach (var part in parts)
        {
            if (part.IsLiteral)
            {
                Append(part.Text.ToString());
            }
            else
            {
                _line.AddRange(part.Text.Runs);
            }
        }
    }

    private void Append(string text)
    {
        if (text.Length is 0)
        {
            return;
        }

        if (text[0] is '\n' && _line is [.., var last] && ReferenceEquals(last, _openReturn))
        {
            _line[^1] = new TextRun(last.Text[..^1]);
        }

        Append(LineBreaks.Split(text).Select(RichText.FromString));
        _openReturn = text[^1] is '\r' ? _line[^1] : null;
    }

    /// <summary>Adds the first text to the line, and starts a line for each one after it.</summary>
    private void Append(IEnumerable<RichText> lines)
    {
        var isFirst = true;
        foreach (var line in lines)
        {
            if (!isFirst)
            {
                EndLine();
            }

            _line.AddRange(line.Runs);
            isFirst = false;
        }
    }

    private void EndLine()
    {
        var line = RichText.Join(_line);
        _line.Clear();
        // The caller can get the run back from a report and write it again, and it is then part of a value.
        _openReturn = null;
        if (line.Runs.IsEmpty)
        {
            EndOpenParagraph();
            return;
        }

        var isFirst = !_isInParagraph;
        _isInParagraph = true;
        WriteParagraphLine(line, isFirst);
    }

    /// <summary>Ends the open line and the open paragraph, if there are any.</summary>
    private void EndOpenParagraph()
    {
        EndOpenLine();
        if (_isInParagraph)
        {
            _isInParagraph = false;
            WriteParagraphEnd();
        }
    }

    /// <summary>Does the next step after another error, which is the one that the caller must see.</summary>
    private static void AfterError(Action step)
    {
        try
        {
            step();
        }
#pragma warning disable CA1031 // An output that failed once often fails again here, and the first error explains both.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }
}
