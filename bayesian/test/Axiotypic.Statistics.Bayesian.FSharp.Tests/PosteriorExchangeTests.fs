// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# half of a check that draws saved in one language give the same results in the other.
/// PosteriorExchangeTests.cs in the C# test project is the other half and describes the files.
module Axiotypic.Statistics.Bayesian.FSharp.Tests.PosteriorExchangeTests

open System
open System.Diagnostics
open System.IO
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Regression
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.GaussianProcesses
open Xunit
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

[<Literal>]
let private FolderVariable = "AXIOTYPIC_POSTERIOR_EXCHANGE"

let internal sharedFolder () = Option.ofObj (Environment.GetEnvironmentVariable FolderVariable)

let private inTemporaryFolder test =
    let folder = Directory.CreateTempSubdirectory "axiotypic-posterior-"

    try
        test folder.FullName
    finally
        folder.Delete true

let internal inFolder test =
    match sharedFolder () with
    | Some folder -> test folder
    | None -> inTemporaryFolder test

let private bits (draws: DrawSet) =
    let values =
        draws.Variables
        |> Seq.collect (fun variable -> Seq.init variable.Length (fun element -> variable.Draws element))
        |> Array.concat

    let intervals =
        draws.Variables
        |> Seq.collect (fun variable ->
            let interval = variable.ShortestInterval(0.5, 0)
            [| interval.Lower; interval.Upper; interval.CoveredMass |])
        |> Seq.toArray

    Array.concat [ draws.Weights(); values; intervals ] |> Array.collect (fun value -> BitConverter.GetBytes value)

/// The draws, then an update, a selection and a simulation from them. The C# half does the same steps.
let private results (draws: ParameterDraws) =
    let first = draws.Variables[0].Name
    let updated = draws.Reweight(fun draw -> 0.1 * draw[first])
    let batch = updated.BeginUpdate()
    batch.Outcome("next", Normal(batch.Fitted first, 1.), 1)
    Array.concat [ bits draws; bits updated; bits (updated.Resample()); bits (batch.Simulate(updated, 71UL)) ]

let private scores (draws: Posterior) =
    let score = draws.LogLikelihood("y").Loo()
    Array.append (BitConverter.GetBytes score.Elpd) (BitConverter.GetBytes score.EffectiveParameters)

let private predictCurve (model: Model) (draws: ParameterDraws) =
    let query = ReadOnlySpan [| 0.25; 3. |]
    Array.append (results draws) (bits (model.PredictGaussianProcess("y", draws, query, seed = Nullable 5UL)))

/// The training rows from the model, then new rows in another order and without one of the schools.
let private predictSchools (model: Model) (draws: ParameterDraws) =
    let schema = nonNull draws["beta"].Schema
    let rows = DataFrame()
    rows.Add(Series.Create([| 2.; -1.; 0.5 |], name = "age"))
    let design = schema.Transform rows
    let effect = draws["school.slope.effect"]
    let varying = (nonNull effect.EffectSchema).Transform rows
    let dimension = nonNull draws["school.intercept.effect"].Dimension
    let schools = (nonNull dimension.Groups :?> GroupIndex<string>).Map(ReadOnlySpan [| "B"; "C"; "B" |])
    let batch = draws.BeginUpdate()
    let slope = byRow schools (batch.Fitted "school.slope.effect")

    let eta =
        Functions.Dot(design, batch.FittedCoefficients "beta")
        + byRow schools (batch.Fitted "school.intercept.effect")
        + slope * designColumn varying (nonNull effect.EffectColumn)

    batch.Deterministic("eta", eta) |> ignore
    Array.concat
        [
            bits (model.PredictExpectedResponse draws)
            bits (model.Simulate(draws, 71UL))
            bits (batch.PredictExpectedResponse draws)
        ]

/// The average for each row, then its value in every draw, then the limits of an 80% interval.
let private means (predictor: RegressionPredictor) =
    let rows =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| 2.; -1.; 0.5 |], name = "age"),
            ReadOnlySeries.Create([| "B"; "C"; "B" |], name = "school")
        )

    let draws = predictor.PredictDraws rows

    let intervals = predictor.PredictIntervals(rows, level = 0.8)

    Array.concat
        [
            predictor.Predict rows
            draws.Row(0).ToArray()
            draws.Row(1).ToArray()
            draws.Row(2).ToArray()
            intervals.Lower.ToArray()
            intervals.Upper.ToArray()
        ]
    |> Array.collect (fun value -> BitConverter.GetBytes value)

