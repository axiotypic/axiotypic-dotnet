// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.FSharp.Tests.GraphTests

open Axiotypic.Causal
open Axiotypic.Content
open Xunit

[<Fact>]
let ``DAGitty keeps the graph roles and positions and locates an unsupported arrow`` () =
    let document =
        Dagitty.Read(
            "dag {\r\n bb=\"0,0,4,3\"\n X [e,pos=\"-.5,2\"] Y [o] U [latent] Z [adjusted]\r U -> {X Y}\n X -> Y [pos=\"3,4\"] }"
        )

    let graph = document.Graph
    let x = Assert.Single document.Treatments
    let y = Assert.Single document.Outcomes
    let u = graph.Variables[2]
    Assert.Equal<string>([| "X"; "Y"; "U"; "Z" |], graph.Variables |> Seq.map _.Id)
    Assert.Same(graph.Variables[3], Assert.Single document.Adjusted)
    Assert.True u.IsLatent
    Assert.Equal<DagVariable>([| u |], graph.Parents x)
    Assert.Equal<DagVariable>([| u; x |], graph.Parents y)
    let struct (left, top) = document.Positions[x]
    Assert.Equal(-0.5, left)
    Assert.Equal(2.0, top)
    Assert.Equal<int * int>([| 2, 2; 5, 10 |], document.Notes |> Seq.map (fun note -> note.Line, note.Column))

    Assert.Equal(
        "dag {\nX [exposure,pos=\"-.5,2\"]\nY [outcome]\nU [latent]\nZ [adjusted]\nX -> Y\nU -> X\nU -> Y\n}\n",
        document.Write()
    )

    Assert.Equal("dag {\nX\nY\nU [latent]\nZ\nX -> Y\nU -> X\nU -> Y\n}\n", Dagitty.Write graph)
    let fault = Assert.Throws<DagittyFormatException>(fun () -> Dagitty.Read "dag {\n X <-> Y }" |> ignore)
    Assert.Equal(2, fault.Line)
    Assert.Equal(4, fault.Column)

[<Fact>]
let ``F# can omit the out arguments of both ways to try DAGitty text`` () =
    let valid = "dag { X -> Y }"
    let invalid = "dag {\n X <-> Y }"
    Assert.Equal(2, (Dagitty.Parse valid).Graph.Variables.Count)

    match Dagitty.TryParse valid with
    | true, NonNull document -> Assert.Equal(2, document.Graph.Variables.Count)
    | _ -> Assert.Fail "The text must be valid."

    match Dagitty.TryParse null with
    | false, null -> ()
    | _ -> Assert.Fail "Null must be invalid."

    match Dagitty.TryParseWithFault valid with
    | true, NonNull document, null -> Assert.Equal(2, document.Graph.Variables.Count)
    | _ -> Assert.Fail "The text must be valid."

    match Dagitty.TryParseWithFault invalid with
    | false, null, NonNull fault ->
        Assert.Equal((2, 4), (fault.Line, fault.Column))
        Assert.Equal("Only directed arrows are supported.", fault.Reason)
    | _ -> Assert.Fail "The text must have a fault."

[<Fact>]
let ``An ID finds the handle that queries accept`` () =
    let graph = Dagitty.Read("dag { X -> Y }").Graph
    let x = graph.GetVariable "X"
    Assert.Same(graph.Variables[0], x)
    Assert.True(graph.CanReach(x, graph.GetVariable "Y"))

    match graph.TryGetVariable "Y" with
    | true, NonNull y -> Assert.Equal<DagVariable>([| x |], graph.Parents y)
    | _ -> Assert.Fail "Y must be found."

    let found, missing = graph.TryGetVariable "x"
    Assert.False found
    Assert.Null missing

    Assert.Throws<System.Collections.Generic.KeyNotFoundException>(fun () -> graph.GetVariable "Z" |> ignore) |> ignore

