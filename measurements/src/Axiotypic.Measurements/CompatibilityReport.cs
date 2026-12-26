// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Measurements;

/// <summary>Independent results for identity and representation. Equivalent representations do not establish identity.</summary>
public sealed class CompatibilityReport
{
    internal CompatibilityReport(bool hasSameId, List<ValidationIssue> differences)
    {
        HasSameId = hasSameId;
        Differences = differences.ToImmutableArray();
    }

    /// <summary>Whether both the key and the revision agree.</summary>
    public bool HasSameId { get; }

    /// <summary>Whether the meaning and representation agree, excluding presentation metadata.</summary>
    public bool HasSameRepresentation => Differences.Count == 0;

    /// <summary>Representation differences or reasons compatibility could not be established.</summary>
    public IReadOnlyList<ValidationIssue> Differences { get; }
}