/// The curve from the model, from the coefficients alone, and in an update.
let private predictTrend (model: Model) (draws: ParameterDraws) =
    let batch = draws.BeginUpdate()
    batch.Deterministic("rebuilt", batch.FittedCurve("trend", [| 4.5; -2.; 4.5 |]).Values) |> ignore

    Array.concat
        [
            results draws
            bits (model.PredictExpectedResponse draws)
            bits (draws.PredictCurve("trend", [| 0.25; 3. |]))
            bits (batch.PredictExpectedResponse draws)
        ]

/// The reader declares each model again. It shares no objects with the one that made the draws.
let private declareProcess () =
    let model = Model()

    model.ObserveGaussianProcess(
        "y",
        [| -1.; 0.; 0.5; 2. |],
        [| 0.2; -0.3; 0.1; 0.8 |],
        model.Parameter("length", HalfNormal(1.)),
        model.Parameter("variance", HalfNormal(1.)),
        model.Parameter("noise", HalfNormal(0.5))
    )

    model

let private declareSchools () =
    let age = Series.Create([| -1.; -1.; 0.; 1.; 1.; 0. |], name = "age")

    let school =
        Series.Create(
            [| "B"; "A"; "C"; "B"; "C"; "A" |],
            name = "school",
            categories = CategorySet<string>([ "C"; "A"; "B" ], ordered = true)
        )

    let line = Intercept + Effect age

    let spec = Binomial(Series.Create([| 3; 4; 5; 7; 8; 5 |], name = "successes"), 10).On(line + Varying(line, school))

    let prior = GaussianGroupPrior.Correlated([| HalfNormal 1.; HalfNormal 0.5 |], CorrelationPrior.Lkj 2.)

    build (
        bayes {
            let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
            let! effects = groupEffects "school" spec.Varying[0] prior
            do! observeMixed "successes" spec beta [| effects |]
        }
    )

let private declareTrend () =
    build (
        bayes {
            let! height = parameter "height" (HalfNormal 1.)
            let! length = parameter "length" (LogNormal(Expr.FromDouble 0., 0.25))
            let basis = HilbertSpaceBasis(center = 1., halfWidth = 4., count = 9)
            let! trend = approximateGaussianProcess "trend" [| 2.; 0.; 2.; -1. |] basis length (height * height)
            do! observeValues "y" (Normal(trend.Values, 0.5)) [| 0.8; -0.3; 0.6; 0.2 |]
            let! _ = deterministic "grid" (trend.At [| 0.25; 3. |])
            return ()
        }
    )

let private fit (model: Model) = model.Sample(NutsOptions(7UL, Chains = 2, Warmup = 30, Draws = 20))

let private populationPlan () =
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B" |])
    let target =
        PopulationTarget.Create(
            "rate",
            "Census 2025",
            "visit",
            PopulationPrediction.ProbabilityPerTrial,
            PopulationCell(Profile.Empty.With("group", "A"), 1),
            PopulationCell(Profile.Empty.With("group", "B"), 3)
        )

    AnalysisPlan
        .Create("visits", Formula.Binomial("successes", "trials").On(Formula.Intercept + group))
        .WithSample(SampleRule.RequireComplete "cell")
        .WithPopulation(target)

let private checkPopulation folder =
    let bytes = File.ReadAllBytes(Path.Combine(folder, "population.plan.json"))
    use stream = new MemoryStream(bytes)
    let plan = AnalysisPlan.Load stream
    use expected = new MemoryStream()
    (populationPlan ()).Save expected
    Assert.Equal<byte>(expected.ToArray(), bytes)

    // This study has a different mix of trials from the C# study. The target is the same.
    let frame = DataFrame()
    frame.Add(Series.Create([| "a"; "b" |], name = "cell"))
    frame.Add(Series.Create([| "A"; "B" |], name = "group"))
    frame.Add(Series.Create([| 2; 8 |], name = "successes"))
    frame.Add(Series.Create([| 10; 10 |], name = "trials"))
    let population = plan.Bind(StudyData.FromFrame("first", "v1", frame), RunRequest.Original 1UL).Population |> nonNull
    let fit = GeneralizedLinearModel.FitBinomial(population.Specification, 50, 1e-10).GetFitOrThrow()
    Assert.Equal(0.65, (fit.EstimatePopulation population).Estimate, 1e-9)

    let model = Model()
    model.Parameter("x", Normal(0., 1.)) |> ignore
    let prior = model.SamplePrior(2, seed = 1UL)
    let x = prior["x"].Draws()
    let next = prior.Reweight((fun draw -> if draw.Draw = 0 then log 3. else 0.), smooth = false).BeginUpdate()
    let index = (next.Fitted "x" - x[0]) / (x[1] - x[0])
    let logits = (1. - 2. * index) * Expr.Constant(ReadOnlySpan<float> [| -log 4.; log 4. |])
    next.Deterministic("rate", population.PopulationMeanFromLogits logits) |> ignore
    let rate = next.Update().["rate"]
    let draws = rate.Draws()
    Assert.Equal(0.65, draws[0], 1e-12)
    Assert.Equal(0.35, draws[1], 1e-12)
    Assert.Equal(0.575, rate.Summary().Mean, 1e-12)

