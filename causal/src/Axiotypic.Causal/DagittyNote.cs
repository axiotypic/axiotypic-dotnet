// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>A drawing instruction that <see cref="Dagitty.Read"/> did not keep.</summary>
public sealed class DagittyNote
{
    internal DagittyNote(int line, int column, string message)
    {
        Line = line;
        Column = column;
        Message = message;
    }

    /// <summary>Gets the line of the property, counting from one.</summary>
    public int Line { get; }

    /// <summary>Gets the column of the property, counting UTF-16 code units from one.</summary>
    public int Column { get; }

    /// <summary>Gets the reason the reader left out the property.</summary>
    public string Message { get; }
}
