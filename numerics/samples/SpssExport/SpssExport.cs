#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.DataFrames.Spss/Axiotypic.DataFrames.Spss.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Spss;
using Axiotypic.Numerics;

// Four invented replies. The third person did not answer the first question, and nobody noted why.
var satisfaction = Col.Named<double>("satisfaction");
var none = NaValue<string>.Na;
var frame = ReadOnlyDataFrame.Create(
    ReadOnlySeries.Create(["P01", "P02", "P03", "P04"], "respondent"),
    ReadOnlySeries.Create([5, double.NaN, double.NaN, 2], satisfaction.Name),
    ReadOnlySeries.Create([none, "Don't know", none, none], "satisfaction_reason"),
    ReadOnlySeries.Create(new NaInt<int>[] { 12, 30, 45, NaInt<int>.Na }, "wait"),
    ReadOnlySeries.Create([new DateOnly(2024, 2, 29), new(2024, 3, 1), new(2024, 3, 2), new(2024, 3, 4)], "visit"));

// Describe what a frame cannot hold. A column without a description keeps only its name and values.
var survey = new SpssDataset(
    frame,
    [
        new(satisfaction.Name)
        {
            Label = "How satisfied were you with your visit?",
            Level = SpssMeasurementLevel.Ordinal,
            Format = "F2.0",
            Codes =
            [
                new(1, "Very poor"),
                new(5, "Very good"),
                new(98, "Don't know", isMissing: true),
                new(99, "Refused", isMissing: true),
            ],
            ReasonColumn = "satisfaction_reason",
        },
        new("wait") { Label = "How many minutes did you wait?", Level = SpssMeasurementLevel.Scale },
    ],
    label: "Clinic survey");

// Windows can write redirected text in an old code page, which lacks some letters.
Console.OutputEncoding = Encoding.UTF8;
using var page = new ConsoleContentWriter(Console.Out);

// With a path, the program leaves a file that SPSS can open.
using Stream file = args.Length > 0 ? File.Create(args[0]) : new MemoryStream();
SpssFrames.Write(file, survey);
file.Position = 0;
page.WriteHeading(2, "The file, read again");
var copy = SpssFrames.Read(file);
page.Write(copy.Frame);

// The file holds the number 98 for the reason "Don't know", as SPSS expects.
file.Position = 0;
var codes = SpssFrames.Read(file, new() { MissingCodeHandling = SpssMissingCodeHandling.Keep }).Frame.Column(satisfaction);
page.WriteLine($"Satisfaction in the file: {string.Join(", ", codes)}");

// Filter the rows, and the questions, codes and reasons stay with them.
var early = copy.WithFrame(copy.Frame.FilterRows(Col.Named<NaValue<DateOnly>>("visit").Matches(day => day.Value.Month == 2)));
page.WriteLine($"{early.Frame.RowCount} visit in February. The question was: {early.Variable(satisfaction).Label}");

// The check comes before the first byte, so nothing is written here.
try
{
    SpssFrames.Write(Stream.Null, new(frame.RenameColumn(Col.Named<NaInt<int>>("wait"), "wait (minutes)")));
}
catch (ArgumentException error)
{
    page.WriteLine($"{error.Message}");
}