[<Fact>]
let ``The arrows of a graph and of a finding have named ends`` () =
    let builder = DagBuilder()
    let prior = builder.AddObservedVariable "prior"
    let tutoring = builder.AddObservedVariable "tutoring"
    let passed = builder.AddObservedVariable "passed"
    builder.AddArrow(prior, tutoring)
    builder.AddArrow(tutoring, passed)
    builder.AddArrow(prior, passed)
    let graph = builder.Build()
    let ends (arrows: DagArrow seq) = [ for arrow in arrows -> arrow.From.Id, arrow.To.Id ]

    Assert.Equal<string * string>([ "prior", "tutoring"; "tutoring", "passed"; "prior", "passed" ], ends graph.Arrows)

    let finding = Assert.Single(graph.TotalEffect(tutoring, passed).CheckAdjustment([||]).Report.Diagnostics)
    Assert.Equal("prior", finding.Arrows[0].From.Id)
    Assert.Equal<string * string>([ "prior", "tutoring"; "prior", "passed" ], ends finding.Arrows)
    Assert.True((finding.Arrows[0] = graph.Arrows[0]))

    let direct = DagBuilder()
    let t = direct.AddObservedVariable "T"
    let y = direct.AddObservedVariable "Y"
    direct.AddArrow(t, y)
    let rejected = direct.Build().TotalEffect(t, y).CheckFrontDoor [||]
    Assert.Equal<string * string>([ "T", "Y" ], ends (Assert.Single rejected.Report.Diagnostics).Arrows)

[<Fact>]
let ``A conditioned descendant opens the trail through a latent collider`` () =
    let builder = DagBuilder()
    let a = builder.AddObservedVariable "A"
    let b = builder.AddObservedVariable "B"
    let c = builder.AddLatentVariable "C"
    let d = builder.AddObservedVariable "D"
    builder.AddArrow(a, c)
    builder.AddArrow(b, c)
    builder.AddArrow(c, d)
    let graph = builder.Build()

    Assert.Equal<DagVariable>([| a; b; c; d |], graph.TopologicalOrder)
    Assert.Equal<DagVariable>([| a; b |], graph.Parents c)
    Assert.Equal<DagVariable>([| d |], graph.Children c)
    Assert.Equal<DagVariable>([| c; a; b |], graph.Ancestors d)
    Assert.Equal<DagVariable>([| c; d |], graph.Descendants a)
    Assert.True(graph.CanReach(a, d))
    Assert.True(graph.IsDSeparated(a, b, [||]))

    let mutable trail: OpenTrail | null = null
    Assert.False(graph.IsDSeparated(a, b, [| d |], &trail))
    let witness = nonNull trail
    Assert.Equal<DagVariable>([| a; c; b |], witness.Variables)
    Assert.Equal<DagVariable>([| c |], witness.Colliders)
    Assert.Equal<DagVariable>([| c; d |], witness.OpeningRoute c)
    Assert.Equal<DagVariable>(witness.Variables, graph.SimplePaths(a, b, 1) |> Seq.exactlyOne)

[<Fact>]
let ``Independence queries work with and without a conditioning set`` () =
    let graph = Dagitty.Read("dag { A -> C B -> C C -> D }").Graph
    let a, b = graph.GetVariable "A", graph.GetVariable "B"
    let c, d = graph.GetVariable "C", graph.GetVariable "D"
    Assert.True(graph.IsDSeparated(a, b))
    Assert.Equal(graph.IsDSeparated(a, b, []), graph.IsDSeparated(a, b))
    Assert.False(graph.IsDSeparated(a, d))

    match graph.TryFindOpenTrail(a, b, [ d ]) with
    | true, NonNull trail ->
        Assert.Equal<DagVariable>([| a; c; b |], trail.Variables)
        Assert.Equal<DagVariable>([| c; d |], trail.OpeningRoute c)
    | _ -> Assert.Fail "Conditioning on D must open the trail."

    let found, missing = graph.TryFindOpenTrail(a, b, [])
    Assert.False found
    Assert.Null missing

[<Fact>]
let ``A caller can cancel a path search and keep the paths it has`` () =
    let graph = Dagitty.Read("dag { A -> B A -> C B -> C }").Graph
    let a, b, c = graph.GetVariable "A", graph.GetVariable "B", graph.GetVariable "C"
    use source = new System.Threading.CancellationTokenSource()
    let paths = ResizeArray<DagVariable seq>()

    let error =
        Assert.Throws<System.OperationCanceledException>(fun () ->
            for path in graph.SimplePaths(a, c, limit = 10, cancellationToken = source.Token) do
                paths.Add path
                source.Cancel())

    Assert.Equal(source.Token, error.CancellationToken)
    Assert.Equal<DagVariable>([| a; b; c |], Assert.Single paths)
    Assert.Equal(2, graph.SimplePaths(a, c, 10) |> Seq.length)

