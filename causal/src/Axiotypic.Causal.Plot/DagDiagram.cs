// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Typography;

namespace Axiotypic.Causal.Plot;

/// <summary>An immutable diagram specification. Labels and positions belong to the diagram, leaving the graph unchanged.</summary>
public sealed class DagDiagram
{
    private readonly DagLayout _layout;
    private readonly ImmutableDictionary<Variable, string> _labels;
    private readonly OpenTrail? _trail;

    internal DagDiagram(DagLayout layout) : this(layout, ImmutableDictionary<Variable, string>.Empty, null)
    {
    }

    private DagDiagram(DagLayout layout, ImmutableDictionary<Variable, string> labels, OpenTrail? trail)
    {
        _layout = layout;
        _labels = labels;
        _trail = trail;
    }

    /// <summary>Returns a diagram with new placement constraints for the same graph.</summary>
    /// <exception cref="ArgumentException">The layout belongs to a different graph snapshot.</exception>
    public DagDiagram WithLayout(DagLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.Graph != _layout.Graph)
        {
            throw new ArgumentException("The layout belongs to another graph.", nameof(layout));
        }

        return new(layout, _labels, _trail);
    }

    /// <summary>Returns a diagram with a new label. <see cref="Layout"/> checks that it can be set on one line.</summary>
    /// <exception cref="ArgumentException">The variable is foreign or the label is blank.</exception>
    public DagDiagram WithLabel(Variable variable, string label)
    {
        _layout.Graph.Parents(variable);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return new(_layout, _labels.SetItem(variable, label), _trail);
    }

    /// <summary>Emphasizes one open trail with thicker arrows. Each arrow still points from cause to effect.</summary>
    /// <exception cref="ArgumentException">A variable or edge of the trail is absent from this graph.</exception>
    public DagDiagram Highlight(OpenTrail trail)
    {
        ArgumentNullException.ThrowIfNull(trail);
        var path = trail.Variables;
        // Each successful edge check establishes membership for the next step.
        if (!_layout.Graph.Variables.Contains(path[0]))
        {
            throw new ArgumentException("The trail starts outside this graph.", nameof(trail));
        }

        for (int i = 1; i < path.Count; i++)
        {
            var previous = path[i - 1];
            var next = path[i];
            if (!_layout.Graph.Children(previous).Contains(next) && !_layout.Graph.Parents(previous).Contains(next))
            {
                throw new ArgumentException("The trail uses an edge outside this graph.", nameof(trail));
            }
        }

        return new(_layout, _labels, trail);
    }

    /// <summary>Measures the labels in the supplied style and returns the picture, geometry and text summary.</summary>
    /// <exception cref="ArgumentNullException">The text style is null.</exception>
    /// <exception cref="TypographyException">A label cannot be set on one line in this style.</exception>
    /// <exception cref="InvalidOperationException">Nodes overlap, pins conflict with the layers or the page is too small.</exception>
    public DiagramLayout Layout(SizeD size, TextStyle textStyle)
    {
        ArgumentNullException.ThrowIfNull(textStyle);
        return LayeredLayout.Draw(_layout, _labels, _trail, size, textStyle);
    }
}
