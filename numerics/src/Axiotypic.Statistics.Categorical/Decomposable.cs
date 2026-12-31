// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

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
    /// <remarks>The active support must equal the join of its clique projections. A varying log offset must belong to the
    /// model column space to relative tolerance 10⁻¹⁰ after removing a common shift. The offset check uses a dense
    /// design subject to the workspace limit.</remarks>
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
        if (spec.Offset is { } offset && offset.Values.ContainsAnyExcept(offset.Values[0]))
        {
            var bytes = TableWorkspace.Estimate(spec);
            if (bytes is null || bytes > maxWorkspaceBytes)
                return Reject($"The offset check exceeds the workspace limit of {maxWorkspaceBytes} bytes.");
            var basis = new TableBasis(spec.Compile(), DesignRank.DefaultTolerance, cancellationToken);
            var vector = basis.Design.Offsets.ToArray();
            // The intercept absorbs any common shift. It must not inflate the tolerance.
            TensorPrimitives.Subtract<double>(vector, vector[0], vector);
            var scale = TensorPrimitives.Norm<double>(vector);
            if (!double.IsFinite(scale) || !(ColumnSpace.PartOutside(ColumnSpace.Orthonormal(basis.Matrix), vector)
                <= ColumnSpace.LargestPartOutside * scale))
                return Reject("The log offset does not factor over the cliques.");
        }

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
}
