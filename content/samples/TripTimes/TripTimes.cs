#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Content/Axiotypic.Content.csproj
#:project ../../../causal/src/Axiotypic.Causal/Axiotypic.Causal.csproj
#:project ../../../numerics/src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
#:project ../../../plot/src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Plot;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

var distance = Series.Create([1d, 2, 3, 4, 5, 6, 7, 8], name: "Kilometers");
var time = Series.Create([9d, 10, 12, 19, 22, 21, 25, 30], name: "Minutes");
DataFrame trips = [distance, time];
var fit = GeneralizedLinearModel.FitGaussian(Gaussian(time).On(Intercept + distance)).GetFitOrThrow();

// The trips are in distance order, so joining the fitted values draws the regression line.
var line = Mark.Line(Column.FromSeries(distance), Column.Copy(fit.FittedValues))
    .WithColor(new(180, 60, 0, 255));
var panel = Plots.Points(distance, time).Add(line)
    .WithX(Axis.Linear().WithTitle("Distance (km)"))
    .WithY(Axis.Linear().WithTitle("Time (minutes)"));
const string Description = "Trip times rise with distance, but the 6 km ride took less time than the 5 km ride.";
var figure = Figure.Single(panel).WithDescription(Description);

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/trip-times");
using var output = new StreamWriter(Path.Combine(directory.FullName, "_trip-times.md")) { NewLine = "\n" };
using var page = new MarkdownContentWriter(output, new ContentOptions { MaxDigits = 5 })
{
    Images = new ImageFolder(directory.FullName, ""),
};
page.Write(trips);
page.WriteBlock(new ImageBlock(Description, ImageSource.Svg(figure.WriteSvg)) { Title = "Time by distance" });
page.Write(fit);

var builder = new DagBuilder();
var route = builder.AddObservedVariable("Route");
var kilometers = builder.AddObservedVariable("Distance");
var minutes = builder.AddObservedVariable("Time");
builder.AddArrow(route, kilometers);
builder.AddArrow(route, minutes);
builder.AddArrow(kilometers, minutes);
var graph = builder.Build();

// Keep the graph's escaped labels and its fallback list. Only the opening fence differs in Quarto.
var formatters = ContentFormatters.Empty.With<Dag>((dag, options) =>
{
    var content = options.GetContent(dag);
    if (content.Blocks is not [RawBlock diagram])
    {
        return content;
    }

    var markup = diagram.Markup.Replace("```mermaid\n", "```{mermaid}\n", StringComparison.Ordinal);
    return RichContent.Create(new RawBlock(diagram.MediaType, markup, diagram.Otherwise));
});
var markdown = MarkdownContentWriter.Render(graph, new ContentOptions { Formatters = formatters });
File.WriteAllText(Path.Combine(directory.FullName, "_route.md"), markdown);
