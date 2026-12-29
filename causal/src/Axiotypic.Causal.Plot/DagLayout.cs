// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>Immutable placement constraints for a graph. Coordinates are node centers in page units, with y down.</summary>
public sealed class DagLayout
{
    private DagLayout(Dag graph, DiagramDirection direction, ImmutableDictionary<DagVariable, PointD> pins)
    {
        Graph = graph;
        Direction = direction;
        Pins = pins;
    }

    internal Dag Graph { get; }
    internal DiagramDirection Direction { get; }
    internal ImmutableDictionary<DagVariable, PointD> Pins { get; }

    /// <summary>Starts a layout with every cause above its effects and few crossings between arrows.</summary>
    /// <remarks>
    /// Unpinned variables can appear in any order within a layer. The layout prefers declaration order where this adds no
    /// crossing. The same graph and options always give the same diagram, but another version of the library can place the
    /// variables differently. Use <see cref="WithPositions"/> to keep them in place.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="graph"/> is null.</exception>
    public static DagLayout Layered(Dag graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return new(graph, DiagramDirection.TopToBottom, ImmutableDictionary<DagVariable, PointD>.Empty);
    }

    /// <summary>Returns a layout that runs in another direction. The default is <see cref="DiagramDirection.TopToBottom"/>.</summary>
    /// <remarks>Pins stay in place. Their coordinates are page units from the top left in both directions.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The direction is undefined.</exception>
    public DagLayout WithDirection(DiagramDirection direction)
    {
        if (!Enum.IsDefined(direction))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "Choose a defined direction.");
        }

        return new(Graph, direction, Pins);
    }

    /// <summary>Returns a layout that fixes or replaces the center of one variable.</summary>
    /// <exception cref="ArgumentException">The variable does not belong to this graph.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not finite.</exception>
    public DagLayout Pin(DagVariable variable, double x, double y)
    {
        Graph.Parents(variable);
        return new(Graph, Direction, Pins.SetItem(variable, new PointD(x, y)));
    }

    /// <summary>Copies saved centers by ordinal variable ID. Other pins stay in place.</summary>
    /// <remarks>Use <see cref="DiagramLayout.Positions"/> to keep the same centers across diagrams.</remarks>
    /// <exception cref="ArgumentException">A key is not an ID in this graph.</exception>
    public DagLayout WithPositions(IReadOnlyDictionary<string, PointD> positions)
    {
        ArgumentNullException.ThrowIfNull(positions);
        var variables = Graph.Variables.ToDictionary(variable => variable.Id, StringComparer.Ordinal);
        var pins = Pins.ToBuilder();
        foreach (var (id, center) in positions)
        {
            if (!variables.TryGetValue(id, out var variable))
            {
                throw new ArgumentException("A saved position has no matching variable ID.", nameof(positions));
            }

            pins[variable] = center;
        }

        return new(Graph, Direction, pins.ToImmutable());
    }
}
