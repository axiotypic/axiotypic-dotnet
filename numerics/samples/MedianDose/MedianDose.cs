#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
using var page = new ConsoleContentWriter(Console.Out);

// At each of five doses, 20 subjects were tested.
double[] doses = [0.5, 1, 2, 4, 8];
var logDoses = new DesignMatrixBuilder().Intercept().Continuous("log dose", Array.ConvertAll(doses, Math.Log)).Build();
var responses = Response.Binomial([1, 4, 9, 15, 19], trials: 20);
var curve = Glm.Fit(GlmSpec.Create(logDoses, responses, MeanLink.Logit, VarianceLaw.Binomial)).GetFitOrThrow();

// At which dose do half of the subjects respond?
var line = LinearEstimatePair.From(curve.WithDispersion(Dispersion.Fixed(1)));
var target = MeanLink.Logit.GetPredictor(0.5);
page.WriteLine($"Median dose: {InverseResponse.Estimate(line, target, DoseTransform.Log).Dose:F2}");

var critical = line.GetCriticalValue(0.95);
page.WriteLine($"Fieller: {Describe(InverseResponse.Fieller(line, target, critical, DoseTransform.Log))}");
foreach (var scale in new[] { DoseScale.Transformed, DoseScale.Original })
{
    var set = InverseResponse.Delta(line, target, critical, DoseTransform.Log, scale);
    page.WriteLine($"Delta, {scale}: {Describe(set)}");
}

static string Describe(ConfidenceSet set) => set.Kind switch
{
    ConfidenceSetKind.Interval => $"from {set.Ranges[0].Lower:F2} to {set.Ranges[0].Upper:F2}",
    ConfidenceSetKind.All => "the data exclude no dose",
    _ => $"not an interval: {set}",
};