[<Fact>]
let ``A causal path differs from an open trail and from an adjustment set`` () =
    let question (text: string) =
        let graph = Dagitty.Read(text).Graph
        graph.TotalEffect(graph.GetVariable "T", graph.GetVariable "Y")

    let backDoor = question "dag { Z -> T Z -> Y }"
    Assert.False backDoor.HasCausalPath
    Assert.False(backDoor.Graph.IsDSeparated(backDoor.Treatment, backDoor.Outcome))

    let confounded = question "dag { U [latent] U -> T U -> Y T -> Y }"
    Assert.True confounded.HasCausalPath
    Assert.False(confounded.HasAdjustmentSet())

[<Fact>]
let ``Arrows added in a loop need no ignore`` () =
    let builder = DagBuilder()
    let variables = [| for id in [ "A"; "B"; "C" ] -> builder.AddObservedVariable id |]

    for cause, effect in Array.pairwise variables do
        builder.AddArrow(cause, effect)

    let arrows = builder.Build().Arrows |> Seq.map string
    Assert.Equal<string>([| "A -> B"; "B -> C" |], arrows)

[<Fact>]
let ``Both build methods report the same faults and the builder can recover`` () =
    let builder = DagBuilder()
    let earlier = builder.AddObservedVariable("A", System.Nullable 1)
    let later = builder.AddObservedVariable("a", System.Nullable 2)
    builder.AddArrow(earlier, later)
    let original = builder.Build()
    builder.AddArrow(later, earlier)

    let success, graph, faults = builder.TryBuild()
    Assert.False success
    Assert.Null graph
    let error = Assert.Throws<DagBuildException>(fun () -> builder.Build() |> ignore)
    let codes (items: DagFault seq) = items |> Seq.map _.Code |> Seq.toArray
    Assert.Equal<DagFaultCode>([| DagFaultCode.TimeOrder; DagFaultCode.Cycle |], codes faults)
    Assert.Equal<DagFaultCode>(codes faults, codes error.Faults)
    builder.DiscardChanges()
    Assert.Equal<DagVariable>(original.TopologicalOrder, builder.Build().TopologicalOrder)

[<Fact>]
let ``Prior attainment suffices for the total effect of tutoring`` () =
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
    let dag = builder.Build()

    let question = dag.TotalEffect(tutoring, passed)
    let choices = question.MinimalAdjustmentSets(maxResults = 1)
    let token = TestContext.Current.CancellationToken
    let cancellable = question.MinimalAdjustmentSets(maxResults = 1, cancellationToken = token)
    let check = question.CheckAdjustment [| prior |]
    Assert.True question.IsSupported
    Assert.True(question.HasAdjustmentSet())
    Assert.True choices.IsComplete
    Assert.True choices.HasAdjustmentSet
    Assert.True check.Report.Passed
    Assert.Equal<DagVariable>([| prior |], (nonNull check.Formula).Variables)
    Assert.Equal<DagVariable>([| prior |], (Assert.Single choices.Sets).Variables)
    Assert.Equal<DagVariable>([| prior |], (Assert.Single cancellable.Sets).Variables)
    Assert.True cancellable.IsComplete

    let canceled = System.Threading.CancellationToken(true)

    let error =
        Assert.Throws<System.OperationCanceledException>(fun () ->
            question.MinimalAdjustmentSets(0, canceled) |> ignore)

    Assert.Equal(canceled, error.CancellationToken)
    Assert.Equal<DagVariable>([| prior |], (nonNull (question.FindAdjustmentSet().Formula)).Variables)
    Assert.Equal<DagVariable>([| prior |], (nonNull (question.OptimalAdjustmentSet().Formula)).Variables)

    let selection = question.CheckAdjustment [| prior; reply |]
    Assert.Null selection.Formula
    Assert.False selection.HasFormula
    Assert.False selection.Report.Passed

    Assert.Equal<AdjustmentCode>(
        [| AdjustmentCode.OutcomeDescendant; AdjustmentCode.OpenedCollider |],
        selection.Report.Diagnostics |> Seq.map _.Code
    )

[<Fact>]
let ``A formula tells an unavailable optimal set from an empty set that passes`` () =
    let describe (check: AdjustmentCheck) =
        match check.Formula with
        | null when check.Report.Passed -> "unavailable"
        | null -> "rejected"
        | formula -> $"{formula.Variables.Count} variables"

    let builder = DagBuilder()
    let t = builder.AddObservedVariable "T"
    let d = builder.AddObservedVariable "D"
    let y = builder.AddObservedVariable "Y"
    builder.AddArrow(y, d)
    builder.AddArrow(d, t)
    let question = builder.Build().TotalEffect(t, y)
    let direct = DagBuilder()
    let cause = direct.AddObservedVariable "T"
    let effect = direct.AddObservedVariable "Y"
    direct.AddArrow(cause, effect)
    let accepted = direct.Build().TotalEffect(cause, effect).OptimalAdjustmentSet()

    Assert.False(question.OptimalAdjustmentSet().HasFormula)
    Assert.True accepted.HasFormula
    Assert.Equal("unavailable", describe (question.OptimalAdjustmentSet()))
    Assert.Equal("rejected", describe (question.CheckAdjustment [||]))
    Assert.Equal("0 variables", describe accepted)

