#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// Does each fit agree with an answer that we can work out another way? README.md derives the answers and the limits.
open System
open Axiotypic.Content
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.Sampling
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling

type ScalePrior =
    | StandardDeviation
    | VarianceWithTerm
    | VarianceWithoutTerm
    | FlatLogVariance

type Attempt = { Dataset: int; Summary: ElementSummary option; Last: float array; Problem: string }

let firstSeed = 826_000UL
let chains = 4
// Two or four readings can leave a steep wall beside a long slope. Take smaller steps than the default of 0.9.
let noiseTarget = 0.99
let tail90 = 1.6448536269514722 // The 95th percentile of a standard normal distribution.

let successes (counts: int array) (trials: int) = Response.Binomial(ReadOnlySpan<int> counts, trials)

let integrate f lower upper =
    let cells = 4000
    let width = (upper - lower) / float cells
    width * Seq.sum (Seq.init cells (fun i -> f (lower + (float i + 0.5) * width)))

let normalProbability lower upper = integrate (fun x -> exp (-x * x / 2.) / sqrt (2. * Math.PI)) lower upper

let normals (random: Philox) count =
    Array.init count (fun _ ->
        let radius = sqrt (-2. * log (1. - random.NextDouble()))
        radius * cos (2. * Math.PI * random.NextDouble()))

// Each experiment gets 100,000 seeds and each dataset ten of them: the data, up to three fits and six for ties.
let block experiment dataset = firstSeed + 100_000UL * uint64 experiment + 10UL * uint64 dataset

let seeds experiment = $"Data seeds are {block experiment 0} plus ten times the dataset number. Each fit adds one more."

let problems (check: SamplingCheck) =
    Seq.append (check.Findings |> Seq.map _.Diagnostic) (check.Unavailable |> Seq.map _.Diagnostic)
    |> Seq.distinct
    |> Seq.map string
    |> String.concat ", "

// A longer fit for each table with an exact answer.
let reference (model: Model) run =
    model.Sample(NutsOptions(firstSeed + uint64 run, Chains = chains, Warmup = 1000, Draws = 2500))

// Keep every attempt. A fit fails if the sampler stops or if any sampling check fails or cannot run.
let fitOnce (model: Model) (quantity: string) dataset seed target =
    let options =
        NutsOptions(
            seed,
            Chains = chains,
            Warmup = 500,
            Draws = 1000,
            TargetAcceptance = target,
            MaxDegreeOfParallelism = 1
        )
    let run = NutsSampler.SampleRecorded(model.Compile(), options)
    if run.Succeeded then
        // Neighboring draws are related, so take one draw from each independent chain for the ranks.
        let fit = (nonNull run.Sample).ToPosterior()
        let draws = fit[quantity].Draws()
        {
            Dataset = dataset
            Summary = Some(fit[quantity].Summary())
            Last = Array.init chains (fun chain -> draws[(chain + 1) * options.Draws - 1])
            Problem = problems (fit.CheckSampling())
        }
    else
        { Dataset = dataset; Summary = None; Last = [||]; Problem = (nonNull run.Failure).GetBaseException().Message }

// One model for the noise of a gauge that reads zero on average, with four choices of prior.
let noiseModel (readings: float array) prior =
    bayes {
        let! noise =
            match prior with
            | StandardDeviation -> parameter "noise" (HalfNormal 1.)
            | FlatLogVariance ->
                bayes {
                    // This prior has no finite integral, so the readings must supply what it lacks.
                    let! logVariance = freeParameter "logVariance"
                    return! deterministic "noise" (Functions.Exp(logVariance / 2.))
                }
            | VarianceWithTerm
            | VarianceWithoutTerm ->
                bayes {
                    // HalfNormal(1) has density proportional to exp(-s²/2). With the variance v = s² that is exp(-v/2).
                    let! variance = parameter "variance" (Exponential 0.5)
                    // The change of variables is ds/dv = 1 / (2 sqrt(v)). The constant 2 does not matter here.
                    let power = if prior = VarianceWithTerm then -0.5 else 0.
                    do! addLogDensity (power * Functions.Log variance)
                    return! deterministic "noise" (Functions.Sqrt variance)
                }
        do! observeValues "reading" (Normal(Expr.Zero, noise)) readings
    }
    |> build

