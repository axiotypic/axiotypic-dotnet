// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Causal.Modeling;

/// <summary>Associates graph variables with source names in a regression specification. All comparisons are ordinal.</summary>
public sealed class VariableMap
{
    private readonly ImmutableDictionary<Variable, string> _names;

    private VariableMap(ImmutableDictionary<Variable, string> names) => _names = names;

    /// <summary>Starts with each variable's ID as its source name.</summary>
    public static VariableMap Create() => new(ImmutableDictionary<Variable, string>.Empty);

    /// <summary>Returns a new map with one explicit name, which can be the ID itself.</summary>
    /// <exception cref="ArgumentException">The name is blank, or the variable or name is already mapped.</exception>
    public VariableMap Map(Variable variable, string name)
    {
        ArgumentNullException.ThrowIfNull(variable);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_names.ContainsKey(variable) || _names.Values.Contains(name, StringComparer.Ordinal))
        {
            throw new ArgumentException("Map each variable and source name only once.", nameof(name));
        }

        return new(_names.Add(variable, name));
    }

    internal bool IsExplicit(Variable variable) => _names.ContainsKey(variable);

    internal Dictionary<string, Variable> Resolve(Dag graph)
    {
        foreach (var variable in _names.Keys)
        {
            graph.Parents(variable);
        }

        var sources = new Dictionary<string, Variable>(StringComparer.Ordinal);
        foreach (var variable in graph.Variables)
        {
            var name = _names.GetValueOrDefault(variable, variable.Id);
            if (!sources.TryAdd(name, variable))
            {
                throw new ArgumentException("An explicit source name also matches another variable's ID. Map both variables.");
            }
        }

        return sources;
    }
}
