// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Import;

/// <summary>The accepted rows and diagnostics from one completed read. No result is returned for an interrupted read.</summary>
public sealed class FrameImportResult
{
    internal FrameImportResult(ReadOnlyDataFrame frame, int recordCount, IReadOnlyList<int> indices,
        IReadOnlyDictionary<FrameImportReason, long> counts, IReadOnlyList<FrameImportIssue> issues, bool truncated)
    {
        Frame = frame;
        RecordCount = recordCount;
        SourceIndices = indices;
        CountsByReason = counts;
        Issues = issues;
        IssuesTruncated = truncated;
    }

    /// <summary>Gets the owned columns in declaration order.</summary>
    public ReadOnlyDataFrame Frame { get; }

    /// <summary>Gets the total number of input records.</summary>
    public int RecordCount { get; }

    /// <summary>Gets the number of accepted records.</summary>
    public int AcceptedCount => Frame.RowCount;

    /// <summary>Gets the number of rejected records. Multiple errors in one row count once.</summary>
    public int RejectedCount => RecordCount - AcceptedCount;

    /// <summary>Gets the original zero-based position of each accepted row in frame order.</summary>
    public IReadOnlyList<int> SourceIndices { get; }

    /// <summary>Gets field error counts, including errors omitted from the sample. Only observed reasons have entries.</summary>
    public IReadOnlyDictionary<FrameImportReason, long> CountsByReason { get; }

    /// <summary>Gets the first field errors in input order, up to the configured limit.</summary>
    public IReadOnlyList<FrameImportIssue> Issues { get; }

    /// <summary>Gets whether the sample omitted any field errors.</summary>
    public bool IssuesTruncated { get; }
}
