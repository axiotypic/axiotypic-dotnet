#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Modeling/Axiotypic.MachineLearning.Modeling.csproj
#:project ../../../numerics/src/Axiotypic.DataFrames.Csv/Axiotypic.DataFrames.Csv.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Csv;
using Axiotypic.DataFrames.Import;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Modeling;

int batchSize = args.Length == 0 ? 2 : int.Parse(args[0], CultureInfo.InvariantCulture);
var id = Col.Named<string>("case");
var hours = Col.Named<double>("hours");
var site = Col.Named<string>("site");

// Learn the mean, scale, site levels and coefficients once.
ReadOnlyDataFrame training =
[
    ReadOnlySeries.Create([0d, 2, 0, 2, double.NaN], "hours"),
    ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
    ReadOnlySeries.Create([5d, 8, 6, 7, 6], "score"),
];
var features = Features.Combine(hours.ImputeMean().Standardize(), site.Trim().Treatment(reference: "A"));
var fitted = features.Then(Regressors.Ridge(penalty: 1)).Fit(training, Col.Named<double>("score"));

// With two rows per batch, the last batch has no observed hours. It still uses the training mean.
var schema = FrameSchema.Create(id, site, hours.NullAs(double.NaN));
var options = CsvOptions.Invariant.WithMissingTokens(hours, "");
using var page = new ConsoleContentWriter(Console.Out, new ContentOptions { MaxDigits = null });
using var input = new MemoryStream("case,site,hours\n006, A ,\n007,B,2\n008,A,"u8.ToArray());
await foreach (var batch in CsvFrames.ReadBatchesAsync(input, schema, batchSize, options).ConfigureAwait(false))
{
    // Write this batch before reading the next one, so that only one is in memory.
    page.WriteTable(batch.Column(id).Zip(fitted.Predict(batch)),
        new("Case", row => row.First),
        new("Predicted score", row => row.Second));
}
