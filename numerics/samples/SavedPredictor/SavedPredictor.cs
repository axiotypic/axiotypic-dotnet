#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var folder = Directory.CreateTempSubdirectory();
try
{
    var path = Path.Combine(folder.FullName, "visits.predictor");
    FitAndSave(path);

    // From here on, a program needs only Axiotypic.Statistics.Modeling.
    using var file = File.OpenRead(path);
    var predictor = RegressionPredictor.Load(file);
    ReadOnlyDataFrame days =
    [
        ReadOnlySeries.Create(["b", "a"], name: "site"),
        ReadOnlySeries.Create([2, 10], name: "hours"),
    ];
    Console.WriteLine($"Scale: {predictor.DefaultScale}");
    Console.WriteLine($"Visits: {Show(Score(predictor, days))}");
    Console.WriteLine($"Visits per hour: {Show(predictor.Predict(days, PredictionScale.Rate))}");
    var intervals = predictor.PredictIntervals(days, level: 0.9);
    var limits = Enumerable.Range(0, intervals.RowCount).Select(i => $"{intervals.Lower[i]:F2} to {intervals.Upper[i]:F2}");
    Console.WriteLine($"{intervals.Kind} intervals: {string.Join(", ", limits)}");
    Console.WriteLine($"Training data in the file: {predictor.TrainingData}");
}
finally
{
    folder.Delete(recursive: true);
}

// Site a had two visits in 4 hours, and site b had nine in 3 hours.
static void FitAndSave(string path)
{
    ReadOnlyDataFrame records =
    [
        ReadOnlySeries.Create(["a", "b"], name: "site", categories: ReadOnlyCategorySet.Create<string>(["a", "b"])),
        ReadOnlySeries.Create([4, 3], name: "hours"),
        ReadOnlySeries.Create([2, 9], name: "events"),
    ];
    var visits = Formula.Poisson("events").On(Formula.Intercept + Formula.Categorical<string>("site"),
        offset: Formula.LogExposure<int>("hours"));
    var fit = GeneralizedLinearModel.Fit(visits.Bind(records)).GetFitOrThrow();
    using var file = File.Create(path);
    fit.ToPredictor().Save(file);
}

// Other models have the same interface.
static double[] Score(IFramePredictor model, IReadOnlyDataFrame frame) => model.Predict(frame);

static string Show(double[] values) => string.Join(", ", values.Select(value => $"{value:F2}"));
