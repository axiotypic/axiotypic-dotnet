#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.Statistics.ItemResponse/Axiotypic.Statistics.ItemResponse.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.ItemResponse;

const int People = 7_633;
const int Items = 680;
const int Repeats = 5;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["inverse"])
{
    TimeInverse();
    return;
}

if (args.Length != 3 || !Enum.TryParse(args[0], out ItemModel model) || !int.TryParse(args[1], out var threads) ||
    !int.TryParse(args[2], out var steep))
{
    throw new ArgumentException("Supply inverse, or Rasch or TwoParameter with the number of threads and of steep items.");
}

var answers = MakeAnswers(steep);
using var process = Process.GetCurrentProcess();
GC.Collect();
process.Refresh();
var peakBefore = process.PeakWorkingSet64;
Console.Out.WriteLine("model,threads,steep,run,seconds,allocated_mb,peak_mb_before,peak_mb,nodes,set_aside");
for (var run = 0; run < (steep == 0 ? Repeats : 1); run++)
{
    var before = GC.GetTotalAllocatedBytes(precise: true);
    var start = Stopwatch.GetTimestamp();
    var fit = ItemResponseModel.Fit(answers, model, threads).GetFitOrThrow();
    var seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
    var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
    process.Refresh();
    Console.Out.WriteLine($"{model},{threads},{steep},{run},{seconds:F2},{allocated >> 20},{peakBefore >> 20}," +
        $"{process.PeakWorkingSet64 >> 20},{fit.NodeCount},{fit.Unresolved.Count}");
}

// Every second person answers all the items. The others were asked about one item in seven, chosen at random. The people
// with the highest abilities, and nobody else, say yes to a steep item.
static ItemResponses MakeAnswers(int steep)
{
    var bank = ItemBank.FromDifficulty(Enumerable.Range(0, Items).Select(i => $"item {i}"),
        Enumerable.Range(0, Items).Select(i => 0.8 + i % 9 / 5.0),
        Enumerable.Range(0, Items).Select(i => -2.5 + 5.0 * i / (Items - 1)));
    var full = bank.Simulate(People, seed: 1);
    int[] all = [.. full.ToDataFrame().Column<int>("answer")];
    var highest = Enumerable.Range(0, People).OrderByDescending(person => full.TrueAbilities![person]).ToArray();
    var place = new int[People];
    for (var i = 0; i < People; i++)
    {
        place[highest[i]] = i;
    }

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

        for (var i = 0; i < steep; i++)
        {
            Add(person, $"steep {i}", place[person] < 12 + 40 * i ? 1 : 0);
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

// The errors need the inverse of a matrix with two rows for each item. The fit itself needs the matrix and its factor.
static void TimeInverse()
{
    const int Order = 2 * Items;
    var matrix = new double[Order * Order];
    for (var row = 0; row < Order; row++)
    {
        for (var column = 0; column < Order; column++)
        {
            matrix[row * Order + column] = (row == column ? Order : 0) + Math.Cos(row - column);
        }
    }

    var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(matrix, [Order, Order], []), Triangle.Lower);
    Console.Out.WriteLine("rows,run,seconds,allocated_mb");
    for (var run = 0; run < Repeats; run++)
    {
        var before = GC.GetTotalAllocatedBytes(precise: true);
        var start = Stopwatch.GetTimestamp();
        var inverse = factor.GetInverse();
        var seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
        Console.Out.WriteLine($"{Order},{run},{seconds:F3},{(GC.GetTotalAllocatedBytes(precise: true) - before) >> 20}");
        GC.KeepAlive(inverse);
    }
}
