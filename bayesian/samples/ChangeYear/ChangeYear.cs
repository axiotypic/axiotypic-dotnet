#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ChangeYearModel.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples;

// The tests put the data beside the published program. In a checkout the data is beside this file.
var path = Path.Combine(AppContext.BaseDirectory, "coal.json");
if (!File.Exists(path))
{
    path = Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "coal.json");
}

var data = JsonElement.Parse(File.ReadAllText(path));
var start = data.GetProperty("firstYear").GetInt32();
int?[] annual = [.. data.GetProperty("counts").EnumerateArray()
    .Select(x => x.ValueKind == JsonValueKind.Null ? (int?)null : x.GetInt32())];

var model = ChangeYearModel.Build(annual);
var fit = model.Sample(new NutsOptions(279));
var before = fit["before"].Summary();
var after = fit["after"].Summary();
var highest = Math.Max(before.RankNormalizedRHat, after.RankNormalizedRHat);
using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"{fit.Divergences} divergences, highest R-hat {highest:F3}");
(string Period, double Rate)[] rates = [("Before", before.Mean), ("After", after.Mean)];
page.WriteTable(rates, new("Period", row => row.Period), new("Mean rate", row => row.Rate) { Format = "F4" });

// The mean of each conditional probability uses the draw weights. The spread is across years.
var years = fit["year"].Summaries().Select((row, i) => (Year: start + i, Probability: row.Mean)).ToArray();
var mean = years.Sum(row => row.Year * row.Probability);
var sd = Math.Sqrt(years.Sum(row => row.Probability * Math.Pow(row.Year - mean, 2)));
page.WriteLine($"Mean change year: {mean:F3}");
page.WriteLine($"Standard deviation in years: {sd:F3}");
page.WriteTable(years.OrderByDescending(row => row.Probability).Take(5),
    new("Year", row => row.Year), new("Probability", row => row.Probability) { Format = "F6" });
