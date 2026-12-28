#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Plot/Axiotypic.Causal.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;
using Axiotypic.Causal.Plot;
using Axiotypic.Content;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/causal");
using var page = new ConsoleContentWriter(Console.Out);

// An unmeasured interest in the subject can affect both study time and the exam result.
var builder = new DagBuilder();
var interest = builder.Latent("interest");
var study = builder.Observed("study");
var result = builder.Observed("result");
var graph = builder.Arrow(interest, study).Arrow(interest, result).Build();
var layout = DagLayout.Layered(graph).Pin(interest, x: 160, y: 40);
var diagram = CausalPlot.Diagram(graph).WithLayout(layout).WithLabel(study, "Study time");
if (!graph.IsDSeparated(study, result, [], out var trail))
{
    diagram = diagram.Highlight(trail);
}

Save("interest.svg", "A common cause of study time and exam results", diagram);

// Prior attainment is a measured common cause. Compare the two ways to block the path through it.
var exam = new DagBuilder();
var prior = exam.Observed("prior");
var tutoring = exam.Observed("tutoring");
var passed = exam.Observed("passed");
var dag = exam.Arrow(prior, tutoring).Arrow(prior, passed).Arrow(tutoring, passed).Build();
var question = dag.TotalEffect(tutoring, passed);
var original = CausalPlot.Diagram(dag);
var open = question.CheckAdjustment();
var adjusted = original.Highlight(question.CheckAdjustment(prior));
Save("unadjusted.svg", "Tutoring without adjustment", original.Highlight(open));
page.Write(open.Report);
Save("adjustment.svg", "Adjust for prior attainment", adjusted.AdjustmentView());
Save("intervention.svg", "Give everyone tutoring", adjusted.Intervene(tutoring, value: 1));

void Save(string name, string title, DagDiagram picture)
{
    var view = picture.Layout(new SizeD(320, 180), new TextStyle(DejaVuSans.Regular, 14));
    using var file = File.Create(Path.Combine(directory.FullName, name));
    SvgWriter.Write(view.Picture, file, new SvgOptions { Title = title, Description = view.Summary });

    page.WriteHeading(1, title);
    page.WriteLine(name);
    page.WriteLine();
    page.WriteLine(view.Summary);
}
