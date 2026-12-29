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
var result = visits.WithColumn(site.Trim()).GroupByColumns(site).Summarize(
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

Console.WriteLine("Score totals for A and B are 18 and 14.");
