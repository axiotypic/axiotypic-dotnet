#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning/Axiotypic.MachineLearning.csproj
#:include ../RegressionStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.MachineLearning;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var ridge = args switch
{
    ["save", var path] => Save(path),
    ["load", var path] => Load(path),
    [] => RoundTrip(),
    _ => throw new ArgumentException("Use save PATH, load PATH or no arguments."),
};

Console.WriteLine($"Input scale = {ridge.Standardizer.Scales[0]:R}");
Console.WriteLine($"Ridge at 2 = {ridge.Predict(RegressionStudy.Query)[0]:R}");

static FittedPipeline<RidgeRegressionModel> Save(string path)
{
    var original = RegressionStudy.FitRidge();
    using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
    original.Save(output);
    return original;
}

static FittedPipeline<RidgeRegressionModel> Load(string path)
{
    using var input = File.OpenRead(path);
    return Pipeline.Load<RidgeRegressionModel>(input);
}

static FittedPipeline<RidgeRegressionModel> RoundTrip()
{
    using var stream = new MemoryStream();
    RegressionStudy.FitRidge().Save(stream);
    stream.Position = 0;
    return Pipeline.Load<RidgeRegressionModel>(stream);
}
