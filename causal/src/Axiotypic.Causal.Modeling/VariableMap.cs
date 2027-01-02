// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Causal.Modeling;

/// <summary>An immutable, one-to-one assignment of graph variables to ordinal source names.</summary>
public sealed class VariableMap
{
    private readonly ImmutableDictionary<DagVariable, string> _names;
    private readonly ImmutableHashSet<string> _sources;

    private VariableMap(ImmutableDictionary<DagVariable, string> names, ImmutableHashSet<string> sources)
    {
        _names = names;
        _sources = sources;
    }

    /// <summary>Creates an empty map. Unmapped variables use their graph IDs.</summary>
    public static VariableMap Create() => new(ImmutableDictionary<DagVariable, string>.Empty,
        ImmutableHashSet.Create<string>(StringComparer.Ordinal));

    /// <summary>Returns a new map that also gives the variable this source name in place of its graph ID.</summary>
    /// <remarks>This map does not change, so use the result. A second name for the same variable is an error.</remarks>
    /// <param name="variable">The graph variable to map.</param>
    /// <param name="sourceName">The name in the data or the specification. It matches exactly, including case.</param>
    /// <exception cref="ArgumentNullException">The variable or name is null.</exception>
    /// <exception cref="ArgumentException">The name is blank, or the variable or name is already assigned.</exception>
    public VariableMap WithMapping(DagVariable variable, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(variable);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);
        if (_names.ContainsKey(variable))
        {
            throw new ArgumentException("Assign each variable only once.", nameof(variable));
        }

        if (_sources.Contains(sourceName))
        {
            throw new ArgumentException("Assign each source name only once.", nameof(sourceName));
        }

        return new(_names.Add(variable, sourceName), _sources.Add(sourceName));
    }

    internal static Dictionary<string, DagVariable> Resolve(Dag graph, VariableMap? map)
    {
        Dictionary<string, DagVariable> matches = new(StringComparer.Ordinal);
        var assigned = 0;
        foreach (var variable in graph.Variables)
        {
            var name = variable.Id;
            if (map is not null && map._names.TryGetValue(variable, out var alias))
            {
                name = alias;
                assigned++;
            }

            if (!matches.TryAdd(name, variable))
            {
                throw new ArgumentException("A mapped name also identifies another variable.", nameof(map));
            }
        }

        if (map is not null && assigned != map._names.Count)
        {
            throw new ArgumentException("A mapped variable does not belong to this graph.", nameof(map));
        }

        return matches;
    }

    internal bool Contains(string name) => _sources.Contains(name);
}
