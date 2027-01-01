// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using Axiotypic.Causal;
using Axiotypic.Causal.Bayesian;
using Axiotypic.Causal.Plot;
using Axiotypic.Causal.Regression;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Statistics.Bayesian;

// The Effects sample. Both estimators use the same comparison, and the figure keeps a row for each.
var comparison = TutoringStudy.Compare();
var fit = comparison.FitLogistic();
var draws = comparison.SampleLogistic(new Normal(0, 2), new NutsOptions(8128));
var posterior = draws.Posterior ?? throw new InvalidOperationException("The comparison must have draws.");
Check(posterior.CheckSampling().Passed, posterior.CheckSampling().ToString());
var effects = CausalPlot.Effects(fit.Summary, draws.Summary);
Check(effects.Rows.SequenceEqual(fit.Summary.Concat(draws.Summary)), "The figure must keep the rows of each estimate.");

// The frequentist values are exact. The Bayesian values come from draws, so compare them with the rows.
var bounds = effects.Figure.Prepare().GetTable("intervals");
Check(bounds.Values<double>("lower").SequenceEqual([fit.Summary[2].Lower!.Value, draws.Summary[2].Lower!.Value]), "Lower bounds.");
Check(bounds.Values<double>("upper").SequenceEqual([fit.Summary[2].Upper!.Value, draws.Summary[2].Upper!.Value]), "Upper bounds.");
Contains(effects.Summary, "Frequentist probabilities are 0.45 under tutoring = 0 and 0.6 under tutoring = 1.");
Contains(effects.Summary, "The probability difference is 0.15. Confidence interval from 0.00588932 to 0.294111.");
Contains(effects.Summary, "Bayesian probabilities are ");
Contains(effects.Summary, "Credible interval from ");
Contains(effects.Summary, "All 200 training rows, equally weighted");

// Put the graph that justifies the adjustment beside the estimates.
var report = comparison.Plan.Report;
var style = Figure.DefaultTextStyle(14);
var diagram = CausalPlot.Diagram(report.Graph).Highlight(report).Layout(new SizeD(340, 400), style);
Contains(diagram.Summary, "prior [observed] [adjusted]");
Contains(diagram.Summary, "prior -> tutoring\nprior -> passed\ntutoring -> passed");
Contains(diagram.Summary, "Outcome model check Pass");
Console.WriteLine(diagram.Summary);

using var stream = new MemoryStream();
effects.Figure.Layout(new SizeD(840, 400), style, CultureInfo.InvariantCulture).WriteSvg(stream);
Description(stream);
stream.SetLength(0);
effects.WriteSvg(stream, diagram, new SizeD(840, 400), style);
Contains(Description(stream), "prior -> tutoring");

string Description(MemoryStream image)
{
    image.Position = 0;
    var root = XDocument.Load(image).Root!;
    var description = root.Element(root.Name.Namespace + "desc")!.Value;
    Contains(description, effects.Summary);
    Check(root.Descendants(root.Name.Namespace + "path").Any(), "The image must draw something.");
    Console.WriteLine(root.Element(root.Name.Namespace + "title")!.Value);
    return description;
}

static void Contains(string text, string expected) => Check(text.Contains(expected, StringComparison.Ordinal), $"'{expected}' in '{text}'");

static void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
