// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A family of hierarchies for one experiment, bounded by a required model and a largest model.</summary>
public sealed class CandidateSet
{
    private readonly Dictionary<string, int> _positions = new(StringComparer.Ordinal);
    private readonly BigInteger[] _parents;
    private readonly BigInteger[] _children;

    private CandidateSet(LogLinearSpec required, LogLinearSpec largest)
    {
        Required = required;
        Largest = largest;
        var terms = largest.Terms;
        _parents = new BigInteger[terms.Count];
        _children = new BigInteger[terms.Count];
        for (var i = 0; i < terms.Count; i++)
        {
            var axes = terms[i].AxisIndices;
            _positions.Add(Key(axes), i);
            foreach (var axis in axes)
            {
                var parent = _positions[Key(axes.Where(a => a != axis))];
                _parents[i] |= Bit(parent);
                _children[parent] |= Bit(i);
            }
        }

        Full = Bit(terms.Count) - 1;
        Minimum = Mask(required, nameof(required));
    }

    /// <summary>Gets the model of forced terms, including the sampling margin.</summary>
    public LogLinearSpec Required { get; }

    /// <summary>Gets all permitted terms in the order used to break ties.</summary>
    public LogLinearSpec Largest { get; }

    /// <summary>Retains two immutable specifications of the same experiment.</summary>
    /// <exception cref="ArgumentException">The experiments differ, a required term is absent from the largest model,
    /// or the family exceeds 4,096 terms.</exception>
    public static CandidateSet Create(LogLinearSpec required, LogLinearSpec largest)
    {
        ArgumentNullException.ThrowIfNull(required);
        ArgumentNullException.ThrowIfNull(largest);
        TableComparison.CheckExperiment(required, largest, nameof(required));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(largest.Terms.Count, LogLinearSpec.DefaultMaxTerms, nameof(largest));
        return new CandidateSet(required, largest);
    }

    /// <summary>Returns all terms up to the given order, including every required term regardless of order.</summary>
    public LogLinearSpec AllOfOrder(int order)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(order);
        return Spec(Minimum | (Bit(Largest.Terms.TakeWhile(t => t.Axes.Count <= order).Count()) - 1));
    }

    internal BigInteger Full { get; }
    internal BigInteger Minimum { get; }
    internal static BigInteger Bit(int i) => BigInteger.One << i;
    private static string Key(IEnumerable<int> axes) => string.Join(",", axes);

    internal BigInteger Mask(LogLinearSpec spec, string parameter)
    {
        TableComparison.CheckExperiment(spec, Largest, parameter);
        var mask = BigInteger.Zero;
        foreach (var term in spec.Terms)
        {
            if (!_positions.TryGetValue(Key(term.AxisIndices), out var position))
                throw new ArgumentException("The model contains a term outside the candidate set.", parameter);
            mask |= Bit(position);
        }

        if ((mask & Minimum) != Minimum)
            throw new ArgumentException("The model omits a required term.", parameter);
        return mask;
    }

    internal LogLinearSpec Spec(BigInteger mask) =>
        TableModels.WithTerms(Largest, Largest.Terms.Where((_, i) => !(mask & Bit(i)).IsZero));

    // Highest order first. Each group has the positions of its optional terms.
    internal IGrouping<int, int>[] OptionalOrders() => [.. Enumerable.Range(1, Largest.Terms.Count - 1)
        .Where(i => (Minimum & Bit(i)).IsZero).GroupBy(i => Largest.Terms[i].Axes.Count).OrderByDescending(group => group.Key)];

    internal bool CanChange(BigInteger current, int i, bool add) => add
        ? (current & _parents[i]) == _parents[i]
        : (current & _children[i]).IsZero && (Minimum & Bit(i)).IsZero;

    internal BigInteger WithoutEdge(BigInteger current, TableTerm edge)
    {
        for (var j = 1; j < Largest.Terms.Count; j++)
        {
            if (edge.AxisIndices.All(Largest.Terms[j].AxisIndices.Contains))
                current &= ~Bit(j);
        }

        return current;
    }
}
