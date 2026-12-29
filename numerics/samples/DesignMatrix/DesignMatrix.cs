#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

// Nine students in three groups. Let the slope of age differ by group.
var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
    name: "group", categories: new CategorySet<string>(["C", "A", "B"]));

var design = new DesignMatrixBuilder()
    .Intercept()
    .Continuous(age, center: Center.Mean)
    .Categorical(group)
    .Interaction(age, group)
    .Build();

var schema = design.Schema;
foreach (var column in schema.Columns)
{
    Console.WriteLine($"Column {column.Index}: {column.DisplayName}");
}

var interaction = schema.Interaction("age", "group");
Console.WriteLine($"The interaction has columns {string.Join(" and ", interaction.ColumnIndices)}.");
Console.WriteLine($"Group B at age 12: {string.Join(", ", design.RowSpan(5).ToArray())}");

// Encode two new students with the rules learned from the nine. The new frame needs only the predictors.
ReadOnlyDataFrame frame =
[
    ReadOnlySeries.Create(["A", "B"], name: "group"),
    ReadOnlySeries.Create([12d, 12], name: "age")
];
var prediction = schema.Transform(frame);
Console.WriteLine($"A new student in B: {string.Join(", ", prediction.RowSpan(1).ToArray())}");

// Write the same rows into your own storage, here with two unused entries at the end of each row.
var buffer = new double[16];
schema.TransformInto(frame, new TensorSpan<double>(buffer, [2, 6], [8, 1]));
Console.WriteLine($"The buffer: {string.Join(", ", buffer)}");
