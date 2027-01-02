// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The package checks also publish this program for the browser, where it must print the same lines. The last bits of a
// result can differ there, so a result is checked to a tolerance and printed with six decimals.
//
// Keep formatting simple so the browser build can trim unused code.

open System
open System.Globalization
open Axiotypic
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

// Allow rounding in the linear predictors and the predicted means.
let tolerance = 1e-12

// The fits in the saved predictors stopped this close to the exact estimates.
let fitTolerance = 1e-7

let text (value: float) = value.ToString("R", CultureInfo.InvariantCulture)
let decimals (value: float) = value.ToString("F6", CultureInfo.InvariantCulture)
let list (format: float -> string) (values: float array) = String.Join(", ", Array.map format values)

let ages = [| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |]
let groups = [| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |]
let successCounts = [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |]
let trialCounts = Array.create 9 10
let age = Series.Create(ages, name = "age")
let group = Series.Create(groups, name = "group", categories = CategorySet<string>([| "C"; "A"; "B" |]))
let successes = Series.Create(successCounts, name = "successes")
let trials = Series.Create(trialCounts, name = "trials")

// A is the reference group. Each row is the intercept, age, B, C, age in B and age in C.
let names = [| "Intercept"; "age"; "group[B]"; "group[C]"; "age:group[B]"; "age:group[C]" |]
let matrix =
    [|
        [| 1.; 8.; 0.; 0.; 0.; 0. |]
        [| 1.; 10.; 0.; 0.; 0.; 0. |]
        [| 1.; 12.; 0.; 0.; 0.; 0. |]
        [| 1.; 8.; 1.; 0.; 8.; 0. |]
        [| 1.; 10.; 1.; 0.; 10.; 0. |]
        [| 1.; 12.; 1.; 0.; 12.; 0. |]
        [| 1.; 8.; 0.; 1.; 0.; 8. |]
        [| 1.; 10.; 0.; 1.; 0.; 10. |]
        [| 1.; 12.; 0.; 1.; 0.; 12. |]
    |]

let require condition message = if not condition then failwith message

// The coefficients give these log odds, row by row, with no rounding. The additive model has the first four
// columns of the crossed one.
let check (beta: float array) (logOdds: float array) label (spec: RegressionSpec) =
    let design = spec.Design
    let found = design.Schema.Columns |> Seq.map _.DisplayName |> Seq.toArray
    require (found = Array.truncate beta.Length names) (label + ": found the columns " + String.Join(", ", found) + ".")
    let rows = Array.init design.RowCount (fun row -> design.RowSpan(row).ToArray())
    require
        (rows = Array.map (Array.truncate beta.Length) matrix)
        (label + ": found the matrix " + String.Join("; ", Array.map (list text) rows) + ".")
    match spec.Response with
    | :? BinomialResponse as counts ->
        require
            (spec.Link = Link.Logit
             && counts.Successes.ToArray() = successCounts
             && counts.Trials.ToArray() = trialCounts)
            (label + ": the link or the counts differ.")
    | other -> failwith (label + ": found the response family " + other.Family.ToString() + ".")

    let coefficients = design.Schema.BindCoefficients(ReadOnlySpan<float>(beta))
    let eta = spec.LinearPredictor(coefficients)
    let means = spec.PredictMean(coefficients)
    require (Array.forall2 (fun x y -> abs (x - y) <= tolerance) eta logOdds) (label + ": unexpected log odds.")
    require (Array.map spec.InverseLink eta = means) (label + ": the inverse link differs.")
    let expected = logOdds |> Array.map (fun value -> 1. / (1. + exp -value))
    require
        (means.Length = expected.Length
         && Array.forall2 (fun mean value -> abs (mean - value) <= tolerance) means expected)
        (label + ": expected the predictions " + list text expected + ", found " + list text means + ".")

    Console.WriteLine(label + ": " + list decimals means)

