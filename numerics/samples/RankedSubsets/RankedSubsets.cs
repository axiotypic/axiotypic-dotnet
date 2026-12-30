#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

using var page = new ConsoleContentWriter(Console.Out);

// Each of three groups makes ten attempts at each of three ages.
var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
    name: "group", categories: new CategorySet<string>(["A", "B", "C"]));
var hits = Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits");
var counts = Binomial(hits, 10).On(Intercept + (Continuous(age, Center.Mean) * Categorical(group)));
var fit = GeneralizedLinearModel.FitBinomial(counts).GetFitOrThrow();

// Keep age in every subset. All columns of a category enter together.
Term[] forced = [fit.Schema.Term("age")];
var exact = SubsetSearch.Exact(counts, forced, keep: 2);
var scores = SubsetSearch.Score(counts, forced);
var working = SubsetSearch.WorkingResponse(fit, forced, keep: 2);
(string Method, SubsetSearch Search)[] searches = [("Exact", exact), ("Score", scores), ("WorkingResponse", working)];
page.WriteTable(searches.SelectMany(item => item.Search.Ranked, (item, subset) => (item.Method, item.Search.Criterion, Subset: subset)),
    new("Method", row => row.Method),
    new("Criterion", row => row.Criterion),
    new("Terms", row => string.Join(", ", row.Subset.Terms)),
    new("Value", row => $"{row.Subset.Value:F3}"));
