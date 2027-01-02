// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Draws the age and group example in docs/shap-plan.md. Each expected mean averages the probabilities that R fitted. The
// values behind a figure must also equal the explanation that it shows. The package checks publish this program trimmed,
// with Native AOT and for the browser, and every form must print the same lines.
//
// It uses no printf, no interpolated string, and no union or record of its own. All of them use reflection, and the
// trimmer and the Native AOT compiler both warn about it.

open System
open System.Globalization
open System.IO
open System.Numerics.Tensors
open System.Reflection
open System.Text.Json
open System.Xml.Linq
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Explainability
open Axiotypic.MachineLearning.Explainability.Plot
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

type Sum() =
    inherit RegressionModel(3)

    override _.PredictCore(features: inref<ReadOnlyTensorSpan<float>>, destination: Span<float>) =
        let cells = Array.zeroCreate (3 * destination.Length)
        features.FlattenTo(Span cells)

        for i in 0 .. destination.Length - 1 do
            destination[i] <- cells[3 * i] + cells[3 * i + 1] + cells[3 * i + 2]

let require condition (message: string) = if not condition then failwith message
let fixedText (format: string) (value: float) = value.ToString(format, CultureInfo.InvariantCulture)

// Writes a probability in percent, or a change in percentage points.
let percent value = fixedText "+0.00;-0.00" (100. * value)

let same expected actual =
    // The unit tests allow 5e-13 for a mean of the values from R and 1e-12 for a change. A level adds a change to a mean.
    // The comparison is false for NaN, so NaN fails too.
    require
        (abs (actual - expected) <= 2e-12)
        ("Expected " + fixedText "R" expected + ", found " + fixedText "R" actual + ".")

let checkPicture (labels: string array) (chart: ShapChart) =
    use file = new MemoryStream()
    chart.Layout().WriteSvg file
    file.Position <- 0L
    let picture = XElement.Load file
    let svg = picture.Name.Namespace

    // Each drawn label has a title with its text, and paths from the bundled font. Leave out the title and description
    // of the whole picture, because they repeat the labels even if the picture shows others.
    let drawn = picture.Elements().Descendants(svg + "title") |> Seq.map _.Value |> Seq.toArray

    for label in labels do
        require
            (drawn |> Array.exists (fun text -> text.Contains(label, StringComparison.Ordinal)))
            ("The picture does not show '" + label + "'.")

    require (picture.Descendants(svg + "path") |> Seq.isEmpty |> not) "The picture has no paths."
    let image = "data:image/svg+xml;base64," + Convert.ToBase64String(file.ToArray()) + "\""
    let page = HtmlContentWriter.Render chart
    require (page.Contains(image, StringComparison.Ordinal)) "The page has another picture."
    Console.Write(chart.ToString())

let probabilities =
    match Assembly.GetExecutingAssembly().GetManifestResourceStream "linear_models.json" with
    | null -> failwith "The program does not contain linear_models.json."
    | source ->
        use source = source
        use document = JsonDocument.Parse source

        let binomial =
            document.RootElement.GetProperty("cases").EnumerateArray()
            |> Seq.find (fun item -> item.GetProperty("name").GetString() = "binomial")

        [| for value in binomial.GetProperty("fittedValues").EnumerateArray() -> value.GetDouble() |]

// The starting value, the contributions of age and group, and the prediction, as probabilities. R lists ages 8, 10 and
// 12 within each group.
let expected age group =
    let neither = Array.average probabilities
    let ageOnly = (probabilities[age] + probabilities[age + 3] + probabilities[age + 6]) / 3.
    let groupOnly = Array.average probabilities[3 * group .. 3 * group + 2]
    let both = probabilities[3 * group + age]

    [| neither; (ageOnly - neither + both - groupOnly) / 2.; (groupOnly - neither + both - ageOnly) / 2.; both |]

let reference =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], "age"),
        ReadOnlySeries.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], "group"),
        ReadOnlySeries.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], "hits")
    )

let queries =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "B"; "A" |], "group"),
        ReadOnlySeries.Create([| 12.; 8. |], "age")
    )

let specification =
    let age = Formula.Continuous<float>("age", Center.Mean)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind reference

let fit = GeneralizedLinearModel.FitBinomial(specification, tolerance = 1e-13).GetFitOrThrow()
let result = FormulaShap.Exact(fit, reference, queries, PredictionScale.Probability)
let plots = ShapPlot.FromFormula(result, "Training rows")

