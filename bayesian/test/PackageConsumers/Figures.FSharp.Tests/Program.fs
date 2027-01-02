// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Draws the figures of the Gallery and ChainPredictions samples in F#. Each file must have the same bytes as the one
// from C#. Figures.Tests compares the values in the C# figures with the public statistics.

open System
open System.Collections.Generic
open System.Globalization
open System.IO
open Axiotypic.Drawing
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Plot
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Plot

let write width height (figure: Figure) =
    use output = new MemoryStream()
    let style = Figure.CreateDefaultTextStyle(14.)
    figure.Layout(SizeD(width, height), style, CultureInfo.InvariantCulture).WriteSvg(output)
    output.ToArray()

let same name (expected: byte array) (actual: byte array) =
    if expected.Length = 0 || expected <> actual then
        failwith ("The F# and C# programs wrote different files for " + name + ".")

    Console.WriteLine("Passed " + name)

// The readings in Gallery.fsx. If they differ, the files differ too.
let readings =
    "-1.5 -2.4 -1.6 -0.4 -1.9 -0.8 -1.4 -2.3 -1.3 -0.7 -0.1 -2.0 -1.4 -0.6 -1.8 -0.2 -0.8 -0.1 0.4 -1.3 "
    + "0.9 -0.3 0.5 -0.9 -0.5 0.0 1.1 0.1 -0.7 2.1 -0.1 1.0 -0.8 0.5 1.4 0.3 1.7 0.6 2.2 0.9 "
    + "1.4 0.1 1.6 2.8 1.1 1.9 0.5 2.3 2.1 1.3"
    |> _.Split(' ')
    |> Array.map float

let fit (noise: float) =
    let model = Model()
    let days = Array.init readings.Length (fun i -> (float i - 24.5) / 25.)
    let time = Expr.Constant(ReadOnlySpan<float> days)
    let center = model.Parameter("center", Normal(0., 2.))
    let slope = model.Parameter("slope", Normal(0., 2.))
    let trend = model.Deterministic("trend", center + slope * time)
    model.Observe("reading", Normal(trend, Expr.FromDouble noise), readings)
    let draws = model.Sample(NutsOptions(689UL, Chains = 4, Warmup = 250, Draws = 250))
    model, draws

let score (model: Model, draws: Posterior) = model.LogLikelihood(draws, "reading").Waic()

let checkGallery () =
    let model, draws = fit 0.8
    let predictions = model.CheckPredictions(draws, "reading", 690UL)
    let scores = Dictionary<string, PredictiveScore>(StringComparer.Ordinal)
    scores.Add("Moderate noise", score (model, draws))
    scores.Add("Low noise", score (fit 0.4))
    scores.Add("High noise", score (fit 1.6))
    let slope = draws.Quantities |> Seq.filter (fun q -> q.Name = "slope")
    let trend = draws.Quantities |> Seq.filter (fun q -> q.Variable.Name = "trend")
    let directory = Directory.CreateTempSubdirectory()

    try
        CSharpFigures.WriteGallery directory.FullName

        for name, height, figure in
            [
                "rank", 540., BayesPlots.Rank slope
                "forest", 1350., BayesPlots.Forest trend
                "compare", 320., BayesPlots.Compare(ModelRanking.Create scores)
                "densities", 540., BayesPlots.Densities predictions
                "pit", 540., BayesPlots.Pit(predictions, 691UL)
            ] do
            let expected = File.ReadAllBytes(Path.Combine(directory.FullName, name + ".svg"))
            same ("the gallery, " + name) expected (write 864. height figure)
    finally
        directory.Delete(recursive = true)

let checkTrace () =
    let assembly = System.Reflection.Assembly.GetExecutingAssembly()
    let openRecord () = assembly.GetManifestResourceStream "shifted.json" |> nonNull
    use record = openRecord ()
    let fit = ImportedPosterior.FromNetMC(record, PhiloxStreams.Scheme)
    let batch = fit.BeginUpdate()
    let mean = 2. * batch.Fitted "level" + 1.
    batch.Outcome("next", Normal(mean, Expr.FromDouble 1.), 1)
    let trace = fit.Trace(batch.PredictExpectedResponse(fit).Quantities |> Seq.exactlyOne)

    // F# reads the missing records as nullable values, and the divergence as one row.
    let diverged = trace.Rows |> Seq.filter _.Diverged |> Seq.exactlyOne
    if (diverged.Chain, diverged.Draw, diverged.Value) <> (1, 3, 29.) then
        failwith "Expected the divergence at draw 3 of chain 1, where the response is 29."

    if trace.Rows |> Seq.exists (fun row -> row.Energy.HasValue || row.Termination.HasValue) then
        failwith "The file has neither energies nor termination reasons."

    let missing = trace.Check.Unavailable |> Seq.map _.Diagnostic |> Set.ofSeq
    if trace.Check.Passed || missing <> set [ SamplingDiagnostic.MaximumDepthHits; SamplingDiagnostic.Ebfmi ] then
        failwith
            "The checks of the depth limit and the energies must be unavailable, so the sampling check cannot pass."

    use again = openRecord ()
    same "the trace" (write 800. 560. (CSharpFigures.Trace again)) (write 800. 560. (BayesPlots.Trace trace))

checkGallery ()
checkTrace ()
