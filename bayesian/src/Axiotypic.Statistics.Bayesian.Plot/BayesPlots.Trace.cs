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
    /// different ranges. Because the panels use the same vertical scale, you can compare the typical value and
    /// spread across chains directly. Similar-looking traces alone cannot establish convergence.
    /// </para>
    /// <para>
    /// A divergence indicates numerical trouble during a sampling step. The point shows the retained state, which may
    /// differ from the point where the trouble occurred. The plot marks divergences even when energy or termination
    /// information is missing. The description also reports the broader sampling check, including unavailable
    /// diagnostics. Inspect <see cref="SamplingTrace.Check"/> for the findings behind that description.
    /// </para>
    /// <para>
    /// Each chain needs room for its own axis labels. If the panels do not fit the default 640 by 480 page,
    /// use <c>Layout</c> to increase the page height before writing the SVG.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="trace"/> is null.</exception>
    /// <example>
    /// Trace the expected number of successes in ten trials. At each draw of the success probability p, the expected
    /// count is 10p. It can be fractional. A simulated count would add trial-to-trial variation to the trace.
    /// Give the four panels a taller page and write it to <c>hits.svg</c>, replacing any existing file.
    /// <code language="csharp">
    /// using System.IO;
    /// using Axiotypic.Drawing;
    /// using Axiotypic.Plot;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Bayesian.Plot;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// var model = new Model();
    /// var p = model.Parameter("p", new Beta(2, 2));
    /// model.Observe("hits", new Binomial(p), Response.Binomial([7], 10));
    /// var fit = model.Sample(new NutsOptions(42));
    /// var expected = model.PredictExpectedResponse(fit).Quantities[0];
    /// var trace = fit.Trace(expected);
    /// var figure = BayesPlots.Trace(trace);
    /// var layout = figure.Layout(new SizeD(800, 720), Figure.CreateDefaultTextStyle());
    /// using var file = File.Create("hits.svg");
    /// layout.WriteSvg(file);
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open System.IO
    /// open Axiotypic.Drawing
    /// open Axiotypic.Plot
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.Plot
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let model = Model()
    /// let p = model.Parameter("p", Beta(2., 2.))
    /// model.Observe("hits", Binomial(p), Response.Binomial(ReadOnlySpan [| 7 |], 10))
    /// let fit = model.Sample(NutsOptions(42UL))
    /// let expected = model.PredictExpectedResponse(fit).Quantities[0]
    /// let trace = fit.Trace(expected)
    /// let figure = BayesPlots.Trace(trace)
    /// let layout = figure.Layout(SizeD(800., 720.), Figure.CreateDefaultTextStyle())
    ///
    /// let save () =
    ///     use file = File.Create "hits.svg"
    ///     layout.WriteSvg(file)
    ///
    /// save ()
    /// </code>
    /// </example>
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
            var path = draws.Length == 1
                ? Mark.Points(x, y).WithMarker(MarkerShape.Disc)
                : Mark.Line(x, y).WithDashes(LineDashes.Solid);
            var panel = Panel.Create(path.WithKey("trace").WithTitle(trace.Quantity.Name).WithColor(Teal));
            if (divergences.Count > 0)
            {
                var markers = Mark.Points(Column.Copy(divergences.ToArray()),
                    Column.Copy(divergences.Select(draw => values[draw]).ToArray()));
                panel = panel.Add(markers.WithKey("divergences").WithTitle("Divergence").WithColor(Accent).WithMarker(MarkerShape.Square));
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
