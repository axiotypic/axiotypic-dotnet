// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.DataFrames;

/// <summary>The result of matching column names and types without reading any cells.</summary>
public sealed class FrameCheck
{
    // A read-only wrapper would expose the list through ICollection.SyncRoot.
    internal FrameCheck(List<FrameIssue> issues) => Issues = issues.ToImmutableArray();

    /// <summary>Gets whether every requirement was met.</summary>
    public bool IsValid => Issues.Count == 0;

    /// <summary>Gets all problems in field order, followed by extra columns in frame order for an exact check.</summary>
    public IReadOnlyList<FrameIssue> Issues { get; }
}