let page = new ConsoleContentWriter(Console.Out)

let check (fit: Posterior) =
    let result = fit.CheckSampling()
    let outcome = if result.Passed then "sampling check passed" else problems result
    page.WriteLineFormat $"Fit with seed {fit.Options.Seed}: {outcome}"

// Returns false if a fit has no draws, because an average over the rest would describe different datasets.
let report (label: string) (attempts: Attempt array) =
    let stopped = attempts |> Array.filter _.Summary.IsNone |> Array.length
    let failed = attempts |> Array.filter (fun x -> x.Problem <> "")
    page.WriteLineFormat
        $"Fits with {label}: {attempts.Length} attempted, {stopped} stopped, {failed.Length - stopped} failed a sampling check."
    if failed.Length > 0 then
        let rows =
            failed
            |> Array.groupBy _.Problem
            |> Array.map (fun (problem, group) ->
                group.Length, problem, group |> Array.map (fun fit -> string fit.Dataset) |> String.concat " ")
        page.WriteTable(
            rows,
            ContentColumn("Fits", fun (count, _, _) -> count),
            ContentColumn("Problem", fun (_, problem, _) -> problem),
            ContentColumn("Datasets", fun (_, _, datasets) -> datasets)
        )
    if stopped > 0 then page.WriteLine "The comparison is unresolved, because a fit has no draws."
    stopped = 0

// Three suppliers have different rates of faulty parts. A box of ten parts holds three faulty ones.
let suppliers () =
    let names = [| "A"; "B"; "C" |]
    let share = [| 0.6; 0.3; 0.1 |]
    let faulty = [| 2.; 5.; 10. |]
    let sound = [| 18.; 15.; 10. |]
    let constant (values: float array) = Expr.Constant(ReadOnlySpan<float> values)
    let fit =
        bayes {
            let! rate = parameterOn "rate" (Dimension("supplier", names)) (Beta(constant faulty, constant sound))

            // NUTS cannot sample a choice between suppliers. Add up the three possibilities and record each one's share.
            let joint = Binomial(rate).LogProbabilities(successes [| 3; 3; 3 |] 10) + constant (Array.map log share)
            do! addLogDensity (Functions.LogSumExp joint)
            let! _ = deterministic "supplier" (Functions.Exp(joint - Functions.LogSumExp joint))
            return ()
        }
        |> build
        |> fun model -> reference model 1

    // The chance of the counts under a beta prior is a ratio of products of consecutive numbers.
    let rising start count = Seq.fold (fun product i -> product * (start + float i)) 1. (seq { 0 .. count - 1 })
    let weight = Array.map3 (fun p a b -> p * rising a 3 * rising b 7 / rising (a + b) 10) share faulty sound
    let rows =
        names
        |> Array.mapi (fun i name ->
            let exact = weight[i] / Array.sum weight
            name, share[i], exact, fit["supplier"].Summary(i).Mean, sqrt (exact * (1. - exact)) / 8.)
    page.WriteHeading(1, "Which supplier sent the box?")
    check fit
    page.WriteTable(
        rows,
        ContentColumn("Supplier", fun (name, _, _, _, _) -> name),
        ContentColumn("Before", (fun (_, prior, _, _, _) -> prior), Format = "F4"),
        ContentColumn("Exact", (fun (_, _, exact, _, _) -> exact), Format = "F4"),
        ContentColumn("Fit", (fun (_, _, _, fit, _) -> fit), Format = "F4"),
        ContentColumn("Limit", (fun (_, _, _, _, limit) -> limit), Format = "F4"),
        ContentColumn("Within", fun (_, _, exact, fit, limit) -> abs (fit - exact) <= limit)
    )

