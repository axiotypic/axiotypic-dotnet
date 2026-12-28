// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Plot;

namespace Axiotypic.Bayesian.Plot;

public static partial class BayesPlots
{
    /// <summary>Draws a reported quantity or expected response by retained draw, with one panel per chain.</summary>
    /// <param name="trace">The public table from <see cref="ParameterDraws.Trace"/> on the original fit.</param>
    /// <remarks>
    /// Both axes use the same scale across chains. Indices start at zero and exclude initialization and warm-up.
    /// A point marks a divergent transition even when its energy or termination reason is unavailable.
    /// The description reports the sampling check separately from these individual transitions.
    /// </remarks>
    public static Figure Trace(SamplingTrace trace)
    {
        ArgumentNullException.ThrowIfNull(trace);
        var panels = new Panel[trace.Source.Chains];
        var draws = new int[trace.Source.Draws];
        var values = new double[draws.Length];
        var divergences = new List<int>();
        var description = new StringBuilder();
        var unit = draws.Length == 1 ? "draw" : "draws";
        description.Append(CultureInfo.InvariantCulture,
            $"Each panel shows {trace.Quantity.Name} for {draws.Length} retained {unit}. Chain and draw indices start at zero. ");

        for (var chain = 0; chain < panels.Length; chain++)
        {
            divergences.Clear();
            for (var draw = 0; draw < draws.Length; draw++)
            {
                var row = trace[chain, draw];
                draws[draw] = row.Draw;
                values[draw] = row.Value;
                if (row.Diverged)
                {
                    divergences.Add(row.Draw);
                }
            }

            var x = Column.Copy(draws);
            var y = Column.Copy(values);
            var path = draws.Length == 1 ? Mark.Points(x, y) : Mark.Line(x, y);
            var panel = Panel.Create(path.WithKey("trace").WithTitle(trace.Quantity.Name).WithColor(Teal));
            if (divergences.Count > 0)
            {
                var markers = Mark.Points(Column.Copy(divergences.ToArray()),
                    Column.Copy(divergences.Select(draw => values[draw]).ToArray()));
                panel = panel.Add(markers.WithKey("divergences").WithTitle("Divergence").WithColor(Accent));
            }

            panels[chain] = panel.WithX(Axis.Linear().WithTitle("Retained draw"))
                .WithY(Axis.Linear().WithTitle(FormattableString.Invariant($"Chain {chain}")));
            description.Append(CultureInfo.InvariantCulture, $"Chain {chain} ");
            if (divergences.Count == 1)
            {
                var draw = divergences[0];
                description.Append(CultureInfo.InvariantCulture,
                    $"diverged at draw {draw}, where {trace.Quantity.Name} was {values[draw]:R}. ");
            }
            else
            {
                description.Append(CultureInfo.InvariantCulture, $"had {divergences.Count} divergences. ");
            }
        }

        description.Append(trace.Check.Passed ? "Sampling checks passed." : "Sampling checks did not pass.");
        var warnings = trace.Check.Findings.Count;
        if (warnings > 0)
        {
            var noun = warnings == 1 ? "warning" : "warnings";
            description.Append(CultureInfo.InvariantCulture, $" The checks raised {warnings} {noun}.");
        }

        foreach (var missing in trace.Check.Unavailable)
        {
            description.Append(' ').Append(missing);
        }

        return Figure.Grid(panels.Length, 1, panels)
            .WithSharedX().WithSharedY().WithSharedLegend()
            .WithTitle(trace.Quantity.Source is Predictions ? "Expected response by chain" : "Quantity by chain")
            .WithDescription(description.ToString());
    }
}
