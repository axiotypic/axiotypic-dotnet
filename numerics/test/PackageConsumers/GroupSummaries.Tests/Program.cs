// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Linq;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

var site = Col.Named<string>("site");
var score = Col.Named<double>("score");
var visits = DataFrame.Create(Series.Create([" A ", " B ", "B", "A", "A"], "site"),
    Series.Create([5d, 8, 6, 7, 6], "score"));
var groups = visits.WithColumn(site.Trim()).GroupByColumns(site);
var result = groups.Summarize(
    score.Sum(), score.Min(), score.Max(), score.CountDistinct(),
    score.Summarize("total", values => TensorPrimitives.Sum(values)));

if (!result.Column(site).SequenceEqual(["A", "B"])
    || !result.Column<double>("score_sum").SequenceEqual([18d, 14])
    || !result.Column<double>("total").SequenceEqual([18d, 14])
    || !result.Column<double>("score_min").SequenceEqual([5d, 6])
    || !result.Column<double>("score_max").SequenceEqual([7d, 8])
    || !result.Column<NaInt<int>>("score_distinct").SequenceEqual<NaInt<int>>([3, 2]))
{
    throw new InvalidOperationException("Unexpected score summary by site.");
}

if (!groups.RunningTotal(score).SequenceEqual([5d, 8, 14, 12, 18]))
{
    throw new InvalidOperationException("Unexpected running total by site.");
}

var stage = Col.Named<string>("stage");
var recorded = DataFrame.Create(Series.Create(["A", "B", "A", "A"], "site"), Series.Create(["low", null!, null!, "high"], "stage"))
    .GroupByColumns(site);
if (!recorded.RollingCountPresent(stage, 2).SequenceEqual([1, 0, 1, 1]))
{
    throw new InvalidOperationException("Unexpected count of recent stages by site.");
}

if (!groups.RollingSum(score, 2, 2).SequenceEqual([double.NaN, double.NaN, 14, 12, 13])
    || !groups.RollingMean(score, 2, 2).SequenceEqual([double.NaN, double.NaN, 7, 6, 6.5]))
{
    throw new InvalidOperationException("Unexpected sum or mean of recent scores by site.");
}

var hours = Col.Named<double>("hours");
var gaps = DataFrame.Create(Series.Create(["A", "B", "A", "B"], "site"), Series.Create([2, double.NaN, double.NaN, 10], "hours"))
    .GroupByColumns(site);
if (!gaps.FillForward(hours, 1).SequenceEqual([2, double.NaN, 2, 10])
    || !gaps.FillBackward(hours, 1).SequenceEqual([2, 10, double.NaN, 10]))
{
    throw new InvalidOperationException("Unexpected filled hours by site.");
}

Console.WriteLine("Score totals for A and B are 18 and 14.");