// The label says supplier B. Learn its rate from two boxes, one at a time and then together.
let batches () =
    let rateModel counts =
        bayes {
            let! rate = parameter "rate" (Beta(5., 15.))
            do! observeSuccesses "faulty" (Binomial rate) (successes counts 10)
        }
        |> build
    let one = reference (rateModel [| 3 |]) 2
    let next = one.BeginUpdate()
    next.Observe("second", Binomial(next.Retain "rate"), successes [| 4 |] 10)
    let updated = next.Update(drawsEach = 1, seed = Nullable(firstSeed + 3UL))
    let both = reference (rateModel [| 3; 4 |]) 4
    let row name (fit: ElementSummary) faulty sound =
        let total = faulty + sound
        let mean = faulty / total
        let sd = sqrt (mean * (1. - mean) / (total + 1.))
        let error = max (abs (fit.Mean - mean)) (abs (fit.StandardDeviation - sd))
        name, fit, mean, sd, sd / 8., error <= sd / 8.
    page.WriteHeading(1, "How often does supplier B send a faulty part?")
    check one
    check both
    page.WriteTable(
        [
            row "First box" (one["rate"].Summary()) 8. 22.
            row "Second box as an update" (updated["rate"].Summary()) 12. 28.
            row "Both boxes together" (both["rate"].Summary()) 12. 28.
        ],
        ContentColumn("Data", fun (name, _, _, _, _, _) -> name),
        ContentColumn("Exact mean", (fun (_, _, mean, _, _, _) -> mean), Format = "F4"),
        ContentColumn("Mean", (fun (_, fit, _, _, _, _) -> fit.Mean), Format = "F4"),
        ContentColumn("Exact SD", (fun (_, _, _, sd, _, _) -> sd), Format = "F4"),
        ContentColumn("SD", (fun (_, fit, _, _, _, _) -> fit.StandardDeviation), Format = "F4"),
        ContentColumn("Limit", (fun (_, _, _, _, limit, _) -> limit), Format = "F4"),
        ContentColumn("ESS", (fun (_, fit, _, _, _, _) -> fit.EffectiveSampleSize), Format = "F0"),
        ContentColumn("Within", fun (_, _, _, _, _, within) -> within)
    )

// Move a prior on a standard deviation to the variance, with and without the change of variables.
let scalePriors () =
    let four = [| -0.4; 0.8; 1.6; -0.8 |]
    let forty = Array.concat (Array.replicate 10 four)
    page.WriteHeading(1, "What changes when the prior moves to the variance?")
    let rows =
        [
            for readings in [ four; forty ] do
                for prior in [ StandardDeviation; VarianceWithTerm; VarianceWithoutTerm ] do
                    readings, prior
        ]
        |> List.mapi (fun i (readings, prior) ->
            let fit = reference (noiseModel readings prior) (5 + i)
            check fit

            // On the scale of the standard deviation s, leaving out the term multiplies the prior by s.
            let power = (if prior = VarianceWithoutTerm then 1. else 0.) - float readings.Length
            let squares = readings |> Array.sumBy (fun y -> y * y)
            let weight s = exp (power * log s - s * s / 2. - squares / (2. * s * s))
            let mass = integrate weight 0. 8.
            let mean = integrate (fun s -> s * weight s) 0. 8. / mass
            let variance = integrate (fun s -> (s - mean) * (s - mean) * weight s) 0. 8. / mass
            prior, readings.Length, fit["noise"].Summary(), mean, sqrt variance / 8.)
    page.WriteTable(
        rows,
        ContentColumn("Prior on", fun (prior, _, _, _, _) -> string prior),
        ContentColumn("Readings", fun (_, readings, _, _, _) -> readings),
        ContentColumn("Exact", (fun (_, _, _, exact, _) -> exact), Format = "F4"),
        ContentColumn("Fit", (fun (_, _, fit, _, _) -> fit.Mean), Format = "F4"),
        ContentColumn("Limit", (fun (_, _, _, _, limit) -> limit), Format = "F4"),
        ContentColumn("ESS", (fun (_, _, fit, _, _) -> fit.EffectiveSampleSize), Format = "F0"),
        ContentColumn("Within", fun (_, _, fit, exact, limit) -> abs (fit.Mean - exact) <= limit)
    )

