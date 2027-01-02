// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Axiotypic.Causal;

// Prior attainment affects tutoring and the result. Practice carries part of the effect. Both affect who replies.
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
Console.WriteLine(graph.ToString());

// These answers match dagitty. See ReferenceValues/graphs.json in the tests of Axiotypic.Causal.
Separated(prior, practice, [], expected: false);
Separated(prior, practice, [tutoring], expected: true);
Separated(prior, reply, [tutoring], expected: false);
Separated(prior, reply, [tutoring, passed], expected: true);

var question = graph.TotalEffect(tutoring, passed);
Check(question.IsSupported, "The question has two measured variables.");
Check(question.HasCausalPath, "Tutoring can affect the result.");
var minimal = question.MinimalAdjustmentSets(maxResults: 1);
Check(minimal.IsComplete && minimal.HasAdjustmentSet, "The search finds every set.");
Same([prior], minimal.Sets.Single().Variables);
Same([prior], question.FindAdjustmentSet().Formula!.Variables);
Same([prior], question.OptimalAdjustmentSet().Formula!.Variables);

// Only prior attainment on its own is valid. The report names the reason and the path for each other choice.
var accepted = question.CheckAdjustment(prior);
Check(accepted.Report.Passed && accepted.HasFormula, "Prior attainment is a valid choice.");
Rejected([], (AdjustmentCode.OpenBackDoor, [tutoring, prior, passed]));
Rejected([prior, practice], (AdjustmentCode.BlockedCausalPath, [tutoring, practice, passed]));
Rejected(
    [prior, reply],
    (AdjustmentCode.OutcomeDescendant, [passed, reply]),
    (AdjustmentCode.OpenedCollider, [tutoring, reply, passed]));

// The invitation and an unmeasured interest meet at the reply. Conditioning on its descendant opens the trail.
var letters = new DagBuilder();
var invitation = letters.AddObservedVariable("invitation");
var interest = letters.AddLatentVariable("interest");
var answer = letters.AddObservedVariable("reply");
var followUp = letters.AddObservedVariable("follow-up");
letters.AddArrow(invitation, answer);
letters.AddArrow(interest, answer);
letters.AddArrow(answer, followUp);
var dag = letters.Build();
Check(dag.IsDSeparated(invitation, interest, []), "The invitation does not depend on interest.");
Check(!dag.IsDSeparated(invitation, interest, [followUp], out var trail), "The follow-up opens the trail.");
Same([invitation, answer, interest], trail!.Variables);
Same([answer, followUp], trail.OpeningRoute(trail.Colliders.Single()));
Check(dag.IsDSeparated(invitation, interest), "No conditioning set means the empty one.");
Check(dag.TryFindOpenTrail(invitation, interest, [followUp], out var found), "The follow-up opens a trail.");
Same(trail.Variables, found!.Variables);
Same(trail.Variables, dag.SimplePaths(invitation, interest, 2).Single());
Same(trail.Variables, dag.SimplePaths(invitation, interest, 2, CancellationToken.None).Single());
Console.WriteLine($"Opened by {Names(trail.OpeningRoute(answer))}");

// An unmeasured common cause leaves no valid choice. A cycle is not a graph of causes.
var hidden = new DagBuilder();
var cause = hidden.AddLatentVariable("u");
var treatment = hidden.AddObservedVariable("t");
var outcome = hidden.AddObservedVariable("y");
hidden.AddArrow(cause, treatment);
hidden.AddArrow(cause, outcome);
hidden.AddArrow(treatment, outcome);
var confounded = hidden.Build().TotalEffect(treatment, outcome);
Check(!confounded.HasAdjustmentSet(), "Nothing measured blocks the path through u.");
Same([AdjustmentCode.NoAdjustmentSet], confounded.FindAdjustmentSet().Report.Diagnostics.Select(d => d.Code));
hidden.AddArrow(outcome, cause);
Check(!hidden.TryBuild(out _, out var faults), "A cycle must not build.");
Same([DagFaultCode.Cycle], faults.Select(fault => fault.Code));
Console.WriteLine($"Refused {string.Join(", ", faults.Select(fault => fault.Code))}");

void Separated(DagVariable first, DagVariable second, DagVariable[] given, bool expected)
{
    var actual = graph.IsDSeparated(first, second, given);
    Check(actual == expected, $"{first.Id} and {second.Id} given {Names(given)}");
    Console.WriteLine($"{first.Id} and {second.Id} given {{{Names(given)}}} {(actual ? "separated" : "connected")}");
}

void Rejected(DagVariable[] adjustment, params (AdjustmentCode Code, DagVariable[] Path)[] expected)
{
    var check = question.CheckAdjustment(adjustment);
    Check(!check.Report.Passed && !check.HasFormula, $"{Names(adjustment)} must fail.");
    Same(expected.Select(item => item.Code), check.Report.Diagnostics.Select(d => d.Code));
    foreach (var (finding, item) in check.Report.Diagnostics.Zip(expected))
    {
        Same(item.Path, finding.Path);
    }

    Console.WriteLine(check.Report.ToString());
}

static string Names(IEnumerable<DagVariable> variables) => string.Join(", ", variables.Select(variable => variable.Id));

static void Same<T>(IEnumerable<T> expected, IEnumerable<T> actual) =>
    Check(expected.SequenceEqual(actual), $"Expected {string.Join(", ", expected)}, got {string.Join(", ", actual)}.");

static void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
