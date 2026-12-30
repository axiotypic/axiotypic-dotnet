// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Adds up the weights of the tables that have the same values of some statistics.</summary>
internal sealed class OutcomeGroups
{
    private readonly Dictionary<long[], Mass> _groups = new(new ValueComparer());
    private readonly Dictionary<long[], Mass>.AlternateLookup<ReadOnlySpan<long>> _lookup;

    internal OutcomeGroups() => _lookup = _groups.GetAlternateLookup<ReadOnlySpan<long>>();

    internal int Count => _groups.Count;

    /// <summary>Adds a weight, and copies the values if they are new.</summary>
    internal void Add(ReadOnlySpan<long> values, Mass mass) =>
        _lookup[values] = _lookup.TryGetValue(values, out var sum) ? sum + mass : mass;

    /// <summary>Puts the groups in lexicographic order.</summary>
    /// <param name="observed">The values for the observed table, or null if there is none.</param>
    /// <param name="relativeError">A bound on the relative error of each weight.</param>
    internal ConditionalDistribution ToDistribution(long[]? observed, double relativeError)
    {
        var outcomes = _groups.Keys.ToArray();
        Array.Sort(outcomes, static (left, right) => left.AsSpan().SequenceCompareTo(right));
        return new ConditionalDistribution(outcomes, Array.ConvertAll(outcomes, outcome => _groups[outcome]), relativeError,
            observed is null ? null : Array.FindIndex(outcomes, outcome => outcome.AsSpan().SequenceEqual(observed)));
    }

    private sealed class ValueComparer : IEqualityComparer<long[]>, IAlternateEqualityComparer<ReadOnlySpan<long>, long[]>
    {
        public bool Equals(long[]? x, long[]? y) => x.AsSpan().SequenceEqual(y);

        public int GetHashCode(long[] obj) => GetHashCode(obj.AsSpan());

        public bool Equals(ReadOnlySpan<long> alternate, long[] other) => alternate.SequenceEqual(other);

        public int GetHashCode(ReadOnlySpan<long> alternate)
        {
            var hash = new HashCode();
            foreach (var value in alternate)
                hash.Add(value);
            return hash.ToHashCode();
        }

        public long[] Create(ReadOnlySpan<long> alternate) => alternate.ToArray();
    }
}
