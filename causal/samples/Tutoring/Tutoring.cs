#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Modeling/Axiotypic.Causal.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.Modeling;
using Axiotypic.Numerics;

var builder = new DagBuilder();
var prior = builder.Observed("prior");
var tutoring = builder.Observed("tutoring");
var practice = builder.Observed("practice");
var passed = builder.Observed("passed");
var reply = builder.Observed("reply");
var graph = builder.Arrow(prior, tutoring).Arrow(prior, passed)
    .Arrow(tutoring, practice).Arrow(practice, passed).Arrow(tutoring, passed)
    .Arrow(tutoring, reply).Arrow(passed, reply).Build();

DataFrame students =
[
    Series.Create([0, 1, 0, 1], name: "tutoring"),
    Series.Create([0, 0, 1, 1], name: "prior"),
    Series.Create([0, 1, 1, 1], name: "practice"),
    Series.Create([1, 0, 1, 0], name: "reply"),
    Series.Create([0, 1, 0, 1], name: "passed"),
];

var question = graph.TotalEffect(tutoring, passed);
var t = Formula.Continuous<int>("tutoring");
var s = Formula.Continuous<int>("prior");
var m = Formula.Continuous<int>("practice");
var r = Formula.Continuous<int>("reply");

PrintRow("Inputs", "Total effect", "Mechanism");
foreach (var terms in new TermSet[] { t, t + s, t + s + m, t + s + r, s + m })
{
    var spec = Formula.Bernoulli("passed").On(Formula.Intercept + terms).Bind(students);
    var inputs = string.Join(", ", spec.Design.Schema.Inputs.Select(input => input.Name));
    var outcome = question.CheckOutcome(spec);
    var mechanism = graph.CheckMechanism(passed, spec);
    PrintRow(inputs, Verdict(outcome), Verdict(mechanism));
}

static void PrintRow(string inputs, string totalEffect, string mechanism) =>
    Console.WriteLine($"{inputs} | {totalEffect} | {mechanism}");

// The table shows decisions. Coefficient advisories stay available on the report.
static string Verdict(ModelCheck check) => check.Report.Passed ? "Pass" :
    string.Join(", ", check.Report.Diagnostics.Where(d => d.Severity != ModelSeverity.Advisory)
        .Select(d => d.Code is ModelCode.OmittedParent or ModelCode.UnexpectedInput
            ? $"{d.Code}({d.Variables[0].Id})" : d.Code.ToString()));
