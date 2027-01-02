// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# half of a check that a fit saved in one language gives the same results in the other.
/// FitExchangeTests.cs in the C# test project is the other half and describes the files.
module Axiotypic.Statistics.Regression.FSharp.Tests.FitExchangeTests

open System
open System.Collections.Generic
open System.Diagnostics
open System.IO
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Regression
open Xunit

[<Literal>]
let private FolderVariable = "AXIOTYPIC_FIT_EXCHANGE"

let private sharedFolder () = Option.ofObj (Environment.GetEnvironmentVariable FolderVariable)

let private inTemporaryFolder test =
    let folder = Directory.CreateTempSubdirectory "axiotypic-fit-"

    try
        test folder.FullName
    finally
        folder.Delete true

let private inFolder test =
    match sharedFolder () with
    | Some folder -> test folder
    | None -> inTemporaryFolder test

let private newFrame =
    let series: ReadOnlySeries array =
        [|
            ReadOnlySeries.Create([| 1.0 / 3.0; -0.0; nan; 40.0 |], name = "x")
            ReadOnlySeries.Create([| "C"; "b"; "a"; "A" |], name = "k")
            ReadOnlySeries.Create([| 1.0; 2.0; 3.0; 0.5 |], name = "exposure")
            ReadOnlySeries.Create([| 1.0 / 3.0; 40.0; nan; 2.0 |], name = "time")
            ReadOnlySeries.Create([| "s7"; "s0"; "s1"; "s8" |], name = "school")
        |]

    ReadOnlyDataFrame.Create(ReadOnlySpan series)

let private newRows (fit: RegressionFit) = fit.Schema.Transform newFrame

let private toBytes (values: float seq) = values |> Seq.collect BitConverter.GetBytes |> Array.ofSeq

let private joint (fit: RegressionFit) =
    let test = fit.WaldTest(Contrast.ForTerm(fit.Schema.Term "k").EqualTo())
    [ test.Statistic; test.PValue; float fit.DegreesOfFreedom; fit.Deviance; fit.LogLikelihood ]

let private gaussianBits (fit: GaussianFit) =
    let rows = newRows fit

    toBytes
        [
            yield! fit.PredictMean rows
            for item in fit.GetConfidenceIntervals rows do
                yield! [ item.Mean; item.Lower; item.Upper ]
            for item in fit.GetPredictionIntervals(rows, level = 0.8) do
                yield! [ item.Mean; item.Lower; item.Upper ]
            for index in 0 .. fit.Rank - 1 do
                let test = fit.GetCoefficientTest index
                yield! [ test.Estimate; test.StandardError; test.Statistic; test.PValue ]
            yield! joint fit
        ]

let private countBits (fit: CountFit) =
    let offset: Offset | null =
        match fit with
        | :? PoissonFit -> Offset.LogExposure(ReadOnlySpan [| 1.0; 2.0; 3.0; 0.5 |])
        | _ -> null

    toBytes
        [
            yield! fit.PredictMean(newRows fit, offset)
            for item in fit.GetConfidenceIntervals(newRows fit, offset, level = 0.9) do
                yield! [ item.Mean; item.Lower; item.Upper ]
            for index in 0 .. fit.Rank - 1 do
                let test = fit.GetCoefficientTest index
                let struct (lower, upper) = test.GetConfidenceInterval()
                yield! [ test.Estimate; test.StandardError; test.Statistic; test.PValue; lower; upper ]
            yield! joint fit
        ]

let private savePredictor folder (name: string) (predictor: RegressionPredictor) (means: float array) =
    File.WriteAllBytes(Path.Combine(folder, name + ".means"), toBytes means)
    use file = File.Create(Path.Combine(folder, name + ".predictor"))
    predictor.Save file

