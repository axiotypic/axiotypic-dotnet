// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>A reason for an adjustment decision, with the variables and path that explain it.</summary>
public sealed class AdjustmentDiagnostic
{
    private readonly Dag _graph;
    private readonly Func<IReadOnlyList<DagVariable>>? _path;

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
    /// Gets the trail in traversal order, a directed path for a forbidden input, or an empty list.
    /// Directed paths are built on demand.
    /// </summary>
    public IReadOnlyList<DagVariable> Path => Trail?.Variables ?? _path?.Invoke() ?? [];

    /// <summary>Gets the arrows in path order. Each pair points from parent to child, even on a backward step.</summary>
    public IReadOnlyList<(DagVariable From, DagVariable To)> Arrows
    {
        get
        {
            var path = Path;
            List<(DagVariable, DagVariable)> arrows = [];
            for (var i = 1; i < path.Count; i++)
            {
                var a = path[i - 1];
                var b = path[i];
                arrows.Add(IsForward(a, b) ? (a, b) : (b, a));
            }

            return [.. arrows];
        }
    }

    // A forbidden input has a directed path. Only an open trail can go against an arrow.
    internal bool IsForward(DagVariable from, DagVariable to) => Trail is null || _graph.Parents(to).Contains(from);
}
