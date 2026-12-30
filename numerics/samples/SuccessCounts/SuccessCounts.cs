#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Formulas;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// Ten trials in each of nine rows.
var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
    name: "group", categories: new CategorySet<string>(["A", "B", "C"]));
var hits = Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits");
var trials = Series.Create([10, 10, 10, 10, 10, 10, 10, 10, 10], name: "trials");

// Specify the model with the builder, with a formula over series and with a formula over names.
var design = new DesignMatrixBuilder()
    .Intercept().Continuous(age, center: Center.Mean).Categorical(group).Interaction(age, group).Build();
var built = new RegressionSpec(design, Response.Binomial(hits, trials), Link.Logit);
var direct = SeriesFormula.Binomial(hits, trials).On(SeriesFormula.Intercept +
    SeriesFormula.Continuous(age, Center.Mean) * SeriesFormula.Categorical(group));
var recipe = Formula.Binomial("hits", "trials").On(Formula.Intercept +
    Formula.Continuous<double>("age", Center.Mean) * Formula.Categorical<string>("group"));
DataFrame frame = [hits, trials, age, group];
var bound = recipe.Bind(frame);

// We supply the coefficients, on the scale of the log odds. Row 1 is group A at age 10.
double[] coefficients = [0, 0.25, 1, -0.5, 0.5, -0.25];
foreach (var (name, spec) in new[] { ("Builder", built), ("Series", direct), ("Names", bound) })
{
    var eta = spec.LinearPredictor(spec.Design.Schema.BindCoefficients(coefficients));
    var probabilities = Array.ConvertAll(eta, spec.InverseLink);
    Console.WriteLine($"{name}: log odds {eta[1]}, probability {probabilities[1]}, expected count {10 * probabilities[1]}");
}
