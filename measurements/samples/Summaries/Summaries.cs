#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Measurements.Numerics/Axiotypic.Measurements.Numerics.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Measurements;
using Axiotypic.Measurements.Numerics;
using Axiotypic.Statistics;

// Bind an existing column of survey codes.
var frequency = Variable.Categorical(
    new DefinitionId("survey.frequency", 1),
    MeasurementScale.Ordinal,
    new Category<byte>("never", 40, "Never"),
    new Category<byte>("sometimes", 10, "Sometimes"),
    new Category<byte>("often", 70, "Often"));
byte[] codes = [40, 70];
var answers = MeasuredColumn.Bind(frequency, codes, name: "frequency");
var categories = frequency.DescribeDomain().Categories;
int[] counts = answers.CategoryCounts();
byte median = answers.Series.CategoryMedian();

// The second score is missing, so its 0 is only a placeholder.
var score = Variable.Numeric(
    new DefinitionId("score", 1), MeasurementScale.Interval, new NumericDomain<double>(0, 10));
var scores = MeasuredColumn.Project(score, [10.0, 0.0], [true, false], "score", MissingRowHandling.Preserve);
double mean = scores.PresentValues().Mean();

var pair = MeasuredColumn.Bind(score, [1.0, 2.0], "score");
bool found = pair.TryObservedQuantile(0.5, out var observed);
double interpolated = pair.Values.Quantile(0.5, QuantileMethod.Linear);

using var page = new ConsoleContentWriter(Console.Out);
page.WriteTable(categories.Zip(counts),
    new("Answer", row => row.First.Label),
    new("Code", row => row.First.Code),
    new("Count", row => row.Second));
page.WriteLine($"Median code: {median}");
page.WriteLine($"Mean of the present scores: {mean}");
object shown = found ? observed : "none";
page.WriteLine($"Observed median: {shown}, interpolated median: {interpolated}");
