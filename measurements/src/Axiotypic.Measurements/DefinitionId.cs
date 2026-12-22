// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>A case-sensitive variable key and an exact, positive revision.</summary>
public readonly record struct DefinitionId
{
    private readonly string? key;

    /// <summary>Creates an identifier without trimming or normalising its key.</summary>
    public DefinitionId(string key, int revision)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfLessThan(revision, 1);
        this.key = key;
        Revision = revision;
    }

    /// <summary>The publisher's key, or an empty string for the invalid default value.</summary>
    public string Key => key ?? string.Empty;

    /// <summary>The revision of the definition.</summary>
    public int Revision { get; }

    internal static void Validate(DefinitionId id)
    {
        if (id == default)
        {
            throw new ArgumentException("An initialised definition ID is required.", nameof(id));
        }
    }
}