let private saveAll folder =
    ReplicationTests.savePrecision folder
    using (File.Create(Path.Combine(folder, "population.plan.json"))) (fun file -> (populationPlan ()).Save file)

    let save name (results: 'Draws -> byte array) (draws: 'Draws :> ParameterDraws) =
        using (File.Create(Path.Combine(folder, name + ".posterior"))) draws.Save
        File.WriteAllBytes(Path.Combine(folder, name + ".bits"), results draws)

    let model = declareProcess ()
    let processFit = fit model
    save "process" (predictCurve model) processFit
    save "scored" scores (processFit.WithLogLikelihoods(model.LogLikelihood(processFit, "y")))
    save "prior" results (model.SamplePrior(30, 4UL))

    // One draw has no weight, so it has no value for the new parameter.
    let weighted =
        processFit.Reweight(fun draw ->
            if draw.Chain = 0 && draw.Draw = 0 then Double.NegativeInfinity else draw["length"])

    let batch = weighted.BeginUpdate()
    batch.RetainAll()
    let added = batch.Parameter("added", Normal(Expr.FromDouble 0., batch.Fitted "length"))
    batch.Observe("z", Normal(added, 1.), [| 0.3 |])
    let updated = batch.Update 2
    save "weighted" results updated
    save "moved" results (batch.ResampleAndMove(updated, 1, 0.2))

    let imported =
        using
            (File.OpenRead(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "netmc", "weighted.json")))
            (fun file -> ImportedPosterior.FromNetMC(file, PhiloxStreams.Scheme))

    save "imported" results imported
    save "continued" results (imported.Reweight(fun draw -> draw["p"]))

    let schools = declareSchools ()
    let schoolDraws = fit schools
    save "hierarchical" (predictSchools schools) schoolDraws
    let predictor = schools.Compile().ToPredictor(schoolDraws, "successes")
    File.WriteAllBytes(Path.Combine(folder, "schools.means"), means predictor)
    using (File.Create(Path.Combine(folder, "schools.predictor"))) (fun file -> predictor.Save file)
    let trend = declareTrend ()
    save "trend" (predictTrend trend) (fit trend)

let private check<'Draws when 'Draws :> ParameterDraws> folder name results =
    use file = File.OpenRead(Path.Combine(folder, name + ".posterior"))
    let draws = ParameterDraws.Load<'Draws> file
    Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), results draws)

[<Fact>]
let Save () =
    inFolder (fun folder ->
        saveAll folder
        Assert.Equal(27, Directory.GetFiles(folder).Length))

[<Fact>]
let Load () =
    inFolder (fun folder ->
        if (sharedFolder ()).IsNone then saveAll folder

        checkPopulation folder
        ReplicationTests.checkPrecision folder
        check<Posterior> folder "process" (predictCurve (declareProcess ()))
        check<Posterior> folder "scored" scores
        check<PriorDraws> folder "prior" results
        check<UpdatedPosterior> folder "weighted" results
        check<ResampledPosterior> folder "moved" results
        check<ImportedPosterior> folder "imported" results
        check<UpdatedPosterior> folder "continued" results
        check<Posterior> folder "hierarchical" (predictSchools (declareSchools ()))
        check<Posterior> folder "trend" (predictTrend (declareTrend ()))
        use file = File.OpenRead(Path.Combine(folder, "schools.predictor"))
        Assert.Equal<byte>(
            File.ReadAllBytes(Path.Combine(folder, "schools.means")),
            means (RegressionPredictor.Load file)
        ))

