#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
#:project ../../../numerics/src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

// At each of five doses, 20 subjects were tested.
double[] doses = [0.5, 1, 2, 4, 8];
int[] responses = [1, 4, 9, 15, 19];
var design = new DesignMatrixBuilder().Intercept().Continuous("log dose", Array.ConvertAll(doses, Math.Log)).Build();

// Both curves use the same grid. It has a position every 1/16 from the lowest dose to the highest.
var domain = new Range<double>(0.5, 8);
const int SampleCount = 121;
var logit = Curve(MeanLink.Logit).WithKey("logit").WithTitle("Logit");
var probit = Curve(MeanLink.Probit).WithKey("probit").WithTitle("Probit").WithDashes(LineDashes.Dashed);

var shares = Mark.Points(doses, Array.ConvertAll(responses, count => count / 20.0)).WithKey("observed").WithTitle("Observed");
var panel = Panel.Create(logit, probit, shares)
    .WithX(Axis.Linear().WithTitle("Dose"))
    .WithY(Axis.Linear(new Range<int>(0, 1)).WithTitle("Probability of a response"));
var figure = Figure.Single(panel).WithTitle("Two curves for the same responses");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "DoseCurves.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);

Layer Curve(MeanLink link)
{
    var response = Response.Binomial(responses, trials: 20);
    var line = Glm.Fit(GlmSpec.Create(design, response, link, VarianceLaw.Binomial)).GetFitOrThrow().Coefficients;
    return Mark.Function(dose => link.GetMean(line[0] + line[1] * Math.Log(dose)), domain, SampleCount);
}
