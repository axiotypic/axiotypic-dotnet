// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>A reason for an adjustment decision, with the variables and path that explain it.</summary>
public sealed class AdjustmentDiagnostic
{
    private readonly Dag _graph;
    private readonly Func<IReadOnlyList<Variable>>? _path;

    internal AdjustmentDiagnostic(Dag graph, AdjustmentCode code, IReadOnlyList<Variable> variables, string message,
        OpenTrail? trail = null, Func<IReadOnlyList<Variable>>? path = null)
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
    /// Gets the read-only list of implicated inputs or endpoints. For an open back door these are observed
    /// intermediate variables that block this particular path. For a collider they are the inputs that open it.
    /// </summary>
    public IReadOnlyList<Variable> Variables { get; }

    /// <summary>Gets the explanation and suggested action.</summary>
    public string Message { get; }

    /// <summary>Gets the open trail and its collider opening routes, or null for a finding about a variable.</summary>
    public OpenTrail? Trail { get; }

    /// <summary>
    /// Gets the trail in traversal order, a directed path for a forbidden input, or an empty list.
    /// Directed paths are built on demand.
    /// </summary>
    public IReadOnlyList<Variable> Path => Trail?.Variables ?? _path?.Invoke() ?? [];

    /// <summary>Gets the arrows in path order. Each pair points from parent to child, even on a backward step.</summary>
    public IReadOnlyList<(Variable From, Variable To)> Arrows
    {
        get
        {
            var path = Path;
            List<(Variable, Variable)> arrows = [];
            for (var i = 1; i < path.Count; i++)
            {
                var a = path[i - 1];
                var b = path[i];
                arrows.Add(_graph.Parents(b).Contains(a) ? (a, b) : (b, a));
            }

            return [.. arrows];
        }
    }
}
