#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

using var page = new ConsoleContentWriter(Console.Out);
var score = Series.Create([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8], name: "score");
var school = Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], name: "school",
    categories: new CategorySet<int>([1, 2, 3, 4]));
var fit = GeneralizedLinearMixedModel.Fit(Gaussian(score).On(Intercept + Varying(Intercept, school))).GetFitOrThrow();

var folder = Directory.CreateTempSubdirectory();
try
{
    var path = Path.Combine(folder.FullName, "mixed.fit");
    using (var file = File.Create(path))
    {
        fit.Save(file, includeKenwardRoger: true);
    }

    // Look up schools 4 and 1 in the loaded fit. Each design has only an intercept, so a row count is enough.
    using var saved = File.OpenRead(path);
    var loaded = GeneralizedLinearMixedModel.Load(saved);
    var effects = loaded.Varying[0];
    var keys = ((GroupIndex<int>)effects.Groups).Map([4, 1]);
    var known = effects.ForRows(effects.Schema.Transform(2), keys);
    var means = loaded.PredictMean(loaded.Schema.Transform(2), [known]);
    page.WriteLine($"School 4: {means[0]:F2}, school 1: {means[1]:F2}");
    page.WriteLine($"A new school: {loaded.PredictPopulationMean(loaded.Schema.Transform(1))[0]:F2}");
    page.WriteLine($"Degrees of freedom for the mean: {loaded.GetCoefficientTest(0).DegreesOfFreedom:F2}");
    page.WriteLine($"With the Kenward-Roger adjustment: {loaded.KenwardRoger.GetCoefficientTest(0).DegreesOfFreedom:F2}");
}
finally
{
    folder.Delete(recursive: true);
}
