// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>A reason the front-door rule did not give a formula.</summary>
public sealed class FrontDoorDiagnostic
{
    private readonly Dag _graph;

    internal FrontDoorDiagnostic(Dag graph, FrontDoorCode code, string message,
        IReadOnlyList<DagVariable> variables, IReadOnlyList<DagVariable>? path = null)
    {
        _graph = graph;
        Code = code;
        Message = message;
        Variables = variables;
        Path = path ?? [];
    }

    /// <summary>Gets the stable kind of finding.</summary>
    public FrontDoorCode Code { get; }

    /// <summary>Gets the explanation of the finding.</summary>
    public string Message { get; }

    /// <summary>Gets the implicated member or endpoints, in a read-only list.</summary>
    public IReadOnlyList<DagVariable> Variables { get; }

    /// <summary>Gets one read-only path in traversal order for a failed condition, otherwise an empty list.</summary>
    public IReadOnlyList<DagVariable> Path { get; }

    /// <summary>Gets the arrows in path order. Each pair points from parent to child, even on a backward step.</summary>
    public IReadOnlyList<(DagVariable From, DagVariable To)> Arrows =>
        [.. Path.Zip(Path.Skip(1), (a, b) => IsForward(a, b) ? (a, b) : (b, a))];

    internal bool IsForward(DagVariable from, DagVariable to) => _graph.Parents(to).Contains(from);
}
