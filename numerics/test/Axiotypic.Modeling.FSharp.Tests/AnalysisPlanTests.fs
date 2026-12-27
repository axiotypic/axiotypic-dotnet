// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The use of an analysis plan from F#, and the F# half of a check that a plan saved in one language binds in the same way
/// in the other. PlanExchangeTests.cs in the C# test project is the other half.
module Axiotypic.Modeling.FSharp.Tests.AnalysisPlanTests

open System
open System.IO
open Axiotypic.Modeling
open Axiotypic.Numerics
open Xunit

[<Literal>]
let private FolderVariable = "AXIOTYPIC_PLAN_EXCHANGE"

/// The plan in docs/statistical-replication.md.
let private createPlan () =
    let age = Formula.Continuous<float>("age", Center.At 10.0)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let at12 = Profile.Empty.With("age", 12.0)

    AnalysisPlan
        .Create("task-success-v1", Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")))

let private frame prefix (groups: string) ages (successes: int array) trials =
    let frame = DataFrame()
    let rows =
        [|
            for group in groups do
                for age in ages -> string group, age
        |]
    frame.Add(Series.Create(Array.init rows.Length (fun row -> $"{prefix}{row + 1}"), name = "cell"))
    frame.Add(Series.Create(Array.map snd rows, name = "age"))
    frame.Add(Series.Create(Array.map fst rows, name = "group"))
    frame.Add(Series.Create(successes, name = "successes"))
    frame.Add(Series.Create(Array.create rows.Length trials, name = "trials"))
    frame

let private request seed ages trials =
    RunRequest.Original(seed).WithExpectedGrid(BinomialGrid.Create([| "A"; "B"; "C" |], ages, trials))

let private studies () =
    let create name prefix groups ages successes trials seed =
        StudyData.FromFrame(name, "v1", frame prefix groups ages successes trials).WithUnit("age", "year"),
        request seed ages trials

    [
        create "original" "o" "ABC" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10 4101UL
        create "replication" "r" "CBA" [| 10.0; 12.0; 14.0 |] [| 9; 13; 16; 11; 14; 17; 6; 9; 12 |] 20 9203UL
    ]

/// The design and then the weights of the estimand, for each study. The C# half writes the same bytes.
let private bits (plan: AnalysisPlan) =
    [|
        for data, request in studies () do
            let bound = plan.Bind(data, request)
            let design = bound.Specification.Design

            for row in 0 .. design.RowCount - 1 do
                for value in design.RowSpan(row).ToArray() do
                    yield! BitConverter.GetBytes value

            for value in bound.Resolve("B-A-at-12").Contrast.RowSpan(0).ToArray() do
                yield! BitConverter.GetBytes value
    |]

let private save (plan: AnalysisPlan) =
    use stream = new MemoryStream()
    plan.Save stream
    stream.ToArray()

[<Fact>]
let ``A plan written in FSharp has the documented text`` () =
    let expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "study.plan.json"))
    Assert.Equal(expected.ReplaceLineEndings "\n", Text.Encoding.UTF8.GetString(save (createPlan ())))

[<Fact>]
let ``Issues can be matched by code`` () =
    let data, request = List.head (studies ())
    let changed = StudyData.FromFrame("original", "v2", frame "o" "ABC" [| 8.0; 10.0 |] [| 2; 3; 3; 5; 4; 6 |] 10)
    let check = createPlan().Check(changed.WithUnit("age", "year"), request)
    Assert.False check.IsValid

    let missing =
        [
            for issue in check.Issues do
                match issue.Code with
                | RunIssueCode.MissingCell -> issue.Message
                | code -> failwith $"unexpected {code}"
        ]

    Assert.Equal<string list>(
        [
            "No row has 'group' = 'A' and 'age' = 12."
            "No row has 'group' = 'B' and 'age' = 12."
            "No row has 'group' = 'C' and 'age' = 12."
        ],
        missing
    )

    Assert.Empty(createPlan().Check(data, request).Issues)

[<Fact>]
let ``An optional property has no value until the plan sets it`` () =
    let age = Formula.Continuous<float>("age", Center.At 10.0)
    let plan = AnalysisPlan.Create("p", Formula.Binomial("successes", "trials").On(Formula.Intercept + age))
    Assert.True((Option.ofObj plan.Sample).IsNone)
    let found, value = Profile.Empty.With("age", 12.0).TryGetValue<float> "age"
    Assert.True found
    Assert.Equal(12.0, value)

[<Fact>]
let ``A fixed center gives an estimand the same prior in each study`` () =
    for data, request in studies () do
        let effect = createPlan().Bind(data, request).Resolve "B-A-at-12"
        Assert.Equal(5.0, effect.UnitPriorVariance)

let private inFolder test =
    match Option.ofObj (Environment.GetEnvironmentVariable FolderVariable) with
    | Some folder -> test folder true
    | None ->
        let folder = Directory.CreateTempSubdirectory "axiotypic-plan-"

        try
            test folder.FullName false
        finally
            folder.Delete true

let private saveAll folder =
    let plan = createPlan ()
    File.WriteAllBytes(Path.Combine(folder, "study.plan.json"), save plan)
    File.WriteAllBytes(Path.Combine(folder, "study.bits"), bits plan)

[<Fact>]
let Save () = inFolder (fun folder _ -> saveAll folder)

[<Fact>]
let Load () =
    inFolder (fun folder isShared ->
        if not isShared then saveAll folder
        let bytes = File.ReadAllBytes(Path.Combine(folder, "study.plan.json"))
        use stream = new MemoryStream(bytes)
        let plan = AnalysisPlan.Load stream
        // The same plan has the same bytes, whichever language wrote it.
        Assert.Equal<byte>(bytes, save plan)
        Assert.Equal<byte>(bytes, save (createPlan ()))
        Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, "study.bits")), bits plan))

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("Axiotypic.Modeling.Tests", "PlanExchangeTests", "Axiotypic.Modeling.FSharp.Tests", "AnalysisPlanTests")>]
[<InlineData("Axiotypic.Modeling.FSharp.Tests", "AnalysisPlanTests", "Axiotypic.Modeling.Tests", "PlanExchangeTests")>]
let ``a plan saved in one language binds in a new process of the other`` writer writerClass reader readerClass =
    task {
        let folder = Directory.CreateTempSubdirectory "axiotypic-plan-"

        try
            do! ExchangeProcess.run writer (writerClass + ".Save") FolderVariable folder.FullName
            Assert.Equal(2, folder.GetFiles().Length)
            do! ExchangeProcess.run reader (readerClass + ".Load") FolderVariable folder.FullName
        finally
            folder.Delete true
    }
