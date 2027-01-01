// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Causal;

/// <summary>An arrow of a graph, from a cause to a direct effect.</summary>
/// <remarks>
/// Two arrows are equal if they join the same handles in the same direction. Graphs that share these handles can
/// therefore have equal arrows. To ask whether a graph has an arrow, look for the effect in <see cref="Dag.Children"/>
/// of the cause.
/// </remarks>
public sealed record DagArrow
{
    internal DagArrow(DagVariable from, DagVariable to)
    {
        From = from;
        To = to;
    }

    /// <summary>Gets the cause, where the arrow starts.</summary>
    public DagVariable From { get; }

    /// <summary>Gets the direct effect, where the arrow points.</summary>
    public DagVariable To { get; }

    /// <summary>Splits the arrow into its cause and its direct effect.</summary>
    public void Deconstruct(out DagVariable from, out DagVariable to)
    {
        from = From;
        to = To;
    }

    /// <summary>Returns text such as <c>prior -> tutoring</c>, as <see cref="Dag.ToString"/> shows the arrow.</summary>
    /// <remarks>A latent variable says so, and each control character in an ID shows as an escape.</remarks>
    public override string ToString() => $"{GraphText.Shown(From)} -> {GraphText.Shown(To)}";

    /// <summary>The arrows between neighbors on a path, in path order. Each points from parent to child.</summary>
    internal static IReadOnlyList<DagArrow> Along(IReadOnlyList<DagVariable> path, Func<DagVariable, DagVariable, bool> isForward)
    {
        if (path.Count < 2)
        {
            return [];
        }

        var arrows = new DagArrow[path.Count - 1];
        for (var i = 0; i < arrows.Length; i++)
        {
            var (a, b) = (path[i], path[i + 1]);
            arrows[i] = isForward(a, b) ? new(a, b) : new(b, a);
        }

        // Array.AsReadOnly would give a caller the array itself, through ICollection.SyncRoot.
        return ImmutableCollectionsMarshal.AsImmutableArray(arrows);
    }
}
