// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A closed-form fit from clique margins and their separators (Christensen, §5.2).</summary>
/// <remarks>https://doi.org/10.1007/978-3-031-69038-9. Only positive fits on the declared active support qualify.</remarks>
public sealed class Decomposable
{
    private readonly double[] _means;

    private Decomposable(ModelGraph graph, string? reason, double[] means) =>
        (Graph, Ineligibility, _means) = (graph, reason, means);

    /// <summary>Gets the cliques and separator multiplicities used in the calculation.</summary>
    public ModelGraph Graph { get; }

    /// <summary>Gets the reason the formula cannot be used, or null on success.</summary>
    public string? Ineligibility { get; }

    /// <summary>Gets the means in full cell order, zero for inactive cells. Empty on failure.</summary>
    public ReadOnlySpan<double> FittedCounts => _means;

    /// <summary>Multiplies clique totals and divides by separator totals, once per occurrence.</summary>
    /// <remarks>The active support must equal the join of its clique projections. Within each separator level,
    /// differences in log offsets across the new levels must agree to absolute tolerance 10⁻¹⁰. Only active
    /// cells enter the check.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The budget is nonpositive or the graph exceeds its search limits.</exception>
    public static Decomposable Fit(LogLinearSpec spec, long maxWorkspaceBytes = LogLinearOptions.DefaultMaxWorkspaceBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxWorkspaceBytes);
        cancellationToken.ThrowIfCancellationRequested();
        var graph = ModelGraph.Analyze(spec);
        Decomposable Reject(string reason) => new(graph, reason, []);
        if (!graph.IsDecomposable)
            return Reject("The model must be graphical and chordal.");
        var table = spec.Table;
        var size = table.Counts.Length;
        if (spec.Sample.ActiveCells.IsEmpty)
            return Reject("The support is empty.");
        if (32L * size > maxWorkspaceBytes)
            return Reject($"The margin calculation needs {32L * size} bytes, exceeding {maxWorkspaceBytes}.");

        // Test the join on possible rows, independently of observed zeros. A missing combination of
        // individually possible clique levels would get a positive count from the product.
        var logs = new double[size];
        var joined = new bool[size];
        Array.Fill(joined, true);
        foreach (var clique in graph.MaximalCliques)
        {
            if (!Accumulate(clique.Axes, 1))
                return Reject("A possible clique level has zero observations. Check boundary support.");
        }

        if (joined.Count(value => value) != spec.Sample.ActiveCells.Length)
            return Reject("The active support does not factor over the cliques.");
        if (graph.MaximalCliques.Count > 1 && spec.Offset is { } offset && offset.Values.ContainsAnyExcept(offset.Values[0])
            && !OffsetFactors(graph, offset.Values, cancellationToken))
            return Reject("The log offset does not factor over the cliques.");
        foreach (var (axes, multiplicity) in graph.Separators)
        {
            if (!Accumulate(axes, -multiplicity))
                return Reject("A required separator has a zero denominator.");
        }

        foreach (var cell in spec.Sample.ActiveCells)
        {
            logs[cell] = Math.Exp(logs[cell]);
            if (logs[cell] == 0 || !double.IsFinite(logs[cell]))
                return Reject("An active fitted count is outside the range of positive finite doubles.");
        }
        return new Decomposable(graph, null, logs);

        bool Accumulate(IReadOnlyList<TableAxis> axes, int exponent)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var map = TableModels.MarginMap(table, axes);
            var counts = table.Margin([.. axes]);
            var possible = new bool[counts.Length];
            foreach (var cell in spec.Sample.ActiveCells)
                possible[map[cell]] = true;
            for (var cell = 0; cell < size; cell++)
            {
                var index = map[cell];
                if (possible[index] && counts[index] == 0)
                    return false;
                joined[cell] &= possible[index];
                if (joined[cell])
                    logs[cell] += exponent * Math.Log(counts[index]);
                else
                    logs[cell] = 0;
            }

            return true;
        }
    }

    // Remove cliques in reverse order. For [AB][BC] compare C with its first possible level at each B.
    // The difference must be independent of A. Keeping just that first level leaves a function of AB,
    // since the reference level depends only on the separator B. The same argument applies at every step.
    private static bool OffsetFactors(ModelGraph graph, ReadOnlySpan<double> offsets, CancellationToken token)
    {
        var table = graph.Spec.Table;
        var cliques = graph.MaximalCliques;
        // In order of first appearance, the axes to remove next are always the last ones.
        var seen = new HashSet<TableAxis>();
        var order = new List<TableAxis>();
        var widths = new int[cliques.Count];
        for (var i = 0; i < cliques.Count; i++)
        {
            widths[i] = 1;
            foreach (var axis in cliques[i].Axes)
            {
                if (axis.LevelCount > 1 && seen.Add(axis))
                {
                    order.Add(axis);
                    widths[i] *= axis.LevelCount;
                }
            }
        }

        var profile = TableModels.MarginMap(table, order);
        var cells = graph.Spec.Sample.ActiveCells.ToArray();
        var length = cells.Length;
        // Every step that needs a baseline removes at least two levels per remaining profile.
        var baseline = new int[offsets.Length / 2];
        var minimum = new int[offsets.Length];
        var maximum = new int[offsets.Length];
        for (var i = cliques.Count - 1; i > 0; i--)
        {
            token.ThrowIfCancellationRequested();
            if (widths[i] == 1)
                continue;
            var level = TableModels.MarginMap(table, cliques[i].Axes);
            Array.Fill(baseline, -1);
            Array.Fill(minimum, -1);
            // The join check guarantees the same set of new levels for every profile sharing a separator.
            // Choose by clique index because table order can put a previously removed axis first.
            foreach (var cell in cells.AsSpan(0, length))
            {
                profile[cell] /= widths[i];
                ref var first = ref baseline[profile[cell]];
                if (first < 0 || level[cell] < level[first])
                    first = cell;
            }

            var kept = 0;
            foreach (var cell in cells.AsSpan(0, length))
            {
                var first = baseline[profile[cell]];
                if (cell == first)
                {
                    cells[kept++] = cell;
                    continue;
                }

                // Keep the cells at both extremes. A middle profile can be within tolerance of
                // each extreme even when the two extremes disagree with one another.
                ref var low = ref minimum[level[cell]];
                ref var high = ref maximum[level[cell]];
                if (low < 0)
                {
                    low = high = cell;
                    continue;
                }

                var fromLow = Contrast(cell, low, offsets);
                var fromHigh = high == low ? fromLow : Contrast(cell, high, offsets);
                if (fromLow > 1e-10 || fromHigh < -1e-10)
                    return false;
                if (fromLow < 0)
                    low = cell;
                if (fromHigh > 0)
                    high = cell;
            }

            length = kept;
        }

        return true;

        // Cancel the row effects before rounding, even if a difference alone would overflow.
        double Contrast(int left, int right, ReadOnlySpan<double> values)
        {
            var contrast = new ExactDouble.FiniteSum();
            contrast.Add(values[left]);
            contrast.Add(-values[baseline[profile[left]]]);
            contrast.Add(-values[right]);
            contrast.Add(values[baseline[profile[right]]]);
            return contrast.Scale(1, 1);
        }
    }
}
