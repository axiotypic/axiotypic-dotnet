// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>A case-sensitive variable key and an exact, positive revision.</summary>
public readonly record struct DefinitionId
{
    private readonly string? key;

    /// <summary>Creates an identifier without trimming or normalizing its key.</summary>
    /// <exception cref="ArgumentException">The key is null or blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The revision is less than one.</exception>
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

    // The hash that the compiler writes adds the revision to the hash of the key. The author of a catalog could then
    // choose revisions that all fall into one bucket of its table.
    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(key, Revision);

    internal static void Validate(DefinitionId id)
    {
        if (id == default)
        {
            throw new ArgumentException("An initialized definition ID is required.", nameof(id));
        }
    }
}
