// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>The fault that stopped <see cref="Dagitty.TryParseWithFault"/>, and where it is in the text.</summary>
public sealed class DagittyFault
{
    internal DagittyFault(int line, int column, string reason)
    {
        Line = line;
        Column = column;
        Reason = reason;
    }

    /// <summary>Gets the line, counting from one. CR, LF and CRLF each end one line.</summary>
    public int Line { get; }

    /// <summary>Gets the column, counting UTF-16 code units from one. A tab counts as one.</summary>
    public int Column { get; }

    /// <summary>Gets a description of the fault that does not quote the input or repeat the location.</summary>
    public string Reason { get; }
}
