#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Trees/Axiotypic.MachineLearning.Trees.csproj
#:include ../TreeStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.MachineLearning.Trees;

var model = args switch
{
    ["save", var path] => Save(path),
    ["load", var path] => Load(path),
    [] => RoundTrip(),
    _ => throw new ArgumentException("Use save PATH, load PATH or no arguments."),
};

double[] inputs = [1.5, 2.5, 3.5];
var predictions = model.Predict(TreeStudy.Column(inputs));

// Show every digit, so that a prediction from the file can be compared exactly with one from the original fit.
using var page = new ConsoleContentWriter(Console.Out, new ContentOptions { MaxDigits = null });
page.WriteLine($"The model has {model.TreeCount} trees.");
page.WriteTable(inputs.Zip(predictions),
    new("Input", row => row.First),
    new("Prediction", row => row.Second));

static BoostedTreesRegressionModel Save(string path)
{
    var original = TreeStudy.FitBoosted(trees: 2);
    using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
    original.Save(output);
    return original;
}

static BoostedTreesRegressionModel Load(string path)
{
    using var input = File.OpenRead(path);
    return BoostedTreesRegressionModel.Load(input);
}

static BoostedTreesRegressionModel RoundTrip()
{
    using var stream = new MemoryStream();
    TreeStudy.FitBoosted(trees: 2).Save(stream);
    stream.Position = 0;
    return BoostedTreesRegressionModel.Load(stream);
}
