#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Formulas;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// The second observation lasted twice as long as the others.
var events = Series.Create([0, 2, 4], name: "events");
var hours = Series.Create([1d, 2, 1], name: "hours");
var x = Series.Create([-1d, 0, 1], name: "x");
var counts = SeriesFormula.Poisson(events).On(SeriesFormula.Intercept + x, offset: Offset.LogExposure(hours));

// We supply the coefficients: a rate of three events per hour that does not change with x.
var coefficients = counts.Design.Schema.BindCoefficients([Math.Log(3), 0]);
var expected = counts.PredictMean(coefficients);
Console.WriteLine($"Expected counts: {string.Join(", ", expected.Select(count => $"{count:F2}"))}");

// The same model over names takes the exposure from a column.
var formula = Formula.Poisson("events").On(Formula.Intercept + Formula.Continuous<double>("x"),
    offset: Formula.LogExposure("hours"));
DataFrame frame = [events, hours, x];
var bound = formula.Bind(frame);
var same = bound.PredictMean(bound.Design.Schema.BindCoefficients([Math.Log(3), 0]));
Console.WriteLine($"By name: {string.Join(", ", same.Select(count => $"{count:F2}"))}");

// An exposure of one gives the rate.
ReadOnlyDataFrame later = [ReadOnlySeries.Create([0d], name: "x")];
var rows = counts.Design.Schema.Transform(later);
var rate = counts.PredictMean(rows, coefficients, Offset.LogExposure([1d]))[0];
Console.WriteLine($"Rate per hour: {rate:F2}");
