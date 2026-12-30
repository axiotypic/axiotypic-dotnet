// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The smallest undirected graph containing a hierarchical log-linear model.</summary>
/// <remarks>
/// Every table axis is a vertex. Two vertices are adjacent when the hierarchy contains their pair.
/// This describes the terms, including the fixed sampling margin. Offsets and support restrictions can
/// change the independence statements that would otherwise follow from the graph.
/// </remarks>
public sealed partial class ModelGraph
{
    /// <summary>The default limit on nodes visited while enumerating maximal cliques.</summary>
    public const int DefaultMaxSearchNodes = 10_000;

    private readonly Dictionary<TableAxis, int> _positions;
    private readonly BigInteger[] _neighbors;
    private readonly HashSet<BigInteger> _terms;
    private readonly BigInteger _all;

    private ModelGraph(LogLinearSpec spec, int maxSearchNodes)
    {
        Spec = spec;
        var axes = spec.Table.Axes;
        _positions = axes.Index().ToDictionary(pair => pair.Item, pair => pair.Index);
        _all = Bit(axes.Count) - 1;
        _neighbors = new BigInteger[axes.Count];
        _terms = [];
        var maximal = new HashSet<BigInteger>();
        // The hierarchy is closed and smaller terms come first. A nonmaximal term has an immediate parent.
        foreach (var term in spec.Terms)
        {
            var set = BigInteger.Zero;
            foreach (var i in term.AxisIndices)
                set |= Bit(i);
            _terms.Add(set);
            if (term.IsIntercept)
                continue;
            maximal.Add(set);
            foreach (var i in term.AxisIndices)
                maximal.Remove(set ^ Bit(i));
            if (term.AxisIndices.Count == 2)
            {
                var i = term.AxisIndices[0];
                var j = term.AxisIndices[1];
                _neighbors[i] |= Bit(j);
                _neighbors[j] |= Bit(i);
            }
        }

        MaximalGenerators = maximal.Order().Select(AsGenerator).ToImmutableArray();
        var cliques = FindCliques(maxSearchNodes);
        IsGraphical = maximal.SetEquals(cliques);
        var (order, cycle) = FindOrderOrCycle();
        ChordlessCycle = cycle;
        if (order.Length == 0)
        {
            MaximalCliques = cliques.Select(AsGenerator).ToImmutableArray();
            return;
        }

        PerfectOrder = order.Select(i => axes[i]).ToImmutableArray();
        // In reverse elimination order a clique is complete when its last vertex is reached.
        var rank = new int[axes.Count];
        for (var i = 0; i < order.Length; i++)
            rank[order[i]] = i;
        var ordered = cliques.OrderByDescending(set => Members(set).Min(i => rank[i])).ToArray();
        MaximalCliques = ordered.Select(AsGenerator).ToImmutableArray();
        var seen = BigInteger.Zero;
        var separators = new Dictionary<BigInteger, int>();
        foreach (var clique in ordered)
        {
            var shared = seen & clique;
            if (!seen.IsZero)
                separators[shared] = separators.GetValueOrDefault(shared) + 1;
            seen |= clique;
        }

        Separators = separators.Select(pair => ((IReadOnlyList<TableAxis>)Axes(pair.Key), pair.Value)).ToImmutableArray();
    }

    /// <summary>Gets the original specification and its bound sampling plan.</summary>
    public LogLinearSpec Spec { get; }

    /// <summary>Gets the maximal nonempty terms after conditioning and any reductions.</summary>
    public IReadOnlyList<Generator> MaximalGenerators { get; }

    /// <summary>Gets the generators of the smallest containing graphical model.</summary>
    /// <remarks>For a chordal graph each clique meets the union of its predecessors in a subset of one predecessor.</remarks>
    public IReadOnlyList<Generator> MaximalCliques { get; }

    /// <summary>Gets whether the maximal generators equal the maximal cliques.</summary>
    public bool IsGraphical { get; }

    /// <summary>Gets whether every cycle of length four or more has an edge between nonconsecutive vertices.</summary>
    public bool IsChordal => ChordlessCycle.Count == 0;

