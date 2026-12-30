#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

// Each row stands for several people, and its value is the mean of several measurements.
int[] people = [30, 10, 20, 20];
double[] measurements = [1, 4, 2, 2];
var frequency = ObservationWeights.Frequency(people);
var precision = ObservationWeights.Precision(measurements);
var both = ObservationWeights.Combine(frequency, precision);

Console.WriteLine($"Rows: {both.Count}");
Console.WriteLine($"Frequencies: {string.Join(", ", both.Frequencies.ToArray())}");
Console.WriteLine($"Precisions: {string.Join(", ", both.Precisions.ToArray())}");
