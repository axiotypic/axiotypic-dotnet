// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open System.Threading
open Axiotypic.Causal

let check condition (message: string) = if not condition then failwith message

let names (variables: DagVariable seq) = String.Join(", ", variables |> Seq.map _.Id)

let same (expected: DagVariable seq) (actual: DagVariable seq) =
    check (Seq.toArray expected = Seq.toArray actual) ("Expected " + names expected + ", got " + names actual)

// Prior attainment affects tutoring and the result. Practice carries part of the effect. Both affect who replies.
let builder = DagBuilder()
let prior = builder.AddObservedVariable "prior"
let tutoring = builder.AddObservedVariable "tutoring"
let practice = builder.AddObservedVariable "practice"
let passed = builder.AddObservedVariable "passed"
let reply = builder.AddObservedVariable "reply"

builder.AddArrow(prior, tutoring)
builder.AddArrow(prior, passed)
builder.AddArrow(tutoring, practice)
builder.AddArrow(practice, passed)
builder.AddArrow(tutoring, passed)
builder.AddArrow(tutoring, reply)
builder.AddArrow(passed, reply)
let graph = builder.Build()

Console.WriteLine(graph.ToString())

let separated (first: DagVariable) (second: DagVariable) (given: DagVariable array) expected =
    let actual = graph.IsDSeparated(first, second, given)
    let pair = first.Id + " and " + second.Id + " given {" + names given + "}"
    check (actual = expected) pair
    Console.WriteLine(pair + (if actual then " separated" else " connected"))

// These answers match dagitty. See ReferenceValues/graphs.json in the tests of Axiotypic.Causal.
separated prior practice [||] false
separated prior practice [| tutoring |] true
separated prior reply [| tutoring |] false
separated prior reply [| tutoring; passed |] true

let question = graph.TotalEffect(tutoring, passed)
check question.HasCausalPath "Tutoring can affect the result."
let minimal = question.MinimalAdjustmentSets 1
check (minimal.IsComplete && minimal.HasAdjustmentSet) "The search finds every set."
same [ prior ] (Seq.exactlyOne minimal.Sets).Variables
same [ prior ] (nonNull (question.OptimalAdjustmentSet().Formula)).Variables

// Only prior attainment on its own is valid. The report names the reason and the path for each other choice.
let accepted = question.CheckAdjustment [| prior |]
check (accepted.Report.Passed && accepted.HasFormula) "Prior attainment is a valid choice."

let rejected (adjustment: DagVariable array) (codes: AdjustmentCode array) (paths: DagVariable array array) =
    let result = question.CheckAdjustment adjustment
    let findings = Seq.toArray result.Report.Diagnostics
    check (not result.Report.Passed && not result.HasFormula) (names adjustment + " must fail.")
    check (Array.map (fun (d: AdjustmentDiagnostic) -> d.Code) findings = codes) (result.Report.ToString())
    Array.iter2 (fun (d: AdjustmentDiagnostic) path -> same path d.Path) findings paths
    Console.WriteLine(result.Report.ToString())

rejected [||] [| AdjustmentCode.OpenBackDoor |] [| [| tutoring; prior; passed |] |]
rejected [| prior; practice |] [| AdjustmentCode.BlockedCausalPath |] [| [| tutoring; practice; passed |] |]

rejected
    [| prior; reply |]
    [| AdjustmentCode.OutcomeDescendant; AdjustmentCode.OpenedCollider |]
    [| [| passed; reply |]; [| tutoring; reply; passed |] |]

// The invitation and an unmeasured interest meet at the reply. Conditioning on its descendant opens the trail.
let letters = DagBuilder()
let invitation = letters.AddObservedVariable "invitation"
let interest = letters.AddLatentVariable "interest"
let answer = letters.AddObservedVariable "reply"
let followUp = letters.AddObservedVariable "follow-up"
letters.AddArrow(invitation, answer)
letters.AddArrow(interest, answer)
letters.AddArrow(answer, followUp)
let dag = letters.Build()
let mutable trail: OpenTrail | null = null
check (dag.IsDSeparated(invitation, interest, [||])) "The invitation does not depend on interest."
check (not (dag.IsDSeparated(invitation, interest, [| followUp |], &trail))) "The follow-up opens the trail."
let witness = nonNull trail
same [ invitation; answer; interest ] witness.Variables
same [ answer; followUp ] (witness.OpeningRoute(Seq.exactlyOne witness.Colliders))
check (dag.IsDSeparated(invitation, interest)) "No conditioning set means the empty one."

match dag.TryFindOpenTrail(invitation, interest, [| followUp |]) with
| true, NonNull found -> same witness.Variables found.Variables
| _ -> failwith "The follow-up opens a trail."

same witness.Variables (Seq.exactlyOne (dag.SimplePaths(invitation, interest, 2)))
same witness.Variables (Seq.exactlyOne (dag.SimplePaths(invitation, interest, 2, CancellationToken.None)))
Console.WriteLine("Opened by " + names (witness.OpeningRoute answer))

// A cycle is not a graph of causes.
letters.AddArrow(followUp, invitation)
let built, _, faults = letters.TryBuild()
check (not built && (Seq.exactlyOne faults).Code = DagFaultCode.Cycle) "A cycle must not build."
Console.WriteLine "Refused a cycle"