[<Fact>]
let ``A front-door formula can exist when no adjustment set works`` () =
    let builder = DagBuilder()
    let t = builder.AddObservedVariable "T"
    let m = builder.AddObservedVariable "M"
    let y = builder.AddObservedVariable "Y"
    let u = builder.AddLatentVariable "U"
    builder.AddArrow(t, m)
    builder.AddArrow(m, y)
    builder.AddArrow(u, t)
    builder.AddArrow(u, y)
    let dag = builder.Build()
    let question = dag.TotalEffect(t, y)
    let check = question.CheckFrontDoor [| m |]
    let found = question.FindFrontDoorSet()

    Assert.False(question.HasAdjustmentSet())
    Assert.True check.Report.Passed
    Assert.Equal("Front-door criterion", found.Rule)
    Assert.Equal<DagVariable>([| m |], (nonNull found.Formula).Variables)
    Assert.Equal((nonNull check.Formula).Expression, (nonNull found.Formula).Expression)
    Assert.NotEmpty((nonNull found.Formula).SupportRequirement)

    let v = builder.AddLatentVariable "V"
    builder.AddArrow(v, t)
    builder.AddArrow(v, m)
    let confounded = builder.Build().TotalEffect(t, y)
    let rejected = confounded.CheckFrontDoor [| m |]
    Assert.True found.HasFormula
    Assert.Null rejected.Formula
    Assert.False rejected.HasFormula
    Assert.Equal<FrontDoorCode>(
        [| FrontDoorCode.TreatmentBackDoor; FrontDoorCode.OutcomeBackDoor |],
        rejected.Report.Diagnostics |> Seq.map _.Code
    )
    Assert.Equal<DagVariable>([| m; v; t; u; y |], rejected.Report.Diagnostics[1].Path)
    Assert.Equal(FrontDoorCode.NoFrontDoorSet, (Assert.Single(confounded.FindFrontDoorSet().Report.Diagnostics)).Code)

[<Fact>]
let ``The tutoring graph implies three independencies`` () =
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
    let dag = builder.Build()

    let token = TestContext.Current.CancellationToken
    let statements (report: IndependenceReport) =
        [ for statement in report.Statements -> statement.First, statement.Second, List.ofSeq statement.Given ]

    let expected =
        [ prior, practice, [ tutoring ]; prior, reply, [ tutoring; passed ]; practice, reply, [ tutoring; passed ] ]

    let all = dag.ImpliedIndependencies 3
    Assert.True all.IsComplete
    Assert.True((expected = statements all))

    let cut = dag.ImpliedIndependencies(maxResults = 2, cancellationToken = token)
    Assert.False cut.IsComplete
    Assert.True((List.take 2 expected = statements cut))

    Assert.StartsWith(
        "The graph implies an independence for 3 pairs of observed variables.\n\n- prior and ",
        string all
    )
    Assert.Contains("\n- `prior` and `practice` given `tutoring`\n", MarkdownContentWriter.Render all)

    let canceled = System.Threading.CancellationToken(true)

    let error =
        Assert.Throws<System.OperationCanceledException>(fun () -> dag.ImpliedIndependencies(3, canceled) |> ignore)

    Assert.Equal(canceled, error.CancellationToken)

[<Fact>]
let ``A graph and a report print as text and Markdown`` () =
    let builder = DagBuilder()
    let skill = builder.AddLatentVariable "skill"
    let score = builder.AddObservedVariable "score"
    builder.AddArrow(skill, score)
    let dag = builder.Build()
    let report = dag.TotalEffect(skill, score).Report

    Assert.Equal("- skill (latent) -> score\n", string dag)
    Assert.StartsWith("Failed. The report has 1 failure.\n\nWarning: LatentEndpoint: ", string report)
    Assert.StartsWith("```mermaid\n", MarkdownContentWriter.Render dag)
    Assert.StartsWith("Failed. The report has 1 failure.\n\n> **Warning:** ", MarkdownContentWriter.Render report)
