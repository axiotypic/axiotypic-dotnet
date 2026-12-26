// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>Two definitions with the same key and revision could not be reconciled.</summary>
public sealed class DefinitionConflictException : ArgumentException
{
    internal DefinitionConflictException(DefinitionId id, int index, CompatibilityReport report, string? parameter)
        : base("DefinitionConflict. An existing definition has an incompatible representation.", parameter)
    {
        Id = id;
        Index = index;
        Report = report;
    }

    /// <summary>The disputed identifier.</summary>
    public DefinitionId Id { get; }

    /// <summary>The zero-based index of the conflicting entry in the supplied definitions or additions.</summary>
    public int Index { get; }

    /// <summary>The differences that prevented registration. Category positions are those in the conflicting entry.</summary>
    public CompatibilityReport Report { get; }
}
