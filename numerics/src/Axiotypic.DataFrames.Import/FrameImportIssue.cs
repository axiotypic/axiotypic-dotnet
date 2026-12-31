// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Import;

/// <summary>One rejected field, without the raw value, provider details or a conversion exception.</summary>
public sealed class FrameImportIssue
{
    internal FrameImportIssue(string source, int recordIndex, ColumnBuffer? column, FrameImportReason reason,
        long? startLine, int? inputColumn, int? position)
    {
        Source = source;
        RecordIndex = recordIndex;
        StartLine = startLine;
        Position = position;
        InputColumn = inputColumn ?? column?.Ordinal;
        Column = column?.Field.Name ?? string.Empty;
        ExpectedType = column?.Field.ItemType ?? typeof(string);
        Reason = reason;
    }

    // For a reader that finds the names and the types in the file itself, and so has no fields to bind.
    internal FrameImportIssue(string source, int recordIndex, int inputColumn, string column, Type expectedType,
        FrameImportReason reason)
    {
        Source = source;
        RecordIndex = recordIndex;
        InputColumn = inputColumn;
        Column = column;
        ExpectedType = expectedType;
        Reason = reason;
    }

    /// <summary>Gets the diagnostic label of the source.</summary>
    public string Source { get; }

    /// <summary>Gets the zero-based position in the input, including earlier rejected records.</summary>
    public int RecordIndex { get; }

    /// <summary>Gets the one-based physical line where a text record starts, including the header, or null for other sources.</summary>
    public long? StartLine { get; }

    /// <summary>Gets the zero-based source ordinal, or null for a record selector.</summary>
    public int? InputColumn { get; }

    /// <summary>Gets the one-based position in bytes where the field starts in a fixed-width record, or null for other
    /// sources. For a record of the wrong length, this is the first position where it differs from the layout.</summary>
    public int? Position { get; }

    /// <summary>Gets the logical destination name, or an empty string for an input without a destination.</summary>
    public string Column { get; }

    /// <summary>Gets the destination element type, or the string type for an unbound text field.</summary>
    public Type ExpectedType { get; }

    /// <summary>Gets the reason this field was rejected.</summary>
    public FrameImportReason Reason { get; }
}
