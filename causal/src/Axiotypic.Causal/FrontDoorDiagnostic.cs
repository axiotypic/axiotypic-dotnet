// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>A reason the front-door rule did not give a formula.</summary>
public sealed class FrontDoorDiagnostic
{
    private readonly Dag _graph;

    // Built on the first read. Threads that race build equal lists, and any of them will do.
    private IReadOnlyList<DagArrow>? _arrows;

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

    /// <summary>Gets the arrows in path order. Each arrow points from parent to child, even on a backward step.</summary>
    /// <remarks>
    /// The first read makes an object for each arrow, and the diagnostic then keeps the read-only list. Later reads
    /// allocate nothing.
    /// </remarks>
    public IReadOnlyList<DagArrow> Arrows => _arrows ??= DagArrow.Along(Path, IsForward);

    internal bool IsForward(DagVariable from, DagVariable to) => _graph.Parents(to).Contains(from);
}
