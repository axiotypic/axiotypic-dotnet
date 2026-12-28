#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Modeling/Axiotypic.MachineLearning.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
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
var predictions = fitted.Predict(visits);
Console.WriteLine($"Site A, hours missing {predictions[0]:R}");
Console.WriteLine($"Site B, two hours {predictions[1]:R}");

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
