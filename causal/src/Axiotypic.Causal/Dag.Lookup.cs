// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Causal;

public sealed partial class Dag
{
    // Built on the first lookup. Threads that race build equal copies, and any of them will do.
    private Dictionary<string, DagVariable>? _byId;

    /// <summary>Returns the variable with this ID. The handle is the original one, so every query on this graph accepts it.</summary>
    /// <param name="id">The ID exactly as declared. IDs compare ordinally and are case sensitive.</param>
    /// <remarks>
    /// The first lookup takes linear time in the number of variables and keeps an index. Later ones take constant time on
    /// average. If an ID can be missing, use <see cref="TryGetVariable"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    /// <exception cref="KeyNotFoundException">
    /// The graph has no variable with this ID. A blank ID is never found, because no graph can contain one.
    /// </exception>
    public DagVariable GetVariable(string id) => TryGetVariable(id, out var variable) ? variable
        : throw new KeyNotFoundException("The graph has no variable with this ID. IDs are case sensitive.");

    /// <summary>Finds the variable with this ID, and returns whether the graph has one.</summary>
    /// <param name="id">The ID exactly as declared. IDs compare ordinally and are case sensitive.</param>
    /// <param name="variable">The original handle, or null if the graph has no variable with this ID.</param>
    /// <remarks>
    /// The first lookup takes linear time in the number of variables and keeps an index. Later ones take constant time on
    /// average. A blank ID is never found, because no graph can contain one.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    public bool TryGetVariable(string id, [NotNullWhen(true)] out DagVariable? variable)
    {
        ArgumentNullException.ThrowIfNull(id);
        _byId ??= Variables.ToDictionary(item => item.Id, StringComparer.Ordinal);
        return _byId.TryGetValue(id, out variable);
    }
}