let checkCrossed = check [| -2.5; 0.25; -4.; 2.; 0.5; -0.25 |] [| -0.5; 0.; 0.5; -0.5; 1.; 2.5; -0.5; -0.5; -0.5 |]

let checkAdditive = check [| -2.5; 0.25; 1.; -0.5 |] [| -0.5; 0.; 0.5; 0.5; 1.; 1.5; -1.; -0.5; 0. |]

let specFor predictors = Binomial(successes, trials).On(predictors, Link.Logit)
let a = Effect age
let g = Effect group
let spec = Intercept + Cross(age, group) |> specFor
spec |> checkCrossed "series Cross"
Intercept + a * g |> specFor |> checkCrossed "series Effect"
Intercept + a + g |> specFor |> checkAdditive "additive series"

let buildSpec includeInteraction =
    let builder = DesignMatrixBuilder().Intercept().Continuous(age).Categorical(group)

    if includeInteraction then builder.Interaction(age, group) |> ignore

    RegressionSpec(builder.Build(), Response.Binomial(successes, trials), Link.Logit)

buildSpec true |> checkCrossed "builder"
buildSpec false |> checkAdditive "additive builder"

// Arrays carry no names or categories, so the builder takes both.
let arrays =
    DesignMatrixBuilder()
        .Intercept()
        .Continuous("age", ReadOnlySpan<float>(ages))
        .Categorical("group", ReadOnlySpan<string>(groups), ReadOnlySpan<string>([| "A"; "B"; "C" |]))
        .Interaction("age", "group")
        .Build()
let arrayCounts = Response.Binomial(ReadOnlySpan<int>(successCounts), ReadOnlySpan<int>(trialCounts))
RegressionSpec(arrays, arrayCounts, Link.Logit) |> checkCrossed "builder from arrays"

let ageTerm = Formula.Continuous<float>("age")
let groupTerm = Formula.Categorical<string>("group")
let counts = Formula.Binomial("successes", "trials")
let observations = DataFrame()
observations.Add age
observations.Add group
observations.Add successes
observations.Add trials
Console.Write observations
let groupColumn = Col.Named<string>("group")
let ageColumn = Col.Named<float>("age")
let inputs = Frame.schema [ groupColumn; ageColumn ]
let bound = observations |> Frame.bind inputs
require (obj.ReferenceEquals(bound.Column(ageColumn), age)) "The binding must retain the age series."
require (obj.ReferenceEquals(bound.Column(groupColumn), group)) "The binding must retain the group series."
require (observations.Check(inputs, exact = true).Issues.Count = 2) "Both response columns are extra."
let selected =
    observations
        .SelectColumns(groupColumn, ageColumn)
        .WithColumn(successes)
        .WithColumn(trials)
        .TakeRows(observations.SelectRows(ageColumn.IsPresent()))
counts.On(Formula.Intercept + ageTerm * groupTerm, Link.Logit).Bind(selected) |> checkCrossed "selected frame"

let subset = selected.SliceRows(2, 2)
let byGroup = selected |> Frame.reconcileKeys JoinRelationship.ManyToOne groupColumn groupColumn subset
require
    (byGroup.PairCount = 6L && Seq.toList byGroup.LeftOnly.Indices = [ 6; 7; 8 ] && byGroup.MatchedRight.Count = 2)
    "Only group C is missing from the subset."
let keys: (ColumnRef * ColumnRef) list = [ ageColumn, ageColumn; groupColumn, groupColumn ]
let byAgeAndGroup = selected |> Frame.reconcileKeysOn JoinRelationship.OneToOne keys subset
require
    (byAgeAndGroup.PairCount = 2L
     && Seq.toList byAgeAndGroup.MatchedLeft.Indices = [ 2; 3 ]
     && byAgeAndGroup.RightOnly.Count = 0)
    "Each age and group in the subset must identify one row."

