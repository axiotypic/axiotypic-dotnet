// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Axiotypic.Causal.Plot;

internal static class DiagramText
{
    internal static string Describe(Dag graph, ImmutableArray<DiagramNode> nodes, ImmutableArray<DiagramArrow> arrows, OpenTrail? trail)
    {
        // Each ID can occur in many arrows. Escape it just once.
        var ids = nodes.ToDictionary(node => node.Variable, node => Escape(node.Variable.Id));
        var text = new StringBuilder("Variables\n");
        foreach (var node in nodes)
        {
            text.Append(ids[node.Variable]);
            if (node.Label != node.Variable.Id)
            {
                text.Append(" (").Append(Escape(node.Label)).Append(')');
            }

            text.Append(node.Variable.IsLatent ? " [latent]\n" : " [observed]\n");
        }

        text.Append("Arrows\n");
        foreach (var arrow in arrows)
        {
            text.Append(ids[arrow.From]).Append(" -> ").Append(ids[arrow.To]).Append('\n');
        }

        if (trail is not null)
        {
            text.Append("Highlighted trail\n").Append(ids[trail.Variables[0]]);
            for (int i = 1; i < trail.Variables.Count; i++)
            {
                var previous = trail.Variables[i - 1];
                var next = trail.Variables[i];
                bool forward = graph.Children(previous).Contains(next);
                text.Append(forward ? " -> " : " <- ").Append(ids[next]);
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    // A summary or error can go to a terminal. An ID may contain controls even when its label is a single line.
    internal static string Escape(string value)
    {
        StringBuilder? escaped = null;
        int start = 0;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsSurrogate(c))
            {
                if (char.IsSurrogatePair(value, i))
                {
                    i++;
                    continue;
                }
            }
            else if (!char.IsControl(c) && c is not ('\\' or '\u2028' or '\u2029' or '\u061C' or '\u200E' or '\u200F'
                or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069')))
            {
                continue;
            }

            escaped ??= new StringBuilder(value.Length);
            escaped.Append(value, start, i - start);
            if (c == '\\')
            {
                escaped.Append(@"\\");
            }
            else
            {
                escaped.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}");
            }

            start = i + 1;
        }

        return escaped?.Append(value, start, value.Length - start).ToString() ?? value;
    }
}
