// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Explains the age and group example in docs/shap-plan.md at every draw of its coefficients. The expected values come
// from the logistic function and from sorted lists, and use no schema, prediction or summary of the packages. The checks
// also publish this program trimmed, with Native AOT and for the browser, and every form must print the same lines.
//
// It uses no printf, no interpolated string, and no union or record of its own. All of them use reflection, and the
// trimmer and the Native AOT compiler both warn about it.

open System
open System.Globalization
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.MachineLearning.Bayesian
open Axiotypic.Statistics
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling

let tolerance = 1e-12
let require condition (message: string) = if not condition then failwith message
let text (value: float) = value.ToString("R", CultureInfo.InvariantCulture)
let fixedText (format: string) (value: float) = value.ToString(format, CultureInfo.InvariantCulture)

// The comparison is false for NaN, so NaN fails too.
let same expected actual =
    require (abs (actual - expected) <= tolerance) ("Expected " + text expected + ", found " + text actual + ".")

let exactly (expected: float) actual =
    require (actual = expected) ("Expected " + text expected + ", found " + text actual + ".")

let print label (summary: PosteriorShapSummary) =
    Console.WriteLine(
        label
        + ": "
        + fixedText "F6" summary.Mean
        + " ["
        + fixedText "F6" summary.Lower
        + ", "
        + fixedText "F6" summary.Upper
        + "] "
        + fixedText "F2" summary.ProbabilityPositive
    )

let tensor (values: float array) (lengths: nativeint array) = Tensor.Create(values, ReadOnlySpan lengths)

let flat (values: ReadOnlyTensorSpan<float>) =
    let copy = Array.zeroCreate (int values.FlattenedLength)
    values.FlattenTo(Span copy)
    copy

let reference =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], "age"),
        ReadOnlySeries.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], "group"),
        ReadOnlySeries.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], "hits")
    )

let queries =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "B"; "C" |], "group"),
        ReadOnlySeries.Create([| 12.; 8. |], "age")
    )

let trials = [| 1; 25 |]

let specification =
    let age = Formula.Continuous<float>("age", Center.Mean)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind reference

// The four means for a query, with each reference row's age and group kept or replaced. The two orders of replacing them
// give each contribution. The answer holds the starting value, the contributions of age and group, and the prediction.
let explain (beta: float array) query scale =
    let predict years level =
        let intercept = if level = 0 then 0. else beta[level + 1]
        let slope = if level = 0 then 0. else beta[level + 3]
        let logOdds = beta[0] + intercept + (beta[1] + slope) * (years - 10.)
        let probability = 1. / (1. + exp -logOdds)

        match scale with
        | PredictionScale.LinearPredictor -> logOdds
        | PredictionScale.ExpectedSuccesses -> float trials[query] * probability
        | _ -> probability

    let ages = [| 8.; 10.; 12. |]
    let levels = [| 0; 1; 2 |]
    let years = if query = 0 then 12. else 8.
    let level = if query = 0 then 1 else 2

    let neither = levels |> Array.averageBy (fun other -> ages |> Array.averageBy (fun old -> predict old other))

    let ageOnly = levels |> Array.averageBy (predict years)
    let groupOnly = ages |> Array.averageBy (fun old -> predict old level)
    let both = predict years level

    [| neither; (ageOnly - neither + both - groupOnly) / 2.; (groupOnly - neither + both - ageOnly) / 2.; both |]

// The arrays of a result hold every query of one draw before the next draw, and every draw of one chain before the next.
let checkDraw (expected: float array) (result: PosteriorShapResult) draw query =
    let row = draw * result.QueryCount + query
    let start = (flat result.BaseValues)[row]
    let values = flat result.Values
    let prediction = (flat result.Predictions)[row]
    same expected[0] start
    same expected[1] values[2 * row]
    same expected[2] values[2 * row + 1]
    same expected[3] prediction
    same prediction (start + values[2 * row] + values[2 * row + 1])

// Two chains of three joint draws, in the order intercept, age, B, C, age by B, age by C. The weights sum to 20. No
// expected value is zero on any scale, because rounding would then decide its sign.
let draws =
    [|
        [| -1.0; 0.2; 1.0; 1.5; 0.2; 0.1 |]
        [| -0.4; -0.3; 0.5; 1.0; 0.6; 0.2 |]
        [| -2.0; 0.4; 2.5; 0.2; -0.5; -0.1 |]
        [| 0.3; 0.5; -1.0; 0.5; 0.1; 0.2 |]
        [| -1.5; 0.3; 0.1; 0.9; 0.2; -0.4 |]
        [| -0.8; 0.1; 0.9; 1.8; 0.4; 0.7 |]
    |]

let counts = [| 1; 3; 2; 6; 4; 4 |]
let names = [| "start"; "age"; "group"; "prediction" |]

