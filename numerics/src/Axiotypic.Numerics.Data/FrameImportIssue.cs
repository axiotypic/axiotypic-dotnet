// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Data;

/// <summary>One rejected field, without the raw value, provider details or a conversion exception.</summary>
public sealed class FrameImportIssue
{
    internal FrameImportIssue(string source, int recordIndex, ColumnBuffer column, FrameImportReason reason)
    {
        Source = source;
        RecordIndex = recordIndex;
        InputColumn = column.Ordinal;
        Column = column.Field.Name;
        ExpectedType = column.Field.ItemType;
        Reason = reason;
    }

    /// <summary>Gets the diagnostic label of the source.</summary>
    public string Source { get; }

    /// <summary>Gets the zero-based position in the input, including earlier rejected records.</summary>
    public int RecordIndex { get; }

    /// <summary>Gets the zero-based source ordinal, or null for a record selector.</summary>
    public int? InputColumn { get; }

    /// <summary>Gets the logical name of the destination column.</summary>
    public string Column { get; }

    /// <summary>Gets the destination element type.</summary>
    public Type ExpectedType { get; }

    /// <summary>Gets the reason this field was rejected.</summary>
    public FrameImportReason Reason { get; }
}
