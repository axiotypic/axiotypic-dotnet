// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>A reason for an adjustment decision, with the variables and path that explain it.</summary>
public sealed class AdjustmentDiagnostic
{
    private readonly Dag _graph;
    private readonly Func<IReadOnlyList<DagVariable>>? _path;

    // Built on the first read. Threads that race build equal lists, and any of them will do.
    private IReadOnlyList<DagVariable>? _foundPath;
    private IReadOnlyList<DagArrow>? _arrows;

    internal AdjustmentDiagnostic(Dag graph, AdjustmentCode code, IReadOnlyList<DagVariable> variables, string message,
        OpenTrail? trail = null, Func<IReadOnlyList<DagVariable>>? path = null)
    {
        _graph = graph;
        Code = code;
        Variables = variables;
        Message = message;
        Trail = trail;
        _path = path;
    }

    /// <summary>Gets the stable kind of finding.</summary>
    public AdjustmentCode Code { get; }

    /// <summary>Gets whether this finding leaves a passing check in place.</summary>
    public bool IsAdvisory => Code is AdjustmentCode.NoCausalPath or AdjustmentCode.TreatmentDescendant;

    /// <summary>
    /// Gets the read-only list of implicated variables. For an open back door, it lists eligible observed variables
    /// that would block this path. For an opened collider, it lists all inputs that are colliders on the reported
    /// trail or descendants of those colliders, in declaration order.
    /// </summary>
    public IReadOnlyList<DagVariable> Variables { get; }

    /// <summary>Gets the explanation and suggested action.</summary>
    public string Message { get; }

    /// <summary>Gets the open trail and its collider opening routes, or null for a finding about a variable.</summary>
    public OpenTrail? Trail { get; }

    /// <summary>
    /// Gets the read-only trail in traversal order, a directed path for a forbidden input, or an empty list.
    /// </summary>
    /// <remarks>
    /// The first read of a directed path takes linear time in its length, and the diagnostic then keeps the path. Later
    /// reads allocate nothing. Writing a report as text does not make its diagnostics keep their paths.
    /// </remarks>
    public IReadOnlyList<DagVariable> Path => _foundPath ??= FindPath();

    /// <summary>Gets the arrows in path order. Each arrow points from parent to child, even on a backward step.</summary>
    /// <remarks>
    /// The first read makes an object for each arrow, and the diagnostic then keeps the read-only list. Later reads
    /// allocate nothing. In a report with many long paths, the lists can take much more memory than the graph.
    /// </remarks>
    public IReadOnlyList<DagArrow> Arrows => _arrows ??= DagArrow.Along(Path, IsForward);

    /// <summary>The path for a writer that reads it once. A report can have many long paths, so this keeps none of them.</summary>
    internal IReadOnlyList<DagVariable> FindPath() => _foundPath ?? Trail?.Variables ?? _path?.Invoke() ?? [];

    // A forbidden input has a directed path. Only an open trail can go against an arrow.
    internal bool IsForward(DagVariable from, DagVariable to) => Trail is null || _graph.Parents(to).Contains(from);
}
