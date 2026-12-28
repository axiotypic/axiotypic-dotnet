// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>A handle to one declaration in a <see cref="DagBuilder"/> and the snapshots that include it.</summary>
/// <remarks>Two declarations with the same ID in different builders have distinct handles.</remarks>
public sealed class DagVariable
{
    internal DagVariable(int index, string id, bool isLatent, int? time)
    {
        Index = index;
        Id = id;
        IsLatent = isLatent;
        Time = time;
    }

    /// <summary>Gets the ID exactly as declared. IDs compare ordinally and are case sensitive.</summary>
    public string Id { get; }

    /// <summary>Gets whether the variable is latent. Both observed and latent variables participate in path searches.</summary>
    public bool IsLatent { get; }

    /// <summary>Gets the measurement order, or null if none was declared. Lower values mean earlier measurements.</summary>
    public int? Time { get; }

    internal int Index { get; }

    // The declaration itself identifies its owner. An index alone can be reused after an edit is discarded.
    internal bool BelongsTo(IReadOnlyList<DagVariable> variables)
        => Index < variables.Count && variables[Index] == this;

    /// <summary>Returns the ID as declared, including any control characters.</summary>
    /// <remarks>Escape an untrusted ID before writing it to a terminal or log.</remarks>
    public override string ToString() => Id;
}