// Measure the same part, with true value 3, in many datasets. The model always assumes a correct gauge.
let offsetGauge (heading: string) experiment offset =
    let datasets, readings = 200, 4
    let truth, noise, priorSd = 3., 2., 2.
    let attempts =
        Array.init datasets id
        |> Array.Parallel.map (fun i ->
            let seed = block experiment i
            let y =
                normals (Philox(UInt128.op_Implicit seed)) readings |> Array.map (fun z -> truth + offset + noise * z)
            let model =
                bayes {
                    let! value = parameter "value" (Normal(0., priorSd))
                    do! observeValues "reading" (Normal(value, Expr.FromDouble noise)) y
                }
                |> build
            Array.average y, fitOnce model "value" i (seed + 1UL) 0.9)

    // Four readings carry 0.8 of the precision. The prior mean of zero carries the rest.
    let measured = float readings / (noise * noise)
    let precision = measured + 1. / (priorSd * priorSd)
    let weight = measured / precision
    let posteriorSd = sqrt (1. / precision)
    let half = tail90 * posteriorSd
    let bias = (weight - 1.) * truth + weight * offset
    let spread = weight * noise / sqrt (float readings)
    let coverage = normalProbability ((-half - bias) / spread) ((half - bias) / spread)
    let count = float datasets
    let sampling = 5. * posteriorSd / sqrt (400. * count)

    page.WriteHeading(1, heading)
    page.WriteLineFormat $"True value {truth}, {readings} readings per dataset. {seeds experiment}"
    if report "one model" (Array.map snd attempts) then
        let fits = attempts |> Array.choose (fun (_, fit) -> fit.Summary)
        let means = attempts |> Array.map (fun (average, _) -> weight * average)
        let fraction test values = float (values |> Array.filter test |> Array.length) / count
        let fitBias = Array.averageBy (fun (x: ElementSummary) -> x.Mean) fits - truth
        let sameBias = Array.average means - truth
        page.WriteTable(
            [
                "Bias", fitBias, sameBias, bias, 5. * spread / sqrt count
                "Width",
                Array.averageBy (fun (x: ElementSummary) -> x.Upper - x.Lower) fits,
                2. * half,
                2. * half,
                3. * sampling
                "Coverage",
                fraction (fun (x: ElementSummary) -> x.Lower <= truth && truth <= x.Upper) fits,
                fraction (fun x -> abs (x - truth) <= half) means,
                coverage,
                5. * sqrt (coverage * (1. - coverage) / count)
            ],
            ContentColumn("Measure", fun (measure, _, _, _, _) -> measure),
            ContentColumn("Fits", (fun (_, fits, _, _, _) -> fits), Format = "F4"),
            ContentColumn("Exact, same data", (fun (_, _, same, _, _) -> same), Format = "F4"),
            ContentColumn("Exact, all data", (fun (_, _, _, all, _) -> all), Format = "F4"),
            ContentColumn("Limit", (fun (_, _, _, _, limit) -> limit), Format = "F4"),
            ContentColumn("Within", fun (_, fits, _, all, limit) -> abs (fits - all) <= limit)
        )
        page.WriteLineFormat
            $"On the same data the bias may differ by {sampling:F4}. Within: {abs (fitBias - sameBias) <= sampling}"
        page.WriteLineFormat
            $"Known bias: {(weight - 1.) * truth:F4} from the prior and {weight * offset:F4} from the gauge."

