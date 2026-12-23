// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.CommandLine;

/// <summary>
/// Writes the lines of a result as text. It escapes the control characters in each value, so that data cannot move the
/// cursor, change colors or hide other output.
/// </summary>
/// <seealso cref="ResultWriter{T}.Text"/>
public sealed class LineWriter
{
    private readonly TextWriter _writer;

    internal LineWriter(TextWriter writer) => _writer = writer;

    /// <summary>Writes one line.</summary>
    /// <param name="line">
    /// An interpolated string, such as <c>$"{file.Name} has {file.Lines} lines"</c>. The text between the values is the
    /// tool's own and stays as it is. Numbers and dates use <see cref="ResultWriter{T}.Culture"/>.
    /// </param>
    public void WriteLine(FormattableString line)
    {
        ArgumentNullException.ThrowIfNull(line);
        _writer.WriteLine(line.ToString(Values.Instance));
    }

    private sealed class Values : IFormatProvider, ICustomFormatter
    {
        public static Values Instance { get; } = new();

        public object? GetFormat(Type? formatType) =>
            formatType == typeof(ICustomFormatter) ? this : CultureInfo.CurrentCulture.GetFormat(formatType);

        public string Format(string? format, object? arg, IFormatProvider? formatProvider) => DisplayText.Of(arg, format);
    }
}