let pairs = selected.SelectColumns(groupColumn, ageColumn)
let full =
    pairs.SliceRows(0, 2)
    |> Frame.joinOnWithPositions JoinKind.Full JoinRelationship.OneToOne 3 keys (pairs.SliceRows(1, 2))
require
    (Seq.toList full.LeftRows = [ 0; 1; -1 ]
     && Seq.toList full.RightRows = [ -1; 0; 1 ]
     && Seq.toList (full.Frame.Column(ageColumn)) = [ 8.; 10.; 12. ])
    "A full join must retain all three ages and both sets of positions."

let right =
    pairs.SliceRows(0, 2)
    |> Frame.joinOnWithPositions JoinKind.Right JoinRelationship.OneToOne 2 keys (pairs.SliceRows(1, 2))
require
    (Seq.toList right.LeftRows = [ 1; -1 ]
     && Seq.toList right.RightRows = [ 0; 1 ]
     && Seq.toList (right.Frame.Column(ageColumn)) = [ 10.; 12. ])
    "A right join must retain both ages from the second slice in order."

let at (minute: int) = DateTimeOffset(2024, 2, 29, 9, minute, 0, TimeSpan.Zero)
let clinic =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "A"; "B"; "A"; "A"; "A"; "C"; "A" |], "participant"),
        ReadOnlySeries.Create(Array.map at [| 4; 5; 6; 9; 10; 6; 13 |], "visited")
    )
let readings =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "A"; "B"; "A"; "A"; "A" |], "participant"),
        ReadOnlySeries.Create(Array.map at [| 1; 4; 6; 6; 12 |], "measured"),
        ReadOnlySeries.Create([| 98.; 85.; 97.; 96.; 99. |], "pressure")
    )
    |> Frame.withColumn (Col.Named<DateTimeOffset>("measured").AllowMissing())
let participant = Col.Named<string>("participant")
let latest =
    clinic
    |> Frame.joinAsOf
        ExactTimeHandling.Exclude
        (TimeSpan.FromMinutes 3.)
        7
        (Col.Named<DateTimeOffset>("visited"))
        (Col.Named<NaValue<DateTimeOffset>>("measured"))
        [ (participant, participant) ]
        readings
require
    (Seq.toList latest.LeftRows = [ 0..6 ]
     && Seq.toList latest.RightRows = [ 0; 1; -1; 3; -1; -1; 4 ]
     && latest.Frame.Column<float>("pressure")[3] = 96.)
    "Each visit must match the latest earlier reading of the same participant within three minutes."

counts.On(Formula.Intercept + ageTerm * groupTerm, Link.Logit).Bind(observations) |> checkCrossed "frame formula"
counts.On(Formula.Intercept + ageTerm + groupTerm, Link.Logit).Bind(observations)
|> checkAdditive "additive frame formula"

let readAge = ReadOnlySeries.Create(ages, name = "age")
let readGroup =
    ReadOnlySeries.Create(groups, name = "group", categories = ReadOnlyCategorySet.Create<string>([| "C"; "A"; "B" |]))
Intercept + Cross(readAge, readGroup) |> specFor |> checkCrossed "read-only series"

spec.Without(spec.Design.Schema.Interaction("age", "group")) |> checkAdditive "interaction removed"

let load label (resource: string) =
    use file =
        match Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream resource with
        | null -> failwith (label + ": the program has no file with this name.")
        | stream -> stream

    RegressionPredictor.Load file

let checkSaved label resource (expected: float array) (frame: ReadOnlyDataFrame) =
    let predictor = load label resource
    let means = predictor.Predict frame

    require
        (means.Length = expected.Length
         && Array.forall2 (fun mean value -> abs (mean - value) <= fitTolerance) means expected)
        (label + ": expected the predictions " + list text expected + ", found " + list text means + ".")

    Console.WriteLine(label + " on the scale " + predictor.DefaultScale.ToString() + ": " + list decimals means)

