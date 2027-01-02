#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics/Axiotypic.Statistics.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

// Five people gave their age in whole years. The last did not answer.
ReadOnlyDataFrame survey =
[
    ReadOnlySeries.Create(new NaInt<int>[] { 14, 15, 24, 25, null }, "age"),
    ReadOnlySeries.Create([31.0, 40, 40, 52, 47], "score"),
];
var age = Col.Named<NaInt<int>>("age");
var ageBand = Col.Named<NaValue<string>>("age_band");
using var page = new ConsoleContentWriter(Console.Out);

// These bands start at 15, so they have no place for someone who is 14.
var workingAges = NumericBins.FromWholeNumbers([15, 25, 35], ClosedSide.Left);
try
{
    survey.WithColumn(age.Bin(ageBand, workingAges));
}
catch (InvalidOperationException e)
{
    page.WriteLine($"{e.Message}");
}

// Open ends add one band below 15 and one from 35.
var bands = NumericBins.FromWholeNumbers([15, 25, 35], ClosedSide.Left, openEnds: true);
page.Write(survey.WithColumn(age.Bin(ageBand, bands)));

// Use the same bands on the next survey. A band that nobody is in is still one of the categories.
ReadOnlyDataFrame next = [ReadOnlySeries.Create(new NaInt<int>[] { 24, 41 }, "age")];
var banded = next.WithColumn(age.Bin(ageBand, bands));
page.Write(banded);
page.WriteLine($"The bands are {string.Join(", ", bands.Categories)}.");
page.WriteLine($"They hold {string.Join(", ", banded.Column(ageBand).CategoryCounts())} people.");

// Two people scored 40, so no cut can put them in different groups. Four groups become three.
var score = Col.Named<double>("score");
var scoreGroup = Col.Named<NaValue<string>>("score_group");
var groups = survey.Column(score).CreateQuantileBins(4, allowFewer: true);
page.WriteLine($"The scores give {groups.Count} groups.");
page.Write(survey.SelectColumns(score).WithColumn(score.Bin(scoreGroup, groups)));
