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

    /// <summary>Returns a new map replacing the variable's default name with the supplied source name.</summary>
    /// <exception cref="ArgumentNullException">The variable or name is null.</exception>
    /// <exception cref="ArgumentException">The name is blank, or the variable or name is already assigned.</exception>
    public VariableMap Map(DagVariable variable, string sourceName)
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
