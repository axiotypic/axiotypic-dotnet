// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>A fault in the text passed to <see cref="Dagitty.Read"/>.</summary>
/// <remarks>The message describes the fault without quoting the input.</remarks>
public sealed class DagittyFormatException : FormatException
{
    internal DagittyFormatException(int line, int column, string reason)
        : base($"Line {line}, column {column}. {reason}")
    {
        Line = line;
        Column = column;
    }

    /// <summary>Gets the line, counting from one. CR, LF and CRLF each end one line.</summary>
    public int Line { get; }

    /// <summary>Gets the column, counting UTF-16 code units from one. A tab counts as one.</summary>
    public int Column { get; }
}
