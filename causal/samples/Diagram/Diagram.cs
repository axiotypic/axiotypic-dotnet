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
var interest = builder.AddLatentVariable("interest");
var study = builder.AddObservedVariable("study");
var result = builder.AddObservedVariable("result");
builder.AddArrow(interest, study);
builder.AddArrow(interest, result);
var graph = builder.Build();
var layout = DagLayout.Layered(graph).Pin(interest, x: 160, y: 40);
var diagram = CausalPlot.Diagram(graph).WithLayout(layout).WithLabel(study, "Study time");
if (!graph.IsDSeparated(study, result, [], out var trail))
{
    diagram = diagram.Highlight(trail);
}

var style = new TextStyle(DejaVuSans.Regular, 14);
var size = new SizeD(320, 180);
Save("interest.svg", "A common cause of study time and exam results", diagram.Layout(size, style));

// Prior attainment is a measured common cause. Compare the two ways to block the path through it.
var exam = new DagBuilder();
var prior = exam.AddObservedVariable("prior");
var tutoring = exam.AddObservedVariable("tutoring");
var passed = exam.AddObservedVariable("passed");
exam.AddArrow(prior, tutoring);
exam.AddArrow(prior, passed);
exam.AddArrow(tutoring, passed);
var dag = exam.Build();
var question = dag.TotalEffect(tutoring, passed);
var original = CausalPlot.Diagram(dag);
var open = question.CheckAdjustment();
var adjusted = original.Highlight(question.CheckAdjustment(prior));
Save("unadjusted.svg", "Tutoring without adjustment", original.Highlight(open).Layout(size, style));
page.Write(open.Report);
Save("adjustment.svg", "Adjust for prior attainment", adjusted.AdjustmentView().Layout(size, style));
Save("intervention.svg", "Give everyone tutoring", adjusted.Intervene(tutoring, value: 1).Layout(size, style));

// Longer labels need more room. Break them over several lines, draw the graph across the page and let it choose its size.
Save("across.svg", "Tutoring from left to right", original
    .WithLayout(DagLayout.Layered(dag).WithDirection(DiagramDirection.LeftToRight))
    .WithLabel(tutoring, "Weekly\ntutoring")
    .WithLabel(prior, "Prior attainment in mathematics")
    .WithMaximumLabelWidth(110)
    .Layout(style));

void Save(string name, string title, DiagramLayout view)
{
    using var file = File.Create(Path.Combine(directory.FullName, name));
    SvgWriter.Write(view.Picture, file, new SvgOptions { Title = title, Description = view.Summary });

    page.WriteHeading(1, title);
    page.WriteLine(name);
    page.WriteLine();
    page.WriteLine(view.Summary);
}
