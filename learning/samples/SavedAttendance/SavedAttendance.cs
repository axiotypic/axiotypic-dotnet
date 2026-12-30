#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Modeling/Axiotypic.MachineLearning.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Modeling;

var fitted = args switch
{
    ["save", var path] => Save(path),
    ["load", var path] => Load(path),
    [] => RoundTrip(),
    _ => throw new ArgumentException("Use save PATH, load PATH or no arguments."),
};

// Only the two predictors are needed. Their order can change.
ReadOnlyDataFrame visits =
[
    ReadOnlySeries.Create([" A ", "B"], "site"),
    ReadOnlySeries.Create([double.NaN, 2d], "hours"),
];
string[] names = ["Site A, hours missing", "Site B, two hours"];

// Show every digit, so that a prediction from the file can be compared exactly with one from the original fit.
using var page = new ConsoleContentWriter(Console.Out, new ContentOptions { MaxDigits = null });
page.WriteTable(names.Zip(fitted.Predict(visits)),
    new("Visit", row => row.First),
    new("Predicted score", row => row.Second));

static FittedFrameRidge Fit()
{
    ReadOnlyDataFrame training =
    [
        ReadOnlySeries.Create([0d, 2, 0, 2, double.NaN], "hours"),
        ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
        ReadOnlySeries.Create([5d, 8, 6, 7, 6], "score"),
    ];
    var features = Features.Combine(
        Col.Named<double>("hours").ImputeMean().Standardize(),
        Col.Named<string>("site").Trim().Treatment(reference: "A"));
    return features.Then(Regressors.Ridge(penalty: 1)).Fit(training, Col.Named<double>("score"));
}

static FittedFrameRidge Save(string path)
{
    var original = Fit();
    using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
    original.Save(output);
    return original;
}

static FittedFrameRidge Load(string path)
{
    using var input = File.OpenRead(path);
    return FittedFrameRidge.Load(input);
}

static FittedFrameRidge RoundTrip()
{
    using var stream = new MemoryStream();
    Fit().Save(stream);
    stream.Position = 0;
    return FittedFrameRidge.Load(stream);
}
