#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Modeling/Axiotypic.Causal.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

var builder = new DagBuilder();
var prior = builder.AddObservedVariable("prior");
var tutoring = builder.AddObservedVariable("tutoring");
var practice = builder.AddObservedVariable("practice");
var passed = builder.AddObservedVariable("passed");
var reply = builder.AddObservedVariable("reply");
builder.AddArrow(prior, tutoring);
builder.AddArrow(prior, passed);
builder.AddArrow(tutoring, practice);
builder.AddArrow(practice, passed);
builder.AddArrow(tutoring, passed);
builder.AddArrow(tutoring, reply);
builder.AddArrow(passed, reply);
var graph = builder.Build();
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

var checks = new[]
{
    Check("Tutoring", Formula.Intercept + t),
    Check("Tutoring, prior", Formula.Intercept + t + s),
    Check("Tutoring, prior, practice", Formula.Intercept + t + s + m),
    Check("Tutoring, prior, reply", Formula.Intercept + t + s + r),
    Check("Prior, practice", Formula.Intercept + s + m),
};

using var page = new ConsoleContentWriter(Console.Out);
page.Write(graph);
page.WriteHeading(1, "Which predictors pass each check?");
page.WriteTable(checks,
    new("Predictors", check => check.Predictors),
    new("Total effect", check => Decision(check.Effect)),
    new("Direct inputs", check => Decision(check.Direct)));

(string Predictors, ModelCheck Effect, ModelCheck Direct) Check(string predictors, TermSet terms)
{
    var spec = Formula.Bernoulli("passed").On(terms).Bind(students);
    return (predictors, question.CheckOutcome(spec), graph.CheckMechanism(passed, spec));
}

// Show the verdict on the inputs. The log odds advisory applies to every model that includes tutoring.
static string Decision(ModelCheck report) => report.Passed ? "Pass" :
    string.Join(", ", report.Diagnostics.Where(d => d.Severity != ModelSeverity.Advisory).Select(d =>
        d.Code == ModelCode.OmittedParent || d.Code == ModelCode.UnexpectedInput
            ? $"{d.Code} ({d.Variables.Single().Id})" : d.Code.ToString()));
