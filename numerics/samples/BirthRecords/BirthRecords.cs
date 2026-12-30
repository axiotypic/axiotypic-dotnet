#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.DataFrames.Import/Axiotypic.DataFrames.Import.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Import;
using Axiotypic.Numerics;

// The positions come from the table in the README. The reader leaves out what no field covers, from position 16.
var born = Col.Named<DateOnly>("born");
var year = Col.Named<int>("year");
var age = Col.Named<NaInt<int>>("mother_age");
var sex = Col.Named<string>("sex");
var weight = Col.Named<NaInt<int>>("weight_g");
var layout = FixedWidthLayout.Create(recordLength: 24)
    .Field(born.Import().ConvertFrom<string>(text => DateOnly.ParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture)), 1, 8)
    .OverlappingField(year, 1, 4)
    .Field(age, 9, 2, "99")
    .Field(sex.WithCategories(ReadOnlyCategorySet.CreateOrdered("F", "M")), 11, 1)
    .Field(weight, 12, 4, "9999");

// The tests put the data beside the published program. In a checkout the data is beside this file.
var path = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "births.txt");
if (args.Length == 0 && !File.Exists(path))
{
    path = Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "births.txt");
}

using var page = new ConsoleContentWriter(Console.Out);

// Each batch is a frame of its own. Keep only the totals, so that memory does not grow with the file.
var births = 0;
var weighed = 0;
long grams = 0;
using (var file = File.OpenRead(path))
{
    await foreach (var batch in FixedWidthFrames.ReadBatchesAsync(file, layout, batchSize: 2).ConfigureAwait(false))
    {
        page.Write(batch);
        births += batch.RowCount;
        foreach (var value in batch.Column(weight).AsReadOnlySpan())
        {
            if (!value.IsNa)
            {
                weighed++;
                grams += (int)value;
            }
        }
    }
}

page.WriteLine($"{weighed} of {births} births have a weight. The mean is {(double)grams / weighed} g.");

// The letter O takes the place of a zero in the second record, and the last record is cut short.
const string damaged = "2024010429F3420  A000001\n2024022931M31O5  A000002\n2024031799F28";
using var text = new MemoryStream(Encoding.ASCII.GetBytes(damaged));
var report = FixedWidthFrames.ReadWithReport(text, layout);
page.WriteLine($"{report.AcceptedCount} of {report.RecordCount} records can be read.");
foreach (var issue in report.Issues)
{
    page.WriteLine($"Line {issue.StartLine}, {issue.Column} at position {issue.Position}: {issue.Reason}");
}
