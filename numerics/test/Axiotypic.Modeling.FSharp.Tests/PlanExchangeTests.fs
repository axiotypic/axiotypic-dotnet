// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# half of a check that a plan saved in one language asks the same question in the other.
/// PlanExchangeTests.cs in the C# test project is the other half and describes the files.
module Axiotypic.Modeling.FSharp.Tests.PlanExchangeTests

open System
open System.Globalization
open System.IO
open Axiotypic.Modeling
open Axiotypic.Modeling.FSharp.Tests.AnalysisPlanTests
open Axiotypic.Modeling.FSharp.Tests.Exchange
open Xunit

/// The types, transforms and characters that the first plan does not have.
let private types () =
    let dose = Formula.Continuous<decimal>("dose", Center.Mean, Scale.SampleStandardDeviation)
    let weight = Formula.Continuous<float32>("weight", Center.At -0.1, Scale.By 1e-7)
    let site = Formula.Categorical<int64>("site", Coding.Sum(), [| 3L; -1L; Int64.MaxValue |])
    let blind = Formula.Categorical<bool>("blind", Coding.Treatment true, [| false; true |])
    let start = Profile.Empty.With("site", Int64.MaxValue).With("blind", false).With("weight", 0.1f)

    let formula =
        Formula
            .Binomial<int16, byte>("successes", "trials")
            .On(Formula.Interaction(site, dose) + dose + site + blind + weight)

    AnalysisPlan
        .Create("types β", formula)
        .WithUnit("dose", "µg/kg")
        .WithSample(SampleRule.RequireComplete "row")
        .WithEstimand(
            Estimand
                .LogOddsRatio("a \"quoted\" name", start.With("dose", 1.10m), start.With("dose", 0.1m))
                .AllowExtrapolation()
        )

let private plans () = [ "study.plan.json", plan effect; "types.plan.json", types () ]

let private bytes (plan: AnalysisPlan) =
    use stream = new MemoryStream()
    plan.Save stream
    stream.ToArray()

let private saveAll folder =
    // The two languages can run on machines with different settings.
    let culture = CultureInfo.CurrentCulture
    CultureInfo.CurrentCulture <- CultureInfo "fr-FR"

    try
        for name, plan in plans () do
            use file = File.Create(Path.Combine(folder, name))
            plan.Save file
    finally
        CultureInfo.CurrentCulture <- culture

[<Fact>]
let Save () =
    inFolder (fun folder _ ->
        saveAll folder
        Assert.Equal(2, Directory.GetFiles(folder).Length))

[<Fact>]
let Load () =
    inFolder (fun folder isShared ->
        if not isShared then saveAll folder

        for name, plan in plans () do
            let saved = File.ReadAllBytes(Path.Combine(folder, name))
            Assert.Equal<byte>(bytes plan, saved)
            Assert.Equal<byte>(saved, bytes (AnalysisPlan.Load(new MemoryStream(saved))))

        use file = File.OpenRead(Path.Combine(folder, "study.plan.json"))
        let loaded = AnalysisPlan.Load file

        for analysis in bindBoth loaded do
            let quantity = analysis.Resolve "B-A-at-12"
            Assert.Equal<float>([| 0.0; 0.0; 1.0; 0.0; 2.0; 0.0 |], quantity.Contrast.RowSpan(0).ToArray())
            Assert.Equal(5.0, quantity.UnitPriorVariance))

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("Axiotypic.Modeling.Tests", "Axiotypic.Modeling.FSharp.Tests")>]
[<InlineData("Axiotypic.Modeling.FSharp.Tests", "Axiotypic.Modeling.Tests")>]
let ``a plan saved in one language loads in a new process of the other`` (writer: string) (reader: string) =
    exchange "PlanExchangeTests" writer reader