let private save<'Fit when 'Fit :> RegressionFit and 'Fit: not null and 'Fit: not struct>
    folder
    (name: string)
    (bits: 'Fit -> byte array)
    (result: FitResult<'Fit>)
    =
    let fit = result.GetFitOrThrow()
    File.WriteAllBytes(Path.Combine(folder, name + ".bits"), bits fit)
    use file = File.Create(Path.Combine(folder, name + ".fit"))
    fit.Save file

    let offset: Offset | null =
        match fit :> RegressionFit with
        | :? PoissonFit -> Offset.LogExposure(newFrame.Column<float> "exposure")
        | _ -> null

    savePredictor folder name (fit.ToPredictor()) (fit.PredictMean(newRows fit, offset))

let private mixedBits (fit: MixedModelFit) =
    let series: ReadOnlySeries array = [| ReadOnlySeries.Create([| 1.0 / 3.0; 40.0; 2.0 |], name = "time") |]
    let frame = ReadOnlyDataFrame.Create(ReadOnlySpan series)
    let rows = fit.Schema.Transform frame
    let schools = fit.Varying[0]
    let keys = schools.Groups :?> GroupIndex<string>
    let mapped = schools.ForRows(schools.Schema.Transform frame, keys.Map(ReadOnlySpan [| "s7"; "s0"; "s8" |]))

    toBytes
        [
            yield! fit.PredictMean(rows, ReadOnlySpan [| mapped |])
            yield! fit.PredictPopulationMean rows
            fit.Dispersion
            fit.LogLikelihood
            if fit.Method <> MixedModelMethod.Laplace then
                let test = fit.GetCoefficientTest 1
                let struct (lower, upper) = test.GetConfidenceInterval()
                yield! [ test.Estimate; test.StandardError; test.DegreesOfFreedom; test.PValue; lower; upper ]
                let adjusted = fit.KenwardRoger.GetCoefficientTest 1
                yield! [ adjusted.StandardError; adjusted.DegreesOfFreedom; adjusted.PValue ]
        ]

let private saveMixed folder (name: string) includeKenwardRoger (spec: RegressionSpec) =
    let fit = (GeneralizedLinearMixedModel.Fit spec).GetFitOrThrow()
    File.WriteAllBytes(Path.Combine(folder, name + ".bits"), mixedBits fit)
    use file = File.Create(Path.Combine(folder, name + ".fit"))
    fit.Save(file, includeKenwardRoger = includeKenwardRoger)
    let schools = fit.Varying[0]
    let keys = schools.Groups :?> GroupIndex<string>
    let mapped =
        schools.ForRows(schools.Schema.Transform newFrame, keys.Map(newFrame.Column<string>("school").AsReadOnlySpan()))

    fit.PredictMean(fit.Schema.Transform newFrame, ReadOnlySpan [| mapped |])
    |> savePredictor folder name (fit.ToPredictor())

let private saveAllMixed folder =
    let time = Array.init 40 (fun i -> float (i % 5))

    let eta =
        Array.init 40 (fun i ->
            let group = float (i / 5)

            0.3 * time[i] + sin (1.7 * group) + 0.4 * time[i] * cos (2.1 * group) + 0.5 * sin (12.9898 * float i))

    let schools =
        GroupIndex.Create(
            Series.Create(Array.init 40 (fun i -> $"s{i / 5}"), name = "school"),
            Array.init 9 (fun group -> $"s{group}")
        )

    let line = DesignMatrixBuilder().Intercept().Continuous("time", ReadOnlySpan time, Center.Mean).Build()

    RegressionSpec(line, Response.Gaussian(ReadOnlySpan eta), Link.Identity).WithVarying(schools, line)
    |> saveMixed folder "mixedGaussian" true

    let events = eta |> Array.map (fun value -> int (3.0 * exp value))

    RegressionSpec(line, Response.Poisson(ReadOnlySpan events), Link.Log)
        .WithVarying(schools, line, Covariance.Diagonal)
    |> saveMixed folder "mixedPoisson" false

let private saveAll folder =
    saveAllMixed folder
    let levels = [| "c"; "b"; "a" |]

    let k =
        Series.Create(
            [| "a"; "b"; "A"; "c"; "B"; "a"; "C"; "b"; "c" |],
            name = "k",
            categories = CategorySet.Create(HashSet<string>(levels, StringComparer.OrdinalIgnoreCase))
        )

    let x = [| 0.1; 0.2; 0.7; 1.3; 1.9; 2.2; 2.9; 3.1; 3.3 |]

    let design =
        DesignMatrixBuilder()
            .Intercept()
            .Continuous("x", ReadOnlySpan x, Center.Mean, Scale.SampleStandardDeviation)
            .Categorical(k, Coding.Treatment "b", levels)
            .Build()

    let y = Response.Gaussian(ReadOnlySpan [| 2.1; 2.8; 3.0; 2.3; 3.1; 3.9; 2.4; 3.6; 4.1 |])
    let hits = Response.Binomial(ReadOnlySpan [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], 10)
    let events = Response.Poisson(ReadOnlySpan [| 0; 2; 4; 3; 1; 5; 7; 10; 6 |])
    let time = Offset.LogExposure(ReadOnlySpan [| 1.0; 2.0; 1.0; 1.0; 1.0; 2.0; 2.0; 1.0; 3.0 |])

    RegressionSpec(design, y, Link.Identity)
    |> GeneralizedLinearModel.FitGaussian
    |> save folder "gaussian" gaussianBits
    RegressionSpec(design, hits, Link.Logit) |> GeneralizedLinearModel.FitBinomial |> save folder "binomial" countBits
    RegressionSpec(design, events, Link.Log, time)
    |> GeneralizedLinearModel.FitPoisson
    |> save folder "poisson" countBits

let private checkMixed folder name =
    use file = File.OpenRead(Path.Combine(folder, name + ".fit"))
    let fit = GeneralizedLinearMixedModel.Load file
    Assert.False fit.HasTrainingRows
    Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), mixedBits fit)

    let error =
        Assert.Throws<InvalidOperationException>(fun () ->
            ParametricBootstrapTest.Compare(fit, fit, 10, seed = 1UL) |> ignore)

    Assert.StartsWith("TrainingDataRequired. ", error.Message, StringComparison.Ordinal)

