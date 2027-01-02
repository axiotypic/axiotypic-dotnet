#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.Statistics.ItemResponse/Axiotypic.Statistics.ItemResponse.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.ItemResponse;

const int People = 7_633;
const int Items = 680;
const int Repeats = 3;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length != 2 || !Enum.TryParse(args[0], out ItemModel model) || !int.TryParse(args[1], out var threads))
{
    throw new ArgumentException("Supply Rasch or TwoParameter with the number of threads.");
}

var answers = MakeAnswers();
var fit = ItemResponseModel.Fit(answers, model, maxDegreeOfParallelism: 4).GetFitOrThrow();
using var process = Process.GetCurrentProcess();
GC.Collect();
process.Refresh();
var peakBefore = process.PeakWorkingSet64;
Console.Out.WriteLine("model,threads,run,seconds,allocated_mib,peak_mib_before,peak_mib,pairs,tested");
for (var run = 0; run < Repeats; run++)
{
    var before = GC.GetTotalAllocatedBytes(precise: true);
    var start = Stopwatch.GetTimestamp();
    var checks = fit.CheckPairs(answers, maxDegreeOfParallelism: threads);
    var seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
    var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
    process.Refresh();
    Console.Out.WriteLine($"{model},{threads},{run},{seconds:F2},{allocated >> 20},{peakBefore >> 20}," +
        $"{process.PeakWorkingSet64 >> 20},{checks.Count},{checks.TestedCount}");
}

// Every second person answers all the items. The others were asked about one item in seven, chosen at random.
static ItemResponses MakeAnswers()
{
    var bank = ItemBank.FromDifficulty(Enumerable.Range(0, Items).Select(i => $"item {i}"),
        Enumerable.Range(0, Items).Select(i => 0.8 + i % 9 / 5.0),
        Enumerable.Range(0, Items).Select(i => -2.5 + 5.0 * i / (Items - 1)));
    var full = bank.Simulate(People, seed: 1);
    int[] all = [.. full.ToDataFrame().Column<int>("answer")];
    var random = new Philox(1);
    List<string> people = [];
    List<string> items = [];
    List<int> says = [];
    for (var person = 0; person < People; person++)
    {
        for (var item = 0; item < Items; item++)
        {
            if (person % 2 == 0 || random.NextDouble() < 1.0 / 7)
            {
                Add(person, full.Items[item], all[person * Items + item]);
            }
        }
    }

    return ItemResponses.Create(Series.Create(people.ToArray()), Series.Create(items.ToArray()), Series.Create(says.ToArray()));

    void Add(int person, string item, int answer)
    {
        people.Add(full.People[person]);
        items.Add(item);
        says.Add(answer);
    }
}
