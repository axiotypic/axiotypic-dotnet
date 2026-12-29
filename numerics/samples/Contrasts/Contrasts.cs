#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
    name: "group", categories: new CategorySet<string>(["A", "B", "C"]));
var design = new DesignMatrixBuilder()
    .Intercept().Continuous(age, center: Center.Mean).Categorical(group).Interaction(age, group).Build();
var schema = design.Schema;

// Two new students, both aged 12, in groups A and B.
ReadOnlyDataFrame frame =
[
    ReadOnlySeries.Create(["A", "B"], name: "group"),
    ReadOnlySeries.Create([12d, 12], name: "age")
];
var prediction = schema.Transform(frame);

// We supply the coefficients. They have not been estimated from the scores.
double[] y = [2.1, 2.8, 3.0, 2.3, 3.1, 3.9, 2.4, 3.6, 4.1];
var baseline = Offset.Fixed([1d, 1, 1, 2, 2, 2, 3, 3, 3]);
var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity, baseline);
var beta = schema.BindCoefficients([0, 0.25, 1, -0.5, 0.5, -0.25]);
var trainingMeans = spec.PredictMean(beta);
var means = spec.PredictMean(prediction, beta, Offset.Fixed([0.5, 3.0]));
Console.WriteLine($"Training means: {string.Join(", ", trainingMeans)}");
Console.WriteLine($"New means: {string.Join(", ", means)}");

// Compare B with A at age 12.
var bMinusA = Contrast.Difference(prediction, first: 1, second: 0, label: "B minus A at age 12");
Console.WriteLine($"Weights: {string.Join(", ", bMinusA.RowSpan(0).ToArray())}");
Console.WriteLine($"{bMinusA.Labels[0]}: {bMinusA.Evaluate(beta)[0]}");

// State that both interaction coefficients are zero, so that every group has the same slope.
var interaction = schema.Interaction("age", "group");
var equalSlopes = Contrast.ForTerm(interaction).EqualTo();
Console.WriteLine($"Equal slopes: {equalSlopes.Contrast.RowCount} restrictions");

// State values for two quantities together.
var joint = Contrast.Stack(bMinusA, Contrast.ForColumn(schema.Columns[1]));
var hypothesis = joint.EqualTo([2, 0.25]);
Console.WriteLine($"Joint target: {string.Join(", ", hypothesis.Target.ToArray())}");

// Remove the interaction without learning new transforms.
var additive = spec.Without(interaction);
Console.WriteLine($"Reduced model: {string.Join(", ", additive.Design.Schema.Columns)}");