let private check<'Fit when 'Fit :> RegressionFit and 'Fit: not null> folder name (bits: 'Fit -> byte array) =
    use file = File.OpenRead(Path.Combine(folder, name + ".fit"))
    let fit = GeneralizedLinearModel.Load<'Fit> file
    Assert.False fit.HasTrainingRows
    Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), bits fit)

    let error =
        Assert.Throws<InvalidOperationException>(fun () ->
            PairsBootstrap.ConfidenceIntervals(fit, 10, seed = 1UL) |> ignore)

    Assert.StartsWith("TrainingDataRequired. ", error.Message, StringComparison.Ordinal)

let private checkPredictor folder name =
    use file = File.OpenRead(Path.Combine(folder, name + ".predictor"))
    let predictor = RegressionPredictor.Load file
    Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, name + ".means")), toBytes (predictor.Predict newFrame))

[<Fact>]
let Save () =
    inFolder (fun folder ->
        saveAll folder
        Assert.Equal(20, Directory.GetFiles(folder).Length))

[<Fact>]
let Load () =
    inFolder (fun folder ->
        if (sharedFolder ()).IsNone then saveAll folder

        check<GaussianFit> folder "gaussian" gaussianBits
        check<BinomialFit> folder "binomial" countBits
        check<PoissonFit> folder "poisson" countBits
        checkMixed folder "mixedGaussian"
        checkMixed folder "mixedPoisson"

        for name in [ "gaussian"; "binomial"; "poisson"; "mixedGaussian"; "mixedPoisson" ] do
            checkPredictor folder name)

/// Runs one test above, or its C# twin, in a new process.
let private run (project: string) (test: string) (folder: string) =
    task {
        // Both projects have the same layout below their own folders.
        let assembly =
            Path.Combine(
                AppContext.BaseDirectory.Replace(
                    "Axiotypic.Statistics.Regression.FSharp.Tests",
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
        start.ArgumentList.Add $"*.FitExchangeTests.{test}"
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
[<InlineData("Axiotypic.Statistics.Regression.Tests", "Axiotypic.Statistics.Regression.FSharp.Tests")>]
[<InlineData("Axiotypic.Statistics.Regression.FSharp.Tests", "Axiotypic.Statistics.Regression.Tests")>]
let ``a fit saved in one language loads in a new process of the other`` (writer: string) (reader: string) =
    task {
        let folder = Directory.CreateTempSubdirectory "axiotypic-fit-"

        try
            do! run writer "Save" folder.FullName
            do! run reader "Load" folder.FullName
        finally
            folder.Delete true
    }

/// The C# tests check the values. This one calls each overload from F#.
[<Fact>]
let ``a predictor has the intervals of its fit`` () =
    let counts = [| 2; 5; 4; 9; 7; 12 |]
    let x = ReadOnlySpan<float> [| 0.; 1.; 2.; 3.; 4.; 5. |]
    let design = DesignMatrixBuilder().Intercept().Continuous("x", x).Build()

    let frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 0.5; nan; 7. |], name = "x"))

    let check (fit: RegressionFit) (intervals: FittedInterval array) =
        let predicted = fit.ToPredictor().PredictIntervals(frame, level = 0.8)
        Assert.Equal(IntervalKind.Confidence, predicted.Kind)
        Assert.Equal<byte>(toBytes (intervals |> Array.map _.Mean), toBytes (predicted.Means.ToArray()))
        Assert.Equal<byte>(toBytes (intervals |> Array.map _.Lower), toBytes (predicted.Lower.ToArray()))
        Assert.Equal<byte>(toBytes (intervals |> Array.map _.Upper), toBytes (predicted.Upper.ToArray()))

    let line =
        (GeneralizedLinearModel.FitGaussian(
            RegressionSpec(design, Response.Gaussian(Array.map float counts), Link.Identity)
        ))
            .GetFitOrThrow()
    check line (line.GetConfidenceIntervals(line.Schema.Transform frame, level = 0.8))
    let rates =
        (GeneralizedLinearModel.FitPoisson(RegressionSpec(design, Response.Poisson counts, Link.Log))).GetFitOrThrow()
    check rates (rates.GetConfidenceIntervals(rates.Schema.Transform frame, level = 0.8))

    let logs =
        rates.ToPredictor().PredictIntervals(frame, 0.8, PredictionOptions(Scale = PredictionScale.LinearPredictor))

    Assert.Equal(PredictionScale.LinearPredictor, logs.Scale)
    let means = rates.ToPredictor().PredictIntervals(frame, 0.8)
    Assert.Equal(log means.Lower[2], logs.Lower[2], 1e-12)
