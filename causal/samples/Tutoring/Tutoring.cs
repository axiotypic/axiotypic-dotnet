#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Modeling/Axiotypic.Causal.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

var builder = new DagBuilder();
var prior = builder.Observed("prior");
var tutoring = builder.Observed("tutoring");
var practice = builder.Observed("practice");
var passed = builder.Observed("passed");
var reply = builder.Observed("reply");
var graph = builder.Arrow(prior, tutoring).Arrow(prior, passed)
    .Arrow(tutoring, practice).Arrow(practice, passed).Arrow(tutoring, passed)
    .Arrow(tutoring, reply).Arrow(passed, reply).Build();
var question = graph.TotalEffect(tutoring, passed);
DataFrame students = [
    Series.Create([0, 1, 0, 1], name: "tutoring"),
    Series.Create([0, 0, 1, 1], name: "prior"),
    Series.Create([0, 1, 1, 0], name: "practice"),
    Series.Create([0, 1, 1, 1], name: "passed"),
    Series.Create([1, 0, 0, 1], name: "reply")
];
var t = Formula.Continuous<int>("tutoring");
var s = Formula.Continuous<int>("prior");
var m = Formula.Continuous<int>("practice");
var r = Formula.Continuous<int>("reply");

PrintRow("Predictors", "Total effect", "Direct inputs");
Show("Tutoring", Formula.Intercept + t);
Show("Tutoring, prior", Formula.Intercept + t + s);
Show("Tutoring, prior, practice", Formula.Intercept + t + s + m);
Show("Tutoring, prior, reply", Formula.Intercept + t + s + r);
Show("Prior, practice", Formula.Intercept + s + m);

void Show(string label, TermSet terms)
{
    var spec = Formula.Bernoulli("passed").On(terms).Bind(students);
    var effect = question.CheckOutcome(spec);
    var direct = graph.CheckMechanism(passed, spec);
    PrintRow(label, Decision(effect), Decision(direct));
}

static void PrintRow(string label, string effect, string direct) =>
    Console.WriteLine($"{label} | {effect} | {direct}");

// Show the verdict on the inputs. The log odds advisory applies to every model that includes tutoring.
static string Decision(ModelCheck report) => report.Passed ? "Pass" :
    string.Join(", ", report.Diagnostics.Where(d => d.Severity != ModelSeverity.Advisory).Select(d =>
        d.Code == ModelCode.OmittedParent || d.Code == ModelCode.UnexpectedInput
            ? $"{d.Code} ({d.Variables.Single().Id})" : d.Code.ToString()));
