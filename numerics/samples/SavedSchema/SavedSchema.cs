#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

var age = Series.Create([8d, 10, 12, 8, 10, 12], name: "age");
var group = Series.Create(["A", "A", "A", "B", "B", "B"],
    name: "group", categories: new CategorySet<string>(["A", "B"]));
var schema = new DesignMatrixBuilder()
    .Intercept().Continuous(age, center: Center.Mean).Categorical(group).Build().Schema;

var folder = Directory.CreateTempSubdirectory();
try
{
    var path = Path.Combine(folder.FullName, "model.schema");
    using (var file = File.Create(path))
    {
        schema.Save(file);
    }

    using var saved = File.OpenRead(path);
    var loaded = DesignSchema.Load(saved);

    // The loaded schema subtracts the mean age of the training rows, which is 10.
    ReadOnlyDataFrame frame =
    [
        ReadOnlySeries.Create([12d], name: "age"),
        ReadOnlySeries.Create(["B"], name: "group")
    ];
    var before = schema.Transform(frame).RowSpan(0);
    var later = loaded.Transform(frame).RowSpan(0);
    Console.WriteLine($"Columns: {string.Join(", ", loaded.Columns)}");
    Console.WriteLine($"B at age 12: {string.Join(", ", later.ToArray())}");
    Console.WriteLine($"Same as before: {before.SequenceEqual(later)}");
    Console.WriteLine($"Training data in the file: {loaded.TrainingData}");
}
finally
{
    folder.Delete(recursive: true);
}
