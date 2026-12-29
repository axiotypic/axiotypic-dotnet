// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Plot;

namespace Axiotypic.Statistics.Bayesian.Plot;

public static partial class BayesPlots
{
    /// <summary>Plots a single quantity against retained draw number, with a separate panel for each chain.</summary>
    /// <param name="trace">
    /// A table from <see cref="ParameterDraws.Trace"/> on the original fit. Select a scalar from the fit or its
    /// expected responses. Simulated observations include extra noise and cannot be traced.
    /// </param>
    /// <returns>
    /// Vertically stacked panels with shared scales. Each marked divergence appears at the value retained for that
    /// transition.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Chain and draw indices start at zero. Initialization and warmup are excluded. A chain with only one retained
    /// draw appears as a point. Look for long periods with little movement, a steady drift or chains that stay in
    /// different ranges.
    /// </para>
    /// <para>
    /// A divergence indicates numerical trouble during a sampling step. The point shows the retained state, which may
    /// differ from the point where the trouble occurred. The plot marks divergences even when energy or termination
    /// information is missing. The description also reports the broader sampling check, including unavailable
    /// diagnostics.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="trace"/> is null.</exception>
    public static Figure Trace(SamplingTrace trace)
    {
        ArgumentNullException.ThrowIfNull(trace);
        var panels = new Panel[trace.Source.Chains];
        var draws = new int[trace.Source.Draws];
        var values = new double[draws.Length];
        var divergences = new List<int>();
        var description = new StringBuilder();
        description.Append(CultureInfo.InvariantCulture,
            $"Each panel shows {trace.Quantity.Name} for {Count(draws.Length, "retained draw")}. Chain and draw indices start at zero. ");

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
            description.Append(CultureInfo.InvariantCulture, $" The checks raised {Count(warnings, "warning")}.");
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