for scale in [| PredictionScale.Probability; PredictionScale.LinearPredictor; PredictionScale.ExpectedSuccesses |] do
    let queryTrials: int array | null = if scale = PredictionScale.ExpectedSuccesses then trials else null

    let result =
        PosteriorShap.ExactFromCoefficients(
            specification,
            tensor (Array.concat draws) [| 2n; 3n; 6n |],
            reference,
            queries,
            scale,
            weights = tensor (Array.map float counts) [| 2n; 3n |],
            trials = queryTrials
        )

    require (result.Scale = scale && result.ReferenceCount = 9) "The result must keep its scale and reference."
    require (result.InputNames.ToArray() = [| "age"; "group" |]) "The inputs must follow the formula."
    Console.WriteLine(scale.ToString())
    Array.iter2 (fun count weight -> same (float count / 20.) weight) counts (flat result.Weights)

    for query in 0..1 do
        let parts = draws |> Array.map (fun beta -> explain beta query scale)
        parts |> Array.iteri (fun draw expected -> checkDraw expected result draw query)

        // The starting value, both contributions and the prediction. Repeating each draw by its count turns the weights
        // into 20 equal draws, so ranks 5 and 15 bound the middle half.
        let summaries =
            [|
                result.SummarizeBaseValue(query, 0.5)
                result.SummarizeContribution(query, 0, 0.5)
                result.SummarizeContribution(query, 1, 0.5)
                result.SummarizePrediction(query, 0.5)
            |]

        for part in 0..3 do
            let repeated =
                Array.map2 (fun (values: float array) count -> Array.replicate count values[part]) parts counts
                |> Array.concat
                |> Array.sort

            let positive = repeated |> Array.filter (fun value -> value > 0.) |> Array.length
            same (Array.average repeated) summaries[part].Mean
            same repeated[4] summaries[part].Lower
            same repeated[14] summaries[part].Upper
            same (float positive / 20.) summaries[part].ProbabilityPositive
            print ("query " + string (query + 1) + ", " + names[part]) summaries[part]

        same summaries[3].Mean (summaries[0].Mean + summaries[1].Mean + summaries[2].Mean)

let line =
    let rows =
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 0.; 2. |], "x"), ReadOnlySeries.Create([| 1.; 5. |], "y"))

    Formula.Gaussian("y").On(Formula.Intercept + Formula.Continuous<float>("x")).Bind rows

let column (values: float array) = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(values, "x"))

// Without an input, the prediction of each draw is its intercept.
let intercepts (values: float array) (weights: float array) =
    let rows = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 1.; 5. |], "y"))
    let count = nativeint values.Length

    PosteriorShap.ExactFromCoefficients(
        Formula.Gaussian("y").On(Formula.Intercept).Bind rows,
        tensor values [| 1n; count; 1n |],
        rows,
        rows,
        PredictionScale.Mean,
        weights = tensor weights [| 1n; count |]
    )

// Doubles near 2^53 are two apart. The mean of the two reference rows falls between them, one from each prediction.
let left = 9_007_199_254_740_994.
let large = column [| left; left + 2. |]
let slopes = tensor [| 0.; 1.; 0.; -1.; 0.; 1. |] [| 1n; 3n; 2n |]
let small = PosteriorShap.ExactFromCoefficients(line, slopes, large, large, PredictionScale.Mean)
Array.iter2 exactly [| -1.; 1.; 1.; -1.; -1.; 1. |] (flat small.Values)
same (2. / 3.) (small.SummarizeContribution(1, 0).ProbabilityPositive)
Console.WriteLine "a contribution of 1 between predictions of 2^53: kept"

let rec orders items =
    match items with
    | [] -> [ [] ]
    | _ ->
        items |> List.collect (fun item -> orders (List.except [ item ] items) |> List.map (fun rest -> item :: rest))

let checkOrders (values: float array) (weights: float array) expected =
    for order in orders [ 0..4 ] do
        let pick (source: float array) = order |> List.map (fun i -> source[i]) |> List.toArray
        let mean = (intercepts (pick values) (pick weights)).SummarizePrediction(0).Mean
        let draws = pick values |> Array.map text |> String.concat ", "
        require (abs (mean - expected) <= 1e-55) ("The mean of " + draws + " is " + text mean + ".")

// The large draws cancel, and the small one must remain in all 120 orders. The weights of the second set sum to eight.
checkOrders [| 1.; 2.; -3.; 5e-40; 0. |] (Array.create 5 1.) 1e-40
checkOrders [| 2e16; 1.; -1e16; -1.; 4e-40 |] [| 1.; 1.; 2.; 1.; 3. |] 1.5e-40
exactly 1. ((intercepts [| 1e16; -9_999_999_999_999_998. |] [| 1.; 1. |]).SummarizePrediction(0).Mean)
Console.WriteLine "a small mean between large draws: kept"

