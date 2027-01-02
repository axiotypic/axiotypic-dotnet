#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.DataFrames.Spss/Axiotypic.DataFrames.Spss.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Import;
using Axiotypic.DataFrames.Spss;

// The tests put the data beside the published program. In a checkout the data is beside this file.
var path = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "survey.sav");
if (args.Length == 0 && !File.Exists(path))
{
    path = Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "survey.sav");
}

// Windows can write redirected text in an old code page, which lacks some letters.
Console.OutputEncoding = Encoding.UTF8;
try
{
    // Choose limits a little above the largest survey you expect, so that a wrong or hostile file stops early.
    var options = new SpssOptions { MaxBytes = 100_000_000, Limits = new() { MaxRows = 1_000_000 } };
    using var file = File.OpenRead(path);
    var survey = SpssFrames.Read(file, options);

    using var page = new ConsoleContentWriter(Console.Out);
    page.WriteHeading(2, "Answers");
    page.Write(survey.Frame);

    // A frame has no place for the questions and the declared codes, so the reader gives them beside it.
    page.WriteHeading(2, "Questions");
    page.WriteTable(survey.Variables,
        new("Column", variable => variable.Name),
        new("Level", variable => variable.Level.ToString()),
        new("Missing range", variable => variable.MissingRange is { } range
            ? FormattableString.Invariant($"{range.Low} to {range.High}")
            : "none"),
        new("Question", variable => variable.Label ?? "none"));

    page.WriteHeading(2, "Codes");
    page.WriteTable(
        from variable in survey.Variables
        from code in variable.Codes
        select (variable.Name, Code: code),
        new("Column", row => row.Name),
        new("Value", row => row.Code.Value.ToString()),
        new("Label", row => row.Code.Label ?? "none"),
        new("Missing", row => row.Code.IsMissing ? "yes" : "no"));

    if (args.Length == 0)
    {
        Summarize(page, survey);
    }

    return 0;
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or FrameImportException
    or InvalidOperationException or NotSupportedException or ArgumentException)
{
    using var errors = new ConsoleContentWriter(Console.Error);
    errors.WriteLine($"Cannot read {Path.GetFileName(path)}. {e.Message}");
    return 1;
}

static void Summarize(ContentWriter page, SpssDataset survey)
{
    var clinic = Col.Named<string>("clinic");
    var satisfaction = Col.Named<double>("satisfaction");
    page.WriteHeading(2, "Satisfaction by clinic");
    page.Write(survey.Frame.GroupByColumns(clinic).Summarize(
        Rows.Count().As("people"),
        satisfaction.CountPresent().As("answered"),
        satisfaction.Mean(MissingValueHandling.Omit).As("mean")));

    // The file declares codes for a missing answer to this question, so there is a column of reasons.
    if (survey.Variable(satisfaction).ReasonColumn is { } name)
    {
        var reason = Col.Named<NaValue<string>>(name);
        page.WriteHeading(2, "Reasons for no answer");
        page.Write(survey.Frame.FilterRows(reason.IsPresent()).GroupByColumns(clinic, reason).Summarize(Rows.Count().As("people")));
    }
}