/// The C# tests cover every kind of draws. This one checks models that the builder declares.
[<Fact>]
let ``a reloaded fit refuses a model with another likelihood`` () =
    let design = DesignMatrixBuilder().Intercept().Continuous("dose", ReadOnlySpan<float> [| 0.; 1.; 2.; 3. |]).Build()

    let declare observeWith =
        build (
            bayes {
                let! beta = coefficients "beta" design.Schema (Normal(0., 1.))
                do! observeWith beta
            }
        )

    let successes = Response.Binomial(ReadOnlySpan [| 1; 2; 4; 7 |], 8)
    let logistic = RegressionSpec(design, successes, Link.Logit)
    let counts offset = RegressionSpec(design, Response.Poisson(ReadOnlySpan [| 1; 2; 4; 7 |]), Link.Log, offset)
    let exposure = Offset.LogExposure(ReadOnlySpan<float> [| 1.; 2.; 2.; 3. |])
    let fixedOffset = Offset.Fixed(ReadOnlySpan<float> [| 0.; 0.7; 0.7; 1.1 |])

    let reload (draws: Posterior) =
        use stream = new MemoryStream()
        draws.Save stream
        stream.Position <- 0L
        ParameterDraws.Load<Posterior> stream

    let refuses (expected: string) model draws =
        let error = Assert.Throws<ArgumentException>(fun () -> (declare model).PredictExpectedResponse draws |> ignore)
        Assert.Contains(expected, error.Message, StringComparison.Ordinal)

    let model = declare (observe "y" logistic)
    let original = fit model
    let loaded = reload original

    loaded
    |> refuses
        "The response 'y' has the distribution 'Poisson' in the model and the distribution 'Binomial' in the file."
        (observe "y" (counts null))

    let withExposure = reload (fit (declare (observe "y" (counts exposure))))
    let withFixed = reload (fit (declare (observe "y" (counts fixedOffset))))

    withExposure
    |> refuses
        "The response 'y' has a fixed offset in the model and a log exposure in the file."
        (observe "y" (counts fixedOffset))

    withFixed
    |> refuses
        "The response 'y' has a log exposure in the model and a fixed offset in the file."
        (observe "y" (counts exposure))

    // The same regression, and its likelihood written by hand.
    let byHand (beta: CoefficientExpr) =
        let chance = Functions.Logistic(logistic.LinearPredictor beta)
        observeSuccesses "y" (Axiotypic.Statistics.Bayesian.Binomial chance) successes

    let expected = bits (model.PredictExpectedResponse original)
    Assert.Equal<byte>(expected, bits ((declare (observe "y" logistic)).PredictExpectedResponse loaded))
    Assert.Equal<byte>(expected, bits ((declare byHand).PredictExpectedResponse loaded))

/// Runs one test of this project or of its C# twin in a new process, such as PosteriorExchangeTests.Save.
let internal run (project: string) (test: string) (folder: string) =
    task {
        // Both projects have the same layout below their own folders.
        let assembly =
            Path.Combine(
                AppContext.BaseDirectory.Replace(
                    "Axiotypic.Statistics.Bayesian.FSharp.Tests",
                    project,
                    StringComparison.Ordinal
                ),
                project + ".dll"
            )

        let start =
            ProcessStartInfo(
                "dotnet",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            )

        start.Environment[FolderVariable] <- folder
        start.ArgumentList.Add assembly
        start.ArgumentList.Add "--filter-method"
        start.ArgumentList.Add $"*.{test}"
        use child = nonNull (Process.Start start)
        let errors = child.StandardError.ReadToEndAsync()
        let! output = child.StandardOutput.ReadToEndAsync()
        let! errors = errors
        do! child.WaitForExitAsync()
        // The code is not 0 if the filter finds no test.
        Assert.True((child.ExitCode = 0), $"{project} {test}:\n{output}\n{errors}")
    }

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("Axiotypic.Statistics.Bayesian.Tests", "Axiotypic.Statistics.Bayesian.FSharp.Tests")>]
[<InlineData("Axiotypic.Statistics.Bayesian.FSharp.Tests", "Axiotypic.Statistics.Bayesian.Tests")>]
let ``draws saved in one language give the same results in a new process of the other``
    (writer: string)
    (reader: string)
    =
    task {
        let folder = Directory.CreateTempSubdirectory "axiotypic-posterior-"

        try
            do! run writer "PosteriorExchangeTests.Save" folder.FullName
            do! run reader "PosteriorExchangeTests.Load" folder.FullName
        finally
            folder.Delete true
    }
