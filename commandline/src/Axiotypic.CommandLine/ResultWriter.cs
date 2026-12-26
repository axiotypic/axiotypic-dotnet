// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.CommandLine;

/// <summary>Writes the result of a command as text, a table or JSON.</summary>
/// <typeparam name="T">The type of the result.</typeparam>
/// <remarks>
/// <para>A command supports the formats that are set here: <see cref="Text"/>, <see cref="Table"/> and <see cref="Json"/>.</para>
/// <para>
/// The whole result is made first and then written in one piece. If making it fails, nothing is written. A
/// <see cref="TableWriter"/> of the tool's own writes to the output itself, so it must keep to this rule by itself.
/// </para>
/// </remarks>
public sealed class ResultWriter<T>
{
    /// <summary>Writes the result as lines of text.</summary>
    public Action<T, LineWriter>? Text { get; init; }

    /// <summary>Makes a table of the result.</summary>
    public Func<T, Table>? Table { get; init; }

    /// <summary>
    /// The type information for <see cref="JsonSerializer"/>. The writer supplies the encoding and line ending.
    /// For legacy encodings, the library escapes non-ASCII characters in the JSON.
    /// </summary>
    public JsonTypeInfo<T>? Json { get; init; }

    /// <summary>
    /// The culture for numbers and dates in text and tables. The default is the invariant culture. It is the current culture
    /// while <see cref="Text"/>, <see cref="Table"/> and <see cref="TableWriter"/> run.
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

        OutputFormat[] formats = [.. new[] { OutputFormat.Text, OutputFormat.Table, OutputFormat.Json }.Where(IsSet)];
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
    /// Checked before making the result and again before writing it or calling <see cref="TableWriter"/>.
    /// </param>
    /// <returns>A task that ends when the result is written.</returns>
    /// <exception cref="ArgumentException">The format is not set here.</exception>
    public async Task WriteAsync(T result, OutputFormat format, TextWriter output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(output);
        if (!IsSet(format))
        {
            throw new ArgumentException(NotSet(format), nameof(format));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var text = format == OutputFormat.Json ? JsonText.Make(result, Json!, output) : Show(result, format, output, cancellationToken);
        if (text is null)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        await output.WriteAsync(text.AsMemory(), CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Makes text or a table. The result is <see langword="null"/> if the tool's own table writer has written it.</summary>
    private string? Show(T result, OutputFormat format, TextWriter output, CancellationToken cancellationToken)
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

            using var lines = new StringWriter(Culture) { NewLine = output.NewLine };
            if (format == OutputFormat.Text)
            {
                Text!(result, new LineWriter(lines, output.Encoding));
            }
            else
            {
                TableText.Write(EncodedTable.Of(Table!(result), output.Encoding), lines, TableWidth ?? TerminalWidth(output));
            }

            return lines.ToString();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private bool IsSet(OutputFormat format) =>
        format == OutputFormat.Text ? Text is { } : format == OutputFormat.Table ? Table is { } : Json is { };

    private static string NotSet(OutputFormat format) => $"This result cannot be written as {format}.";

    private static int? TerminalWidth(TextWriter output)
    {
        if (!ReferenceEquals(output, Console.Out) || Console.IsOutputRedirected)
        {
            return null;
        }

        try
        {
            // Some terminals move to the next line as soon as a line is full, and a line ending would then leave a gap.
            return Console.WindowWidth is > 1 and var width ? width - 1 : null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}