// The worked example in the package guide. The lines 4 - x and 1 + 2x start at 3 and predict 1 and 7.
let lines =
    PosteriorShap.ExactFromCoefficients(
        line,
        tensor [| 4.; -1.; 1.; 2. |] [| 1n; 2n; 2n |],
        column [| 0.; 2. |],
        column [| 3. |],
        PredictionScale.Mean,
        weights = tensor [| 1.; 3. |] [| 1n; 2n |]
    )

let effect = lines.SummarizeContribution(row = 0, input = 0, level = 0.5)
same 3. (lines.SummarizeBaseValue(0).Mean)
same 2.5 effect.Mean
exactly -2. effect.Lower
exactly 4. effect.Upper
same 0.75 effect.ProbabilityPositive
same 5.5 (lines.SummarizePrediction(0).Mean)
require (effect.QuantileMethod = QuantileMethod.InvertedCdf) "The endpoints must be draws."
Console.Write(lines.ToString())

// The upper probability rounds to one, so the endpoint is the last value with a positive weight, however small.
let tail = Math.ScaleB(1., -53)

let rare =
    (intercepts [| 2.; 1.; 0.; 3. |] [| tail; 0.5 - tail; 0.5; 0. |]).SummarizePrediction(0, Math.BitDecrement 1.)

exactly 0. rare.Lower
exactly 2. rare.Upper
same 0.5 rare.ProbabilityPositive
print "a rare draw" rare

let sample chains warmup count =
    let model = Model()
    let beta = model.Coefficients("beta", specification.Design.Schema, Normal(0., 2.))
    model.Observe("hits", specification, beta)
    model.Sample(NutsOptions(42UL, Chains = chains, Warmup = warmup, Draws = count))

// The named block must keep each joint draw and the weights of its source. These few draws describe no posterior.
let source = (sample 2 40 7).Reweight((fun draw -> log (float (1 + draw.Chain + draw.Draw))), smooth = false)

let named = PosteriorShap.Exact(specification, source, "beta", reference, queries, PredictionScale.Probability)

for chain in 0..1 do
    for draw in 0..6 do
        // The weights 1 to 7 and 2 to 8 sum to 63.
        let weight = (flat named.Weights)[7 * chain + draw]
        same (float (1 + chain + draw) / 63.) weight
        let joint = source.GetDraw(chain, draw)
        let beta = Array.init 6 (fun i -> joint["beta", i])

        for query in 0..1 do
            checkDraw (explain beta query PredictionScale.Probability) named (7 * chain + draw) query

Console.WriteLine "named coefficients: 14 weighted draws"

// The PosteriorShap sample describes the numerical integration behind these percentages. See eng/README.md for the
// limits. If a check fails, look for the cause. Another seed would hide it.
let posterior = sample 4 500 1000
require (posterior.CheckSampling().Passed) (posterior.CheckSampling().ToString())
require (posterior.Divergences = 0 && posterior.MaximumDepthHits = 0) "The sampler had difficulty."

let fitted =
    PosteriorShap.Exact(
        specification,
        posterior,
        "beta",
        reference,
        queries.SliceRows(0, 1),
        PredictionScale.Probability
    )

let moment name expected (summary: PosteriorShapSummary) (values: float array) =
    let sorted = Array.sort values
    let chains = Array.chunkBySize 1000 values
    same (Array.average sorted) summary.Mean

    // (1 - 0.95) / 2 is slightly above 0.025 in double precision, so the lower endpoint is draw 101 and not 100.
    exactly sorted[100] summary.Lower
    exactly sorted[3899] summary.Upper

    let error = Stats.StandardDeviation<float>(ReadOnlySpan values) / sqrt (ChainDiagnostics.EffectiveSampleSize chains)

    let distance = abs (100. * summary.Mean - expected)
    require (ChainDiagnostics.RankNormalizedRHat chains <= 1.01) ("The chains disagree about " + name + ".")
    require (distance <= 400. * error + 5e-6) (name + ": " + text distance + " percentage points from the integral.")
    Console.WriteLine("posterior " + name + ": agrees with numerical integration")

let contributions = flat fitted.Values |> Array.chunkBySize 2
let years = fitted.SummarizeContribution(0, 0)
let level = fitted.SummarizeContribution(0, 1)
moment "start" 46.89385 (fitted.SummarizeBaseValue 0) (flat fitted.BaseValues)
moment "age" 18.25109 years (contributions |> Array.map Array.head)
moment "group" 4.12664 level (contributions |> Array.map Array.last)
moment "prediction" 69.27158 (fitted.SummarizePrediction 0) (flat fitted.Predictions)
require (years.Lower > 0.) "Age raises the prediction in most draws."
require (level.Lower < 0. && level.Upper > 0.) "The contribution of group can have either sign."
