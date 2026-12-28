// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>Writes the result of a command in the format that the user chooses.</summary>
/// <typeparam name="T">The type of the result.</typeparam>
/// <remarks>
/// <para>A command supports the formats that are set here.</para>
/// <para>
/// The whole result is made first and then written in one piece. If making it fails, nothing is written. A
/// <see cref="TableWriter"/> of the tool's own writes to the output itself, so it must keep to this rule by itself.
/// </para>
/// </remarks>
public sealed class ResultWriter<T>
{
    /// <summary>Makes the content for text, Markdown and HTML. Use the options to format values for the output.</summary>
    /// <remarks>
    /// <para>The options use <see cref="Culture"/>. Redirected output has no limit on rows, columns or digits.</para>
    /// <para>
    /// At a terminal, text saves each figure as a temporary HTML page and shows its path. The page can hold private data
    /// and the writer leaves it in place. If making or writing the result fails, or is canceled, the writer deletes the
    /// pages that it saved. Redirected text and Markdown describe each figure. HTML embeds it in the page.
    /// </para>
    /// </remarks>
    public Func<T, ContentOptions, RichContent>? Content { get; init; }

    /// <summary>Writes the result as lines of text, in place of <see cref="Content"/> if both are set.</summary>
    public Action<T, LineWriter>? Text { get; init; }

    /// <summary>Makes a table of the result.</summary>
    public Func<T, Table>? Table { get; init; }

    /// <summary>
    /// The type information for <see cref="JsonSerializer"/>. The writer supplies the encoding and line ending.
    /// For legacy encodings, the library escapes non-ASCII characters in the JSON.
    /// </summary>
    public JsonTypeInfo<T>? Json { get; init; }

    /// <summary>
    /// The culture for numbers and dates in content, text and tables. The default is the invariant culture. It is the current culture
    /// while <see cref="Content"/>, <see cref="Text"/>, <see cref="Table"/> and <see cref="TableWriter"/> run.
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
    /// Writes a table in place of this library, for example with borders. It gets the table and the writer for the output.
    /// </summary>
    public Action<Table, TextWriter>? TableWriter { get; init; }

    /// <summary>
    /// The target width in terminal cells. By default the writer leaves one cell free on the terminal and sets no limit
    /// for redirected output. It never narrows a column below ten cells or wraps the title, notes or empty message.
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
        if (!IsSet(defaultFormat))
        {
            throw new ArgumentException(NotSet(defaultFormat), nameof(defaultFormat));
        }

        OutputFormat[] formats = [.. OutputFormat.All.Where(IsSet)];
        return new Option<OutputFormat>(name, aliases)
        {
            Description = "How to write the result.",
            DefaultValueFactory = _ => defaultFormat,
            // The option reports any other value, but a validator of the command can read the option before that.
            CustomParser = result => formats.FirstOrDefault(format => format.ToString() == result.Tokens[0].Value, defaultFormat),
        }.AcceptOnlyFromAmong([.. formats.Select(format => format.ToString())]);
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
        if (!IsSet(format))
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
            if (text is null)
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            await output.WriteAsync(text.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            // The command failed, so its private pages must not stay in a directory that the user may never hear of.
            figures.ForEach(Delete);
            throw;
        }
    }

    /// <summary>
    /// Formats the result, and adds the temporary directory of saved figures to <paramref name="figures"/>. The result is
    /// <see langword="null"/> if the tool's own table writer has written it.
    /// </summary>
    private string? Show(
        T result, OutputFormat format, TextWriter output, TerminalSettings? terminal, List<string> figures, CancellationToken cancellationToken)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = Culture;
        try
        {
            if (format == OutputFormat.Table && TableWriter is { } own)
            {
                var table = EncodedTable.Of(Table!(result), output.Encoding);
                cancellationToken.ThrowIfCancellationRequested();
                own(table, output);
                return null;
            }

            using var lines = new Buffer(Culture, output.Encoding) { NewLine = output.NewLine };
            if (format == OutputFormat.Text && Text is { } write)
            {
                write(result, new LineWriter(lines, output.Encoding));
            }
            else if (format == OutputFormat.Table)
            {
                EncodedTable.Of(Table!(result), output.Encoding).WriteTo(lines, TableWidth ?? (terminal ?? TerminalSettings.For(output)).Width);
            }
            else
            {
                WriteContent(result, format, lines, terminal ?? TerminalSettings.For(output), figures, cancellationToken);
            }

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
            // At a terminal a figure can create a file before the buffer reaches the output.
            cancellationToken.ThrowIfCancellationRequested();
            writer.WriteBlock(block);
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

    private bool IsSet(OutputFormat format)
    {
        if (format == OutputFormat.Text)
        {
            return Text is not null || Content is not null;
        }

        if (format == OutputFormat.Table)
        {
            return Table is not null;
        }

        return format == OutputFormat.Json ? Json is not null : Content is not null;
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