    /// <summary>Gets whether the model is graphical and its graph is chordal.</summary>
    public bool IsDecomposable => IsGraphical && IsChordal;

    /// <summary>Gets a perfect elimination order of the graph, or an empty list if it is not chordal.</summary>
    /// <remarks>Each vertex's neighbors later in the order form a clique.</remarks>
    public IReadOnlyList<TableAxis> PerfectOrder { get; } = [];

    /// <summary>Gets one induced cycle of length at least four, without repeating the start. Empty for a chordal graph.</summary>
    public IReadOnlyList<TableAxis> ChordlessCycle { get; }

    /// <summary>Gets the distinct intersections with preceding cliques and their counts. Empty for a nonchordal graph.</summary>
    /// <remarks>The empty separator occurs once for each connected component after the first.</remarks>
    public IReadOnlyList<(IReadOnlyList<TableAxis> Axes, int Multiplicity)> Separators { get; } = [];

    /// <summary>Analyzes the hierarchy without fitting it or expanding the cliques into model terms.</summary>
    /// <param name="spec">The specification with its sampling terms. The graph retains this immutable object.</param>
    /// <param name="maxSearchNodes">Maximum number of partial cliques visited, including the empty starting set.</param>
    /// <exception cref="ArgumentOutOfRangeException">The search limit is nonpositive or exceeded, or the table has
    /// more than 4,096 axes.</exception>
    public static ModelGraph Analyze(LogLinearSpec spec, int maxSearchNodes = DefaultMaxSearchNodes)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSearchNodes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(spec.Table.Axes.Count, LogLinearSpec.DefaultMaxTerms, nameof(spec));
        return new ModelGraph(spec, maxSearchNodes);
    }

    /// <summary>Tests whether deleting the given vertices cuts every path between the two sides.</summary>
    /// <remarks>All three sets must be disjoint. The graph does not keep the arrays.</remarks>
    /// <exception cref="ArgumentException">A side is empty, an axis is repeated or an axis is not from this table.</exception>
    public bool Separates(TableAxis[] left, TableAxis[] right, params TableAxis[] given)
    {
        var start = Resolve(left, nameof(left));
        var end = Resolve(right, nameof(right), start);
        var blocked = Resolve(given, nameof(given), start | end, allowEmpty: true);
        return (Reachable(start, _all ^ blocked) & end).IsZero;
    }

    private BigInteger Resolve(IReadOnlyList<TableAxis> axes, string parameter, BigInteger excluded = default,
        bool allowEmpty = false)
    {
        ArgumentNullException.ThrowIfNull(axes, parameter);
        if (!allowEmpty && axes.Count == 0)
            throw new ArgumentException("Supply at least one axis.", parameter);
        var set = BigInteger.Zero;
        foreach (var axis in axes)
        {
            if (axis is null || !_positions.TryGetValue(axis, out var i) || !((excluded | set) & Bit(i)).IsZero)
                throw new ArgumentException("Use distinct axes of the original table.", parameter);
            set |= Bit(i);
        }

        return set;
    }

    private BigInteger Reachable(BigInteger start, BigInteger allowed)
    {
        var reached = start;
        var next = start;
        while (!next.IsZero)
        {
            var i = First(next);
            var added = _neighbors[i] & allowed & ~reached;
            reached |= added;
            next = (next ^ Bit(i)) | added;
        }

        return reached;
    }

    // Bit positions are table positions, including positions beyond the first machine word.
    private static BigInteger Bit(int i) => BigInteger.One << i;
    private static int First(BigInteger set) => (int)BigInteger.TrailingZeroCount(set);

    private static IEnumerable<int> Members(BigInteger set)
    {
        while (!set.IsZero)
        {
            var i = First(set);
            yield return i;
            set ^= Bit(i);
        }
    }

    private ImmutableArray<TableAxis> Axes(BigInteger set) =>
        Members(set).Select(i => Spec.Table.Axes[i]).ToImmutableArray();

    private Generator AsGenerator(BigInteger set) =>
        Generator.Of(Members(set).Select(i => Spec.Table.Axes[i]).ToArray());
}
