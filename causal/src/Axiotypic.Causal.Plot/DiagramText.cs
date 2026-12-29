// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Axiotypic.Causal.Modeling;

namespace Axiotypic.Causal.Plot;

internal static class DiagramText
{
    internal static string Decision(AdjustmentCheck check)
    {
        var text = new StringBuilder(check.Rule).Append(check.Report.Passed ? " passed\n" : " failed\n");
        foreach (var finding in check.Report.Diagnostics)
        {
            text.Append(finding.IsAdvisory ? "Advisory " : "Failure ").Append(finding.Code);
            AppendVariables(text, finding.Variables);
        }

        return text.ToString();
    }

    internal static string Decision(ModelCheck check)
    {
        var text = new StringBuilder(check.Question is null ? "Mechanism check " : "Outcome model check ")
            .Append(check.Result).Append('\n');
        foreach (var finding in check.Diagnostics)
        {
            text.Append(finding.Severity).Append(' ').Append(finding.Code);
            if (finding.SourceName is { } name)
            {
                text.Append(" (").Append(Escape(name)).Append(')');
            }

            AppendVariables(text, finding.Variables);
        }

        return text.ToString();
    }

    private static void AppendVariables(StringBuilder text, IReadOnlyList<DagVariable> variables)
    {
        foreach (var variable in variables)
        {
            text.Append(' ').Append(Escape(variable.Id));
        }

        text.Append('\n');
    }

    internal static string Describe(Dag graph, ImmutableArray<DiagramNode> nodes, ImmutableArray<DiagramArrow> arrows,
        ImmutableArray<DiagramArrow> hidden, DiagramView view)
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

            text.Append(node.Variable.IsLatent ? " [latent]" : " [observed]");
            if (node.IsTreatment)
            {
                text.Append(" [treatment]");
            }

            if (node.IsOutcome)
            {
                text.Append(" [outcome]");
            }

            if (node.IsAdjusted)
            {
                text.Append(" [adjusted]");
            }

            text.Append('\n');
        }

        text.Append("Arrows\n");
        AppendArrows(arrows);
        if (view.Caption is not null)
        {
            text.Append(view.Caption).Append("\nHidden arrows\n");
            AppendArrows(hidden);
        }

        text.Append(view.Decision);
        var path = view.Path;
        if (path.Count > 0)
        {
            if (view.PathCode is { } code)
            {
                text.Append("Highlighted path (").Append(code).Append(")\n");
            }
            else
            {
                text.Append("Highlighted trail\n");
            }

            text.Append(ids[path[0]]);
            for (int i = 1; i < path.Count; i++)
            {
                var previous = path[i - 1];
                var next = path[i];
                bool forward = graph.Children(previous).Contains(next);
                text.Append(forward ? " -> " : " <- ").Append(ids[next]);
            }

            text.Append('\n');
        }

        return text.ToString();

        void AppendArrows(ImmutableArray<DiagramArrow> routes)
        {
            foreach (var arrow in routes)
            {
                text.Append(ids[arrow.From]).Append(" -> ").Append(ids[arrow.To]).Append('\n');
            }
        }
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
                or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069') or '\uFFFE' or '\uFFFF'))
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
