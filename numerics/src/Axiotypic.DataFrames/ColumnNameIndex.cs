// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

// The name indexer needs the first match. A typed lookup or an import needs the first two to explain ambiguity.
internal sealed class ColumnNameIndex(int capacity)
{
    private readonly Dictionary<string, (int First, int Second)> _positions = new(capacity, StringComparer.Ordinal);

    internal int Count => _positions.Count;
    internal IEnumerable<string> Names => _positions.Keys;
    internal bool HasDuplicateNames { get; private set; }

    internal void Add(string? name, int position)
    {
        if (name is not null && !_positions.TryAdd(name, (position, -1)) && _positions[name] is { Second: -1 } match)
        {
            _positions[name] = (match.First, position);
            HasDuplicateNames = true;
        }
    }

    internal bool TryFind(string name, out (int First, int? Second) match)
    {
        var found = _positions.TryGetValue(name, out var positions);
        match = found ? (positions.First, positions.Second < 0 ? null : positions.Second) : default;
        return found;
    }
}
