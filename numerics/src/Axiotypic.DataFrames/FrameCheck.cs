// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>The result of matching column names and types without reading any cells.</summary>
public sealed class FrameCheck
{
    internal FrameCheck(List<FrameIssue> issues) => Issues = issues.AsReadOnly();

    /// <summary>Gets whether every requirement was met.</summary>
    public bool IsValid => Issues.Count == 0;

    /// <summary>Gets all problems in field order, followed by extra columns in frame order for an exact check.</summary>
    public IReadOnlyList<FrameIssue> Issues { get; }
}