// Draw the noise from its prior, then two readings. The rank of the truth among four draws should be uniform.
let ranks () =
    let datasets, bins = 500, chains + 1
    let priors = [| StandardDeviation; VarianceWithTerm; VarianceWithoutTerm |]
    let rank truth (draws: float array) (seed: uint64) =
        let count test = draws |> Array.filter test |> Array.length
        count (fun x -> x < truth) + Philox(UInt128.op_Implicit seed).NextInt32(count (fun x -> x = truth) + 1)
    let attempts =
        Array.init datasets id
        |> Array.Parallel.map (fun i ->
            // The absolute value of a normal draw has the half-normal law. No model or library prior enters here.
            let seed = block 2 i
            let z = normals (Philox(UInt128.op_Implicit seed)) 3
            let truth = abs z[0]
            let y = [| truth * z[1]; truth * z[2] |]
            let squares = y[0] * y[0] + y[1] * y[1]
            let logLikelihood s = -2. * log s - squares / (2. * s * s)
            priors
            |> Array.mapi (fun c prior ->
                let fit = fitOnce (noiseModel y prior) "noise" i (seed + 1UL + uint64 c) noiseTarget
                let ties = seed + 4UL + 2UL * uint64 c
                fit,
                rank truth fit.Last ties,
                rank (logLikelihood truth) (Array.map logLikelihood fit.Last) (ties + 1UL)))

    // Two tails, five ranks, two quantities and three priors share a chance of 0.001 of any false alarm.
    let tail = 0.001 / float (2 * bins * 2 * 3)
    let count = BinomialDistribution(datasets, 1. / float bins)
    let lower, upper = count.Quantile tail, count.Quantile(1. - tail)
    page.WriteHeading(1, "Simulation-based calibration of the noise")
    page.WriteLineFormat $"Two readings per dataset. {seeds 2}"
    page.WriteLineFormat $"Each rank count should be from {lower} to {upper}."
    let histogram values = Array.init bins (fun bin -> values |> Array.filter ((=) bin) |> Array.length)
    let rows =
        [
            for c, prior in Array.indexed priors do
                let group = attempts |> Array.map (fun row -> row[c])
                let fits = group |> Array.map (fun (fit, _, _) -> fit)
                if report (string prior) fits then
                    let lowest = fits |> Array.choose _.Summary |> Array.map _.BulkEffectiveSampleSize |> Array.min
                    page.WriteLineFormat $"Lowest bulk ESS: {lowest:F0}"
                    string prior, "Noise", histogram (group |> Array.map (fun (_, noise, _) -> noise))
                    string prior, "Log likelihood", histogram (group |> Array.map (fun (_, _, rank) -> rank))
        ]
    let inside = Array.forall (fun n -> lower <= n && n <= upper)
    page.WriteTable(
        rows,
        ContentColumn("Prior on", fun (prior, _, _) -> prior),
        ContentColumn("Quantity", fun (_, quantity, _) -> quantity),
        ContentColumn("Rank 0", fun (_, _, counts: int array) -> counts[0]),
        ContentColumn("Rank 1", fun (_, _, counts: int array) -> counts[1]),
        ContentColumn("Rank 2", fun (_, _, counts: int array) -> counts[2]),
        ContentColumn("Rank 3", fun (_, _, counts: int array) -> counts[3]),
        ContentColumn("Rank 4", fun (_, _, counts: int array) -> counts[4]),
        ContentColumn("Limits", fun (_, _, counts) -> if inside counts then "inside" else "outside")
    )

// The gauge rounds to whole units, so four readings of a quiet part can all be zero.
let rounding () =
    let datasets, truth = 32, 0.5
    let priors = [| FlatLogVariance; StandardDeviation |]
    let attempts =
        Array.init datasets id
        |> Array.Parallel.map (fun i ->
            let seed = block 4 i
            let y = normals (Philox(UInt128.op_Implicit seed)) 4 |> Array.map (fun z -> Math.Round(truth * z))
            let fits =
                priors
                |> Array.mapi (fun c prior ->
                    fitOnce (noiseModel y prior) "noise" i (seed + 1UL + uint64 c) noiseTarget)
            Array.forall ((=) 0.) y, fits)
    let zeros = attempts |> Array.indexed |> Array.filter (snd >> fst) |> Array.map (fst >> string) |> String.concat " "
    let chance = normalProbability (-0.5 / truth) (0.5 / truth) ** 4.
    page.WriteHeading(1, "Stress with a gauge that rounds")
    page.WriteLineFormat $"True noise {truth}, 4 readings per dataset. {seeds 4}"
    page.WriteLineFormat $"Chance that every reading is zero: {chance:F4}"
    page.WriteLineFormat $"Datasets with every reading zero: {zeros}"
    for c, prior in Array.indexed priors do
        let fits = attempts |> Array.map (fun (_, fits) -> fits[c])
        report (string prior) fits |> ignore
        let failed = attempts |> Array.filter (fun (_, fits) -> fits[c].Problem <> "")
        let hopeless = failed |> Array.filter fst
        page.WriteLineFormat
            $"No average is reported. Of the {failed.Length} failed fits, {hopeless.Length} have only zero readings and so no posterior."

suppliers ()
batches ()
scalePriors ()
offsetGauge "Recovery with a correct gauge" 1 0.
ranks ()
offsetGauge "Stress with a gauge that reads 2.5 too high" 3 2.5
rounding ()
page.Dispose()