// Another program fitted these models and saved them. This one has no package that fits.
// The mean of the line is 3 + 1.5 x + shift.
ReadOnlyDataFrame.Create(
    ReadOnlySeries.Create([| 3; -3 |], name = "shift"),
    ReadOnlySeries.Create([| 0.0; 1.0 |], name = "x")
)
|> checkSaved "saved line" "line" [| 6.0; 1.5 |]

// Site a had two visits in 4 hours, and b had nine in 3 hours.
ReadOnlyDataFrame.Create(
    ReadOnlySeries.Create([| "b"; "a" |], name = "site"),
    ReadOnlySeries.Create([| 2; 10 |], name = "hours")
)
|> checkSaved "saved visits" "visits" [| 6.0; 5.0 |]

// The means of the four schools are 1, 3, 5 and 7. Each moves 5% of its distance to their mean, 4.
ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "West"; "North" |], name = "school"))
|> checkSaved "saved schools" "schools" [| 6.85; 1.15 |]

// This one has two draws of a Bayesian model, with weights of 1/4 and 3/4. After 0.5 hours the log odds in class b are 0.55 and
// 0.8. Two hours before the start they are -3.5 and -3 in class a.
let logistic logOdds = 1. / (1. + exp -logOdds)
let inDraws = [| [| logistic 0.55; logistic 0.8 |]; [| logistic -3.5; logistic -3. |] |]

let students =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 0.5; -2. |], name = "hours"),
        ReadOnlySeries.Create([| "b"; "a" |], name = "class"),
        ReadOnlySeries.Create([| 10; 10 |], name = "sat")
    )

students |> checkSaved "saved classes" "classes" (inDraws |> Array.map (fun row -> 0.25 * row[0] + 0.75 * row[1]))

let classes = load "draws of the classes" "classes"
let foundDraws = classes.PredictDraws students

// The model calculated the weights from logs, so they are rounded.
require
    (classes.Source = PredictorSource.Posterior
     && foundDraws.DrawCount = 2
     && Array.forall2 (fun weight value -> abs (weight - value) <= tolerance) (foundDraws.Weights()) [| 0.25; 0.75 |])
    "The predictor of the classes must have two draws with weights of 1/4 and 3/4."

inDraws
|> Array.iteri (fun row expected ->
    let found = foundDraws.Row(row).ToArray()

    require
        (found.Length = expected.Length
         && Array.forall2 (fun mean value -> abs (mean - value) <= fitTolerance) found expected)
        ("Expected the draws " + list text expected + ", found " + list text found + "."))

let checkIntervals label resource kind (expected: (float * float) array) (frame: ReadOnlyDataFrame) =
    let intervals = (load label resource).PredictIntervals(frame, level = 0.9)
    require (intervals.Kind = kind && intervals.RowCount = expected.Length) (label + ": the kind or the rows differ.")

    expected
    |> Array.iteri (fun row (lower, upper) ->
        require
            (abs (intervals.Lower[row] - lower) <= 10. * fitTolerance
             && abs (intervals.Upper[row] - upper) <= 10. * fitTolerance)
            (label + ": expected the limits " + list text [| lower; upper |] + "."))

// At a level of 0.9 each tail has less weight than either draw, so the limits are the two draws.
let drawLimits = inDraws |> Array.map (fun row -> Array.min row, Array.max row)
students |> checkIntervals "intervals of the classes" "classes" IntervalKind.Credible drawLimits

// The standard error of a log rate is one over the square root of the count, and 1.6448536 is the 95% point of the normal
// distribution.
let factor = exp (1.6448536269514722 / 3.)

ReadOnlyDataFrame.Create(
    ReadOnlySeries.Create([| "b" |], name = "site"),
    ReadOnlySeries.Create([| 2 |], name = "hours")
)
|> checkIntervals "intervals of the visits" "visits" IntervalKind.Confidence [| 6. / factor, 6. * factor |]
