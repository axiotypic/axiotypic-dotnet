// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.CommandLine;
using System.CommandLine.Parsing;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>Writes the result of a command in the format that the user chooses.</summary>
/// <typeparam name="T">The type of the result.</typeparam>
/// <remarks>
/// <para>
/// A writer supports the formats that are set here. <see cref="Content"/> gives text, Markdown and HTML, and
/// <see cref="Json"/> gives JSON. A writer with neither supports no format, so it can make no option and write nothing.
/// </para>
/// <para>
/// The whole result is made first and then written in one piece. If making it fails, nothing is written.
/// </para>
/// </remarks>
public sealed class ResultWriter<T>
{
    /// <summary>Makes the content for text, Markdown and HTML. Use the options to format values for the output.</summary>
    /// <remarks>
    /// <para>The options use <see cref="Culture"/>. Redirected output has no limit on rows, columns or digits.</para>
    /// <para>
    /// Text and Markdown describe each figure, and HTML embeds it in the page. At a terminal, text also saves the figure as
    /// a temporary HTML page, which can hold private data. Set <see cref="Files"/> to choose when.
    /// </para>
    /// </remarks>
    public Func<T, ContentOptions, RichContent>? Content { get; init; }

    /// <summary>
    /// The type information for <see cref="JsonSerializer"/>. The writer supplies the encoding and line ending.
    /// For legacy encodings, the library escapes non-ASCII characters in the JSON.
    /// </summary>
    public JsonTypeInfo<T>? Json { get; init; }

    /// <summary>
    /// The culture for numbers and dates. The default is the invariant culture. It is the current culture while
    /// <see cref="Content"/> and <see cref="TableWriter"/> run.
    /// </summary>
    public CultureInfo Culture
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = CultureInfo.InvariantCulture;

    /// <summary>
    /// When text output saves each figure as a temporary HTML page and shows its path. The default is
    /// <see cref="SavedFiles.AtTerminal"/>. Markdown, HTML and JSON output never save one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="SavedFiles.Always"/> also saves the pages if the text is redirected or in memory.
    /// <see cref="SavedFiles.Never"/> writes only the title and the description, and does not make the image.
    /// </para>
    /// <para>
    /// If a page cannot be saved, for example because the disk is full, the text gives the reason in place of the path and the
    /// write still succeeds. So a successful write does not prove that a page exists. An error from the
    /// <see cref="ImageSource"/> reaches the caller. If the output cannot show the path exactly and has no links, the text has a
    /// <c>file:</c> address instead.
    /// </para>
    /// <para>
    /// A page can hold private data. Once the result is written, its pages belong to the caller. The writer never deletes
    /// them, even if the command fails later.
    /// </para>
    /// <para>
    /// If making or writing the result fails, or is canceled, the writer tries to delete the pages that it saved. A page
    /// stays if it cannot be deleted or if the process ends first. The caller gets the first error, and not one from the
    /// deletion.
    /// </para>
    /// </remarks>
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
    /// Writes each table in text output, for example with borders. The table has its control characters escaped for
    /// display. Write to the supplied buffer, ending the last row with a line break. Markdown and HTML use their own layout.
    /// </summary>
    public Action<TableBlock, TextWriter>? TableWriter { get; init; }

    /// <summary>
    /// The target width of a text table in terminal cells. By default the writer leaves one cell free on the terminal and sets no limit
    /// for redirected output. A custom <see cref="TableWriter"/> chooses its own width.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
    public int? TableWidth
    {
        get;
        init
        {
            if (value is { } width)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width, nameof(value));
            }

