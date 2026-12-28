// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>
/// Writes the lines of a result as text. It escapes the control characters in each value, so that data cannot move the
/// cursor, change colors or hide other output.
/// </summary>
/// <seealso cref="ResultWriter{T}.Text"/>
public sealed class LineWriter
{
    private readonly TextWriter _writer;
    private readonly Values _values;

    /// <param name="writer">Gets the lines.</param>
    /// <param name="encoding">The encoding of the output that they go to in the end.</param>
    internal LineWriter(TextWriter writer, Encoding encoding)
    {
        _writer = writer;
        _values = new Values(encoding);
    }

    /// <summary>Writes one line.</summary>
    /// <param name="line">
    /// An interpolated string, such as <c>$"{file.Name} has {file.Lines} lines"</c>. The text between the values is the
    /// tool's own and stays as it is. Numbers and dates use <see cref="ResultWriter{T}.Culture"/>.
    /// </param>
    public void WriteLine(FormattableString line)
    {
        ArgumentNullException.ThrowIfNull(line);
        _writer.WriteLine(line.ToString(_values));
    }

    private sealed class Values(Encoding encoding) : IFormatProvider, ICustomFormatter
    {
        public object? GetFormat(Type? formatType) =>
            formatType == typeof(ICustomFormatter) ? this : CultureInfo.CurrentCulture.GetFormat(formatType);

        public string Format(string? format, object? arg, IFormatProvider? formatProvider) =>
            DisplayText.In(encoding, DisplayText.Of(arg, format));
    }
}