let checkWaterfall row (expected: float array) (bars: string) =
    // The chart returns the probabilities and contributions of the result. Only its drawing multiplies them by 100.
    let waterfall = plots.CreateWaterfall row
    let steps = waterfall.Steps |> Seq.toArray
    same expected[0] waterfall.BaseValue
    same expected[3] waterfall.Prediction
    require (waterfall.BaseValue = result.BaseValues[row]) "The figure must start at the mean of the result."
    require (waterfall.Prediction = result.Predictions[row]) "The figure must end at the prediction."
    require (steps.Length = 2) "Each input has one step."

    for i in 0..1 do
        require (steps[i].Name = result.InputNames[i]) "Age has the larger change for both queries."
        same expected[i + 1] steps[i].Change
        require (steps[i].Change = result.GetValues(row)[i]) "The step must keep the change in the result."

    require (steps[0].Start = waterfall.BaseValue) "The first step must start at the mean."
    require (steps[1].Start = steps[0].End) "The second step must start where the first one ended."

    // The level where the bars meet comes from the reference, because the figure takes both bars from its own steps.
    same (expected[0] + expected[1]) steps[0].End
    same waterfall.Prediction steps[1].End

    Console.WriteLine(
        percent waterfall.BaseValue
        + " "
        + percent steps[0].Change
        + " "
        + percent steps[1].Change
        + " = "
        + percent waterfall.Prediction
    )

    // Both bars have the same direction, so one layer holds them.
    let table = waterfall.Figure.Prepare().GetTable bars
    let lower = steps |> Array.map (fun step -> 100. * min step.Start step.End)
    let upper = steps |> Array.map (fun step -> 100. * max step.Start step.End)
    require (Seq.toArray (table.Values<float> "lower") = lower) "A bar has the wrong lower end."
    require (Seq.toArray (table.Values<float> "upper") = upper) "A bar has the wrong upper end."

    waterfall
    |> checkPicture
        [|
            "Reference mean   " + fixedText "F2" (100. * expected[0]) + "%"
            "1. age   " + percent expected[1]
            "2. group   " + percent expected[2]
            "Prediction   " + fixedText "F2" (100. * expected[3]) + "%"
            "Probability of success"
            "Training rows (n = 9)"
        |]

// The first query has age 12 in group B, and the second has age 8 in group A.
checkWaterfall 0 (expected 2 1) "increases"
checkWaterfall 1 (expected 0 0) "decreases"

let distribution = plots.CreateDistribution()
let inputs = distribution.Inputs |> Seq.toArray
require (inputs |> Array.map _.Name = [| "age"; "group" |]) "Age has the larger mean."

let changes =
    [|
        for input in 0..1 do
            for row in 0..1 do
                result.GetValues(row)[input]
    |]

require
    (inputs |> Array.collect (fun input -> Seq.toArray input.Values) = changes)
    "The distribution must keep every signed contribution."

for input in inputs do
    same ((abs input.Values[0] + abs input.Values[1]) / 2.) input.MeanAbsoluteContribution
    require (input.Values[0] > 0. && input.Values[1] < 0.) "The two queries move in opposite directions."
    Console.WriteLine("mean size of " + input.Name + ": " + percent input.MeanAbsoluteContribution)

distribution |> checkPicture [| "age   15.75"; "Queries: 2"; "percentage points" |]

// The explanation of a sum against zeros is the row itself. Changes of +3 and -3 have a mean size of 3.
let zeros = Tensor.Create([| 0.; 0.; 0. |], ReadOnlySpan [| 1n; 3n |])
let rows = Tensor.Create([| 3.; 1.; -2.; -3.; 1.; 2. |], ReadOnlySpan [| 2n; 3n |])
let sum = Shap.Exact(Sum(), zeros, rows)
let dense = ShapPlot.FromDense(sum, [| "first"; "second"; "third" |], "Zeros", "kg")
let spread = dense.CreateDistribution()
let ranked = spread.Inputs |> Seq.toArray
require (ranked |> Array.map _.Name = [| "first"; "third"; "second" |]) "The inputs must follow their mean size."
require (Seq.toArray ranked[0].Values = [| 3.; -3. |]) "Both signs must remain."
require (ranked[0].MeanAbsoluteContribution = 3.) "The signs must not cancel in the mean size."
spread |> checkPicture [| "first   3.00"; "kg" |]

// The last step adds the changes that do not fit, with their signs, and still lists each one.
let short = dense.CreateWaterfall(0, maxInputs = 2)
let rest = short.Steps[1]
let members = rest.Members |> Seq.toArray
require (rest.Change = -1. && rest.End = 2. && short.Prediction = 2.) "The remainder must keep its sign."
require (members |> Array.map _.Name = [| "third"; "second" |]) "A member is missing."
require (members |> Array.map _.Value = [| -2.; 1. |]) "A member lost its sign."
short |> checkPicture [| "Other 2 inputs   -1.00"; "Zeros (n = 1)" |]
Console.WriteLine "signed changes of a sum: kept"