            field = value;
        }
    }

    /// <summary>
    /// The formats that this writer can write, in the order in which an error lists them: text, Markdown, HTML and JSON. It is
    /// empty if neither <see cref="Content"/> nor <see cref="Json"/> is set. The list cannot be changed.
    /// </summary>
    public IReadOnlyList<OutputFormat> SupportedFormats => (Content, Json) switch
    {
        (not null, not null) => OutputFormat.All,
        (not null, null) => OutputFormat.ContentOnly,
        (null, not null) => OutputFormat.JsonOnly,
        (null, null) => [],
    };

    /// <summary>Whether this writer can write a format, which is whether <see cref="SupportedFormats"/> has it.</summary>
    /// <param name="format">The format.</param>
    /// <returns>
    /// <see langword="true"/> if the format can be the default of <see cref="CreateOption(OutputFormat)"/> and can be written.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="format"/> is <see langword="null"/>.</exception>
    public bool Supports(OutputFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        return SupportedFormats.Contains(format);
    }

    /// <summary>Makes the option <c>--output</c>, or <c>-o</c>, which accepts only the formats that are set here.</summary>
    /// <param name="defaultFormat">The format when the user does not give the option.</param>
    /// <returns>The option, to add to the command.</returns>
    /// <exception cref="ArgumentException">The default is a format that is not set here.</exception>
    public Option<OutputFormat> CreateOption(OutputFormat defaultFormat) => CreateOption(defaultFormat, "--output", "-o");

    /// <summary>Makes an option with another name, which accepts only the formats that are set here.</summary>
    /// <param name="defaultFormat">The format when the user does not give the option.</param>
    /// <param name="name">The option's name, such as <c>--format</c>.</param>
    /// <param name="aliases">Other names for the option, such as <c>-f</c>.</param>
    /// <returns>The option, to add to the command.</returns>
    /// <exception cref="ArgumentException">The default is a format that is not set here.</exception>
    public Option<OutputFormat> CreateOption(OutputFormat defaultFormat, string name, params string[] aliases)
    {
        ArgumentNullException.ThrowIfNull(defaultFormat);
        if (!Supports(defaultFormat))
        {
            throw new ArgumentException(NotSet(defaultFormat), nameof(defaultFormat));
        }

        var formats = SupportedFormats;
        return new Option<OutputFormat>(name, aliases)
        {
            Description = "How to write the result.",
            DefaultValueFactory = _ => defaultFormat,
            CustomParser = Parse,
        }.AcceptOnlyFromAmong([.. formats.Select(format => format.ToString())]);

        OutputFormat? Parse(ArgumentResult result)
        {
            var value = result.Tokens[0].Value;
            if (OutputFormat.TryParse(value, out var format) && Supports(format))
            {
                return format;
            }

            // A validator of the command can read the option before the option checks its value. The default would then
            // hide the error. This is the message that the option's own check gives.
            result.AddError($"Argument '{value}' not recognized. Must be one of:{string.Concat(formats.Select(choice => $"\n\t'{choice}'"))}");
            return null;
        }
    }

    /// <summary>Writes a result.</summary>
    /// <param name="result">The result.</param>
    /// <param name="format">The format, which is usually the value of the option.</param>
    /// <param name="output">
    /// Gets the result, and nothing else. In a command this is <see cref="InvocationConfiguration.Output"/>.
    /// </param>
    /// <param name="cancellationToken">
    /// Checked before making the result, saving figures, writing the result or calling <see cref="TableWriter"/>.
    /// </param>
    /// <returns>A task that ends when the result is written.</returns>
    /// <exception cref="ArgumentException">The format is not set here.</exception>
    public Task WriteAsync(T result, OutputFormat format, TextWriter output, CancellationToken cancellationToken = default) =>
        WriteAsync(result, format, output, terminal: null, cancellationToken);

    /// <summary>The same for a terminal that a test chooses, or for the one that the output shows on.</summary>
    internal async Task WriteAsync(T result, OutputFormat format, TextWriter output, TerminalSettings? terminal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(output);
        if (!Supports(format))
        {
            throw new ArgumentException(NotSet(format), nameof(format));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var figures = new List<string>();
        try
        {
            var text = format == OutputFormat.Json
                ? JsonText.Make(result, Json!, output)
                : Show(result, format, output, terminal, figures, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            RunConfiguration.BeforeResult(output);
            await output.WriteAsync(text.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            // The command failed, so try not to leave its private pages in a directory that the user may never hear of.
            figures.ForEach(Delete);
            throw;
        }
    }

    /// <summary>
    /// Formats the result and records the temporary directories of saved figures.
    /// </summary>
    private string Show(
        T result, OutputFormat format, TextWriter output, TerminalSettings? terminal, List<string> figures, CancellationToken cancellationToken)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = Culture;
        try
        {
            using var lines = new Buffer(Culture, output.Encoding) { NewLine = output.NewLine };
            WriteContent(result, format, lines, terminal ?? TerminalSettings.For(output), figures, cancellationToken);
            return lines.ToString();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private void WriteContent(
        T result, OutputFormat format, Buffer lines, TerminalSettings terminal, List<string> figures, CancellationToken cancellationToken)
    {
        var options = new ContentOptions { FormatProvider = Culture };
        if (!terminal.IsTerminal)
        {
            options = options with { MaxRows = null, MaxColumns = null, MaxDigits = null };
        }

        var content = Content!(result, options);
        cancellationToken.ThrowIfCancellationRequested();
        using var writer = CreateWriter();

        foreach (var block in content.Blocks)
        {
            // A figure can create a file before the buffer reaches the output.
            cancellationToken.ThrowIfCancellationRequested();
            if (format == OutputFormat.Text && block is RawBlock raw)
            {
                // Alternatives can be nested so deeply that recursion would overflow the stack.
                foreach (var other in raw.Alternatives(cancellationToken: cancellationToken))
                {
                    Write(other);
                }
            }
            else
            {
                Write(block);
            }
        }

        void Write(Block block)
        {
            if (format == OutputFormat.Text && block is TableBlock table && (TableWriter is not null || TableWidth.HasValue))
            {
                WriteTable(table);
            }
            else
            {
                writer.WriteBlock(block);
            }
        }

        void WriteTable(TableBlock table)
        {
            // A zero-line paragraph lets the console writer put its usual gap before and after the table.
            writer.WriteBlock(new ParagraphBlock(ImmutableArray<RichText>.Empty));
            if (TableWriter is { } own)
            {
                var displayed = ForDisplay(table, terminal.Encoding ?? lines.Encoding);
                cancellationToken.ThrowIfCancellationRequested();
                own(displayed, lines);
            }
            else
            {
                new TextLayout(lines, options, terminal with { Width = TableWidth }).WriteBlock(table);
            }
        }

        ContentWriter CreateWriter()
        {
            if (format == OutputFormat.Html)
            {
                var title = content.Blocks.OfType<HeadingBlock>().FirstOrDefault()?.Text.ToString();
                var page = new HtmlPage(string.IsNullOrWhiteSpace(title) ? AppDomain.CurrentDomain.FriendlyName : title);
                return new HtmlContentWriter(lines, options) { Page = page };
            }

            if (format == OutputFormat.Markdown)
            {
                return new MarkdownContentWriter(lines, options);
            }

            return new ConsoleContentWriter(lines, options)
            {
                Terminal = terminal,
                Files = Files,
                MakeTemporaryDirectory = () =>
                {
                    // Making the first image can take time. Check again before creating any files.
                    cancellationToken.ThrowIfCancellationRequested();
                    var directory = Directory.CreateTempSubdirectory("axiotypic-").FullName;
                    figures.Add(directory);
                    return directory;
                },
            };
        }
    }

    private static TableBlock ForDisplay(TableBlock table, Encoding encoding)
    {
        RichText Show(RichText text) => RichText.Join(text.Runs.Select(run => run with { Text = DisplayText.Of(run, encoding) }));

        return new TableBlock(table.Columns.Select(column => column with { Text = Show(column.Text) }),
            table.Rows.Select(row => row.Select(Show)))
        {
            Title = table.Title is { } title ? Show(title) : null,
            EmptyText = table.EmptyText is { } empty ? Show(empty) : null,
            Notes = [.. table.Notes.Select(Show)],
            OmittedRows = table.OmittedRows,
            RoundedDigits = table.RoundedDigits,
            RoundedColumns = table.RoundedColumns, // After RoundedDigits, which clears it.
            CanDropColumns = table.CanDropColumns,
        };
    }

    /// <summary>Removes saved figures after another error, which is the one that the caller must see.</summary>
    private static void Delete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string NotSet(OutputFormat format) => $"This result cannot be written as {format}.";

    // The Markdown and HTML writers escape characters that the final output cannot encode.
    private sealed class Buffer(CultureInfo culture, Encoding encoding) : StringWriter(culture)
    {
        public override Encoding Encoding => encoding;
    }
}
