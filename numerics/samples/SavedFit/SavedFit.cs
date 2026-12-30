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
var folder = Directory.CreateTempSubdirectory();
try
{
    // Fit a line and save it.
    var x = Series.Create([-1d, 0, 1], name: "x");
    var y = Series.Create([2d, 3, 6], name: "score");
    var spec = Gaussian(y).On(Intercept + x, offset: Offset.Fixed([1d, -1, 2]));
    var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
    var path = Path.Combine(folder.FullName, "model.fit");
    using (var file = File.Create(path))
    {
        fit.Save(file);
    }

    // Build new rows from the schema of the loaded fit.
    using var saved = File.OpenRead(path);
    var loaded = GeneralizedLinearModel.Load<GaussianFit>(saved);
    ReadOnlyDataFrame later = [ReadOnlySeries.Create([2d], name: "x")];
    var rows = loaded.Schema.Transform(later);
    page.WriteLine($"Mean score at x = 2: {loaded.PredictMean(rows, Offset.Fixed([0d]))[0]:F2}");
    page.WriteLine($"Test of the slope: t = {loaded.GetCoefficientTest(1).Statistic:F3}");
    page.WriteLine($"Training rows: {fit.HasTrainingRows}, then {loaded.HasTrainingRows}");

    // A fit of visits, with the hours at each site.
    ReadOnlyDataFrame records =
    [
        ReadOnlySeries.Create(["a", "b"], name: "site", categories: ReadOnlyCategorySet.Create<string>(["a", "b"])),
        ReadOnlySeries.Create([4, 3], name: "hours"),
        ReadOnlySeries.Create([2, 9], name: "events"),
    ];
    var visits = Formula.Poisson("events").On(Formula.Intercept + Formula.Categorical<string>("site"),
        offset: Formula.LogExposure<int>("hours"));
    var visitsPath = Path.Combine(folder.FullName, "visits.fit");
    using (var file = File.Create(visitsPath))
    {
        GeneralizedLinearModel.FitPoisson(visits.Bind(records)).GetFitOrThrow().Save(file);
    }

    // Reduce the saved fit to what predictions need. The file does not name the column with the hours.
    using var full = File.OpenRead(visitsPath);
    var predictor = GeneralizedLinearModel.Load<PoissonFit>(full).ToPredictor(new PredictorOptions
    {
        OffsetColumn = Col.Named<int>("hours"),
        IncludeCovariance = false,
    });
    var smallPath = Path.Combine(folder.FullName, "visits.predictor");
    using (var file = File.Create(smallPath))
    {
        predictor.Save(file);
    }

    // A service loads the small file. It needs only Axiotypic.Statistics.Modeling.
    using var small = File.OpenRead(smallPath);
    var perHour = RegressionPredictor.Load(small).Predict(records, PredictionScale.Rate);
    page.WriteLine($"Visits per hour: {perHour[0]:F2} at site a, {perHour[1]:F2} at site b");
}
finally
{
    folder.Delete(recursive: true);
}
