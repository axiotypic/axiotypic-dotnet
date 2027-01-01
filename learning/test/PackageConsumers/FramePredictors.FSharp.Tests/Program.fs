// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Fits the attendance plan in docs/data-frames-plan.md, exchanges the saved predictor with C#, fits classifiers and
// explains a fitted formula. The package checks also publish this program trimmed, with Native AOT and for the browser,
// and every form must print the same lines. A calculated value is checked to a tolerance and printed with six decimals.
// A loaded predictor must give the same bits as the original.
//
// It uses no printf, no interpolated string, and no union or record of its own. All of them use reflection, and the
// trimmer and the Native AOT compiler both warn about it.

open System
open System.Globalization
open System.IO
open System.Reflection
open System.Text
open System.Text.Json
open Axiotypic.DataFrames
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Numerics.Serialization
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

let tolerance = 1e-12

let require condition (message: string) = if not condition then failwith message

let text (value: float) = value.ToString("R", CultureInfo.InvariantCulture)

let near (label: string) expected actual =
    // The comparison is false for NaN, so NaN fails too.
    require
        (abs (actual - expected) <= tolerance)
        (label + ": expected " + text expected + ", found " + text actual + ".")
    Console.WriteLine(label + ": " + actual.ToString("F6", CultureInfo.InvariantCulture))

let sameBits (label: string) (expected: float array) (actual: float array) =
    let bits = Array.map BitConverter.DoubleToInt64Bits
    require (bits expected = bits actual) (label + ": the bits differ.")

let rejects<'Error when 'Error :> exn> (label: string) (word: string) (action: unit -> unit) =
    let rejected =
        try
            action ()
            false
        with :? 'Error as error when error.Message.Contains(word, StringComparison.Ordinal) ->
            true

    require rejected (label + ": accepted.")
    Console.WriteLine(label + ": rejected")

let readResource (name: string) =
    match Assembly.GetExecutingAssembly().GetManifestResourceStream name with
    | null -> failwith ("The program does not contain " + name + ".")
    | source ->
        use source = source
        use copy = new MemoryStream()
        source.CopyTo copy
        copy.ToArray()

let save (predictor: FittedFrameRidge) =
    use file = new MemoryStream()
    predictor.Save file
    file.ToArray()

let load (file: byte array) =
    use source = new MemoryStream(file)
    FittedFrameRidge.Load source

let hours = Col.Named<float>("hours")
let site = Col.Named<string>("site")
let score = Col.Named<float>("score")
let caseId = Col.Named<string>("case")
let trainingHours = [| 0.; 2.; 0.; 2.; nan |]
let trainingScores = [| 5.; 8.; 6.; 7.; 6. |]

let training =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "case-001"; "case-002"; "case-003"; "case-004"; "case-005" |], "case"),
        ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create(trainingHours, "hours"),
        ReadOnlySeries.Create(trainingScores, "score")
    )

// The new visits have no score, and their columns are in another order.
let newVisits (hours: float array) (sites: string array) =
    ReadOnlyDataFrame.Create(ReadOnlySeries.Create(hours, "hours"), ReadOnlySeries.Create(sites, "site"))

let visits = newVisits [| nan; 2. |] [| " A "; "B" |]
let rmse = RegressionMetric(fun targets predictions -> Metrics.RootMeanSquaredError(targets, predictions))

let plan =
    Features
        .Combine(hours.ImputeMean().Standardize(), site.Trim().Treatment(reference = "A", levels = [| "A"; "B" |]))
        .Then(Regressors.Ridge(penalty = 1.))

// The mean is 1 and the population variance is 4/5, so two hours become 1 / √0.8. The indicators are exact.
let design = plan.Features.Fit(training, target = score, splitKey = caseId).Transform visits
near "missing hours, encoded" 0. design[0, 0]
near "two hours, encoded" (1. / sqrt 0.8) design[1, 0]
require (design[0, 1] = 0. && design[1, 1] = 1.) "The indicator of site B is wrong."

// The first equation for the intercept a and the effect b of site B is 5a + 2b = 32, and the second is 2a + 3b = 14. So a
// is 68/11 and b is 6/11. The slope of the hours adds 5/6 at two hours.
let fitted = plan.Fit(training, target = score, splitKey = caseId)
let predictions = fitted.Predict visits
near "site A, hours missing" (68. / 11.) predictions[0]
near "site B, two hours" (499. / 66.) predictions[1]

// The C# program must write the same bytes from the same rows. So each program reads what the other one writes.
let file = readResource "attendance-v2.frame"
require (file.AsSpan().SequenceEqual(ReadOnlySpan(save fitted))) "The saved predictor differs from the exchange file."
let loaded = load file
sameBits "the loaded predictor" predictions (loaded.Predict visits)
sameBits "the loaded predictor, saved again" predictions ((load (save loaded)).Predict visits)

// Version 0.26.0 wrote this file.
sameBits "the predictor from version 1" predictions ((load (readResource "attendance-v1.frame")).Predict visits)

// The last byte belongs to the checksum.
let damaged = Array.copy file
damaged[damaged.Length - 1] <- damaged[damaged.Length - 1] ^^^ 1uy
rejects<FormatException> "a damaged file" "" (fun () -> load damaged |> ignore)

// The file must hold no training row.
let contains (bytes: byte array) = file.AsSpan().IndexOf(ReadOnlySpan bytes) >= 0

require (fitted.TrainingData = SavedTrainingData.Derived) "The predictor must declare values derived from its rows."

for word in [| "case-00"; "score" |] do
    require (not (contains (Encoding.UTF8.GetBytes word))) ("The file contains '" + word + "'.")

for values in [| trainingHours; trainingScores |] do
    let bytes = values |> Array.take 2 |> Array.collect BitConverter.GetBytes
    require (not (contains bytes)) "The file contains a column."

// 995 more rows add fewer than 995 bytes, so the file cannot hold even one byte for each row.
let repeated = training.TakeRows(Array.init 1000 (fun row -> row % 5))
let added = (save (plan.Fit(repeated, score))).Length - file.Length
require (added < 995) ("995 more rows added " + string added + " bytes to the file.")
Console.WriteLine "training rows in the file: none"

// The only split trains on the first four rows, which give an intercept of 6.25, and tests case 005.
let split = Splits.FromAssignments [| -1; -1; -1; -1; 0 |]
let report = FrameValidation.CrossValidate(plan, training, score, split, rmse, splitKey = caseId)
near "held-out case 005" 6.25 report.Predictions[4]

// An extreme value in the held-out row must not reach the mean, the scale or a coefficient.
let holdOut extreme =
    let rows =
        training
            .WithColumn(ReadOnlySeries.Create([| 0.; 2.; 0.; 2.; extreme |], "hours"))
            .WithColumn(ReadOnlySeries.Create([| 5.; 8.; 6.; 7.; extreme |], "score"))

    let model = FrameValidation.CrossValidateWithModels(plan, rows, score, split, rmse).FoldModels[0]

    let unchanged =
        match model.Encoder.Features[0] with
        | :? FittedNumericFeature as numeric ->
            match numeric.Standardizer with
            | null -> false
            | scaler -> numeric.FillValue = 1. && scaler.Means[0] = 1. && scaler.Scales[0] = 1.
        | _ -> false

    require unchanged "The held-out row changed the training mean or scale."
    Array.append [| model.Model.Intercept |] (model.Model.Slopes.ToArray())

sameBits "the coefficients beside a held-out extreme" (holdOut 1000.) (holdOut -1000.)
Console.WriteLine "held-out extreme: no effect"

// Use the predictor from the file, because a program that predicts has no other.
let alone = loaded.Predict(newVisits [| nan |] [| "A" |])
let beside = loaded.Predict(newVisits [| nan; 1000. |] [| "A"; "A" |])
sameBits "missing hours beside an extreme" alone (Array.take 1 beside)
sameBits "missing hours and the training mean" alone (loaded.Predict(newVisits [| 1. |] [| "A" |]))
require (Array.isEmpty (loaded.Predict(newVisits [||] [||]))) "No rows must give no predictions."

let rejectsVisits label (word: string) (rows: ReadOnlyDataFrame) =
    rejects<ArgumentException> label word (fun () -> loaded.Predict rows |> ignore)

rejectsVisits "a missing column" "hours" (visits.DropColumns hours)
rejectsVisits "a missing site" "site" (newVisits [| 1. |] (Array.zeroCreate 1))
rejectsVisits "an unknown site" "site" (newVisits [| 1. |] [| "C" |])
rejectsVisits "infinite hours" "hours" (newVisits [| infinity |] [| "A" |])

// A reserved key gives an unknown site a column of its own. No training row has it, so its coefficient is zero.
let reservedPlan =
    Features
        .Combine(
            hours.ImputeMean().Standardize(),
            site.Trim().Treatment(reference = "A", levels = [| "A"; "B" |], unknownLevel = "other")
        )
        .Then(Regressors.Ridge(penalty = 1.))

let reserved = load (save (reservedPlan.Fit(training, score)))
let unknown = newVisits [| nan |] [| " C " |]
let row = reserved.Encoder.Transform unknown
require (row[0, 1] = 0. && row[0, 2] = 1.) "The unknown site must use the reserved column."
near "unknown site with a reserved key" (68. / 11.) (reserved.Predict(unknown)[0])

// The median of these hours is 5, the range is 8 and the quartiles are 3 and 7.
let checkSkewedHours label (branch: NumericFeature) scaling center scale =
    let rows =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| 1.; 3.; 5.; 7.; 9. |], "hours"),
            ReadOnlySeries.Create(trainingScores, "score")
        )

    let later = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| nan; 9.; 90. |], "hours"))
    let model = Features.Combine(branch).Then(Regressors.Ridge(penalty = 1.)).Fit(rows, score)
    let loaded = load (save model)

    let matches =
        match loaded.Encoder.Features[0] with
        | :? FittedNumericFeature as numeric ->
            numeric.Scaling = scaling && numeric.FillValue = 5. && numeric.Center = center && numeric.Scale = scale
        | _ -> false

    require matches ("The " + label + " are not those of the training hours.")
    let encoded = loaded.Encoder.Transform later
    near ("missing hours by " + label) ((5. - center) / scale) encoded[0, 0]
    near ("nine hours by " + label) ((9. - center) / scale) encoded[1, 0]
    near ("ninety hours by " + label) ((90. - center) / scale) encoded[2, 0]
    sameBits ("the predictor with " + label) (model.Predict later) (loaded.Predict later)

checkSkewedHours "quartiles" (hours.ImputeMedian().ScaleByInterquartileRange()) NumericScaling.InterquartileRange 5. 4.

checkSkewedHours "range" (hours.ImputeMedian().ScaleByRange()) NumericScaling.Range 1. 8.

let classifierPlan penalty =
    Features
        .Combine(
            hours.ImputeMean().Standardize(),
            site.Trim().Treatment(reference = "A", levels = [| "A"; "B" |], unknownLevel = "other")
        )
        .Then(Classifiers.Logistic(penalty, LabelRule(7., 2., threshold = 0.9), tolerance = 1e-13))

let reload (save: Stream -> unit) =
    use file = new MemoryStream()
    save file
    file.Position <- 0L
    FittedFrameLogistic.Load file

// The two visits mirror each other, so the penalty makes the difference between their log odds 2 ln 3. The hours carry
// 4/5 of it and the site 1/5. The label 7 marks a missed visit.
let missed = Col.Named<float>("missed")

let twoVisits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 3.; 1. |], "hours"),
        ReadOnlySeries.Create([| " B "; "A" |], "site"),
        ReadOnlySeries.Create([| 7.; 2. |], "missed")
    )

let classifier = (classifierPlan (0.625 / log 3.)).Fit(twoVisits, missed)

// The next visits have no outcome, and their columns are in another order. The mean fills the missing hours.
let nextVisits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "B"; "A"; " C " |], "site"),
        ReadOnlySeries.Create([| 3.; 1.; nan |], "hours")
    )

let chances = classifier.PredictProbabilities nextVisits
near "chance to miss, site B, three hours" 0.75 chances[0]
near "chance to miss, site A, one hour" 0.25 chances[1]
near "chance to miss, unknown site, hours missing" (1. / (1. + 3. ** 0.2)) chances[2]
let loadedClassifier = reload classifier.Save
sameBits "the loaded classifier" chances (loadedClassifier.PredictProbabilities nextVisits)

sameBits
    "the log odds of the loaded classifier"
    (classifier.PredictLogOdds nextVisits)
    (loadedClassifier.PredictLogOdds nextVisits)

rejects<ArgumentException> "a classifier without its site" "site" (fun () ->
    loadedClassifier.PredictLabels(nextVisits.DropColumns site) |> ignore)

// Three people made the same four visits. The last two visits have both outcomes, so their probability is 1/2. After
// training on one person, the first two have 3/4 and 1/4. After two people, the first probability p solves
// 8(1 - p) = ln(p / (1 - p)) / ln 3. The site says nothing about the outcome.
let people = [| 0; 0; 0; 0; 1; 1; 1; 1; 2; 2; 2; 2 |]
let threeTimes values = Array.replicate 3 values |> Array.concat

let peopleVisits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create(threeTimes [| 3.; 1.; nan; nan |], "hours"),
        ReadOnlySeries.Create(threeTimes [| "A"; "A"; "B"; "B" |], "site"),
        ReadOnlySeries.Create(threeTimes [| 7.; 2.; 2.; 7. |], "missed"),
        ReadOnlySeries.Create(people, "person")
    )

let person = Col.Named<int>("person")
let plans = [ classifierPlan (1. / log 3.); classifierPlan 2. ]

// No argument has a type here, so F# must choose the plan for two labels. The person is not a predictor.
let validateClassifier classifierPlan data target =
    FrameValidation.CrossValidate(
        ValidationScores ValidationScore.BrierScore,
        classifierPlan,
        data,
        target,
        Splits.GroupKFold(3, people)
    )

let heldOut = (validateClassifier plans[0] peopleVisits missed).Predictions

// With options, F# 11 needs the type of the plan or the target.
let validateWithoutPerson (classifierPlan: FrameLogisticPlan) data target =
    FrameValidation.CrossValidate(
        ValidationScores ValidationScore.BrierScore,
        classifierPlan,
        data,
        target,
        Splits.GroupKFold(3, people),
        splitKey = person
    )

require
    ((validateWithoutPerson plans[0] peopleVisits missed).Predictions = heldOut)
    "A split key that is no predictor changed the predictions."

// The name of the argument is enough for F# to choose the classifier for two labels.
let chainClassifier (inputs: FeaturePlan) named = inputs.Then(classifier = named)

require
    ((chainClassifier plans[0].Features (Classifiers.Logistic 1.)).Classifier.Penalty = 1.)
    "The plan has another classifier."

near "held-out chance to miss, one hour" (1. - heldOut[0]) heldOut[1]
near "held-out chance to miss, hours missing" 0.5 heldOut[2]

// A false alarm costs 4 and a miss costs 1, so it is best to flag only the first visit of each person and miss the last
// one. Both penalties cost the same, so the first one wins.
let search =
    ThresholdSearch(ValidationScore.TotalCost(LabelRule(7., 2.), falsePositiveCost = 4., falseNegativeCost = 1.))

let byPerson = Splits.GroupKFold(3, people, shuffle = false)

let withoutOne (rows: int seq) =
    let groups = rows |> Seq.map (fun row -> people[row]) |> Seq.toArray
    Splits.GroupKFold(2, groups, shuffle = false) :> ValidationSplit

let nested =
    FrameValidation.EvaluateThreshold(plans, peopleVisits, missed, byPerson, withoutOne, search, splitKey = person)

match nested.Selections[0].LabelRule with
| null -> failwith "The first fold has no rule."
| first -> near "threshold chosen without the first person" 0.75 first.Threshold

near "cost on held-out people" 3. nested.Outer.PooledScore
let chosen = FrameValidation.SelectThreshold(plans, peopleVisits, missed, byPerson, search, splitKey = person)
let cutoff = chosen.LabelRule.Threshold
near "chosen threshold" (1. - log (cutoff / (1. - cutoff)) / (8. * log 3.)) cutoff

// The saved selection holds the chosen rule. The plan's own threshold of 0.9 would flag nothing.
let lastVisits = newVisits [| 3.; 1. |] [| "C"; "B" |]
let loadedChoice = reload chosen.Save
require (chosen.BestIndex = 0 && loadedChoice.LabelRule = chosen.LabelRule) "The loaded classifier has another rule."

sameBits
    "the loaded selection"
    (chosen.ProbabilityModel.PredictProbabilities lastVisits)
    (loadedChoice.PredictProbabilities lastVisits)

sameBits "the decisions of the selection" [| 7.; 2. |] (chosen.PredictLabels lastVisits)
sameBits "the decisions of the loaded selection" [| 7.; 2. |] (loadedChoice.PredictLabels lastVisits)
sameBits "the decisions of the plan's own rule" [| 2.; 2. |] (chosen.ProbabilityModel.PredictLabels lastVisits)
Console.WriteLine "classifier: the saved selection keeps its decisions"

// The visits mirror each other around two hours. The standardized hours are -r, 0 and r with r = √1.5. Only the slopes of
// "on time" and "missed" differ from zero, by -b and b. With u = exp(b r) and an intercept of ln 2 for "late", the visit at
// one hour has the powers u, 2 and 1/u. This penalty makes u + 1/u = 6, so they add up to 8.
let u = 3. + 2. * sqrt 2.
let arrivalPenalty = 1.5 * (1. - sqrt 0.5) / log u
let classes = ClassLabels("on time", "late", "missed")
let arrival = Col.Named<string>("arrival")

let arrivalPlan penalty =
    Features
        .Combine(
            hours.ImputeMean().Standardize(),
            site.Trim().Treatment(reference = "A", levels = [| "A"; "B" |], unknownLevel = "other")
        )
        .Then(Classifiers.MultinomialLogistic(classes, penalty, tolerance = 1e-13))

let arrivals =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 1.; 2.; 3. |], "hours"),
        ReadOnlySeries.Create([| " A "; "A"; "A" |], "site"),
        ReadOnlySeries.Create([| "on time"; "late"; "missed" |], "arrival")
    )

let nextArrivals =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " C "; "A"; "A" |], "site"),
        ReadOnlySeries.Create([| nan; 3.; 1. |], "hours")
    )

let arrivalChances (model: FittedFrameMultinomialLogistic) =
    let values = Array.zeroCreate<float> 9
    model.PredictProbabilitiesInto(nextArrivals, Span values)
    values

let arrivalModel = (arrivalPlan arrivalPenalty).Fit(arrivals, arrival)
let threeChances = arrivalChances arrivalModel
near "chance to be late, unknown site, hours missing" 0.5 threeChances[1]
near "chance to miss, three hours" (u / 8.) threeChances[5]
near "chance to miss, one hour" (1. / (8. * u)) threeChances[8]

let loadedArrivals =
    use file = new MemoryStream()
    arrivalModel.Save file
    file.Position <- 0L
    FittedFrameMultinomialLogistic.Load file

require (loadedArrivals.Classes = classes) "The loaded classifier has other classes."
sameBits "the loaded classifier for several classes" threeChances (arrivalChances loadedArrivals)

require (loadedArrivals.PredictLabels nextArrivals = [| "late"; "missed"; "on time" |]) "The loaded labels are wrong."

rejects<ArgumentException> "several classes without the site" "site" (fun () ->
    loadedArrivals.PredictLabels(nextArrivals.DropColumns site) |> ignore)

// Three people made the same three visits. Two people have twice the loss, so twice the penalty gives the same fit.
let threePeople = [| 0; 0; 0; 1; 1; 1; 2; 2; 2 |]

let allArrivals =
    arrivals.TakeRows([| 0; 1; 2; 0; 1; 2; 0; 1; 2 |]).WithColumn(ReadOnlySeries.Create(threePeople, "person"))

let best =
    FrameValidation.SelectBest(
        ValidationScores ValidationScore.LogLoss,
        [ arrivalPlan 1000.; arrivalPlan (2. * arrivalPenalty) ],
        allArrivals,
        arrival,
        Splits.GroupKFold(3, threePeople, shuffle = false),
        splitKey = person
    )

require (best.BestIndex = 1) "The larger penalty must score worse."
near "held-out chance to miss" (u / 8.) best.Best.Probabilities[ReadOnlySpan<nativeint> [| 8n; 2n |]]
near "held-out log loss of three classes" ((log 2. - 2. * log (u / 8.)) / 3.) best.Best.PooledScore

// The worked example in docs/shap-plan.md. Each expected mean averages the probabilities that R fitted.
let reference =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], "age"),
        ReadOnlySeries.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], "group"),
        ReadOnlySeries.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], "hits")
    )

let query = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "B" |], "group"), ReadOnlySeries.Create([| 12. |], "age"))

let specification =
    let age = Formula.Continuous<float>("age", Center.Mean)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind reference

let fit = GeneralizedLinearModel.FitBinomial(specification, tolerance = 1e-13).GetFitOrThrow()

let probabilities =
    use document = JsonDocument.Parse(ReadOnlyMemory(readResource "linear_models.json"))

    let binomial =
        document.RootElement.GetProperty("cases").EnumerateArray()
        |> Seq.find (fun item -> item.GetProperty("name").GetString() = "binomial")

    [| for value in binomial.GetProperty("fittedValues").EnumerateArray() -> value.GetDouble() |]

let neither = Array.average probabilities
let ageOnly = (probabilities[2] + probabilities[5] + probabilities[8]) / 3.
let groupOnly = (probabilities[3] + probabilities[4] + probabilities[5]) / 3.
let both = probabilities[5]
let explanation = FormulaShap.Exact(fit, reference, query, PredictionScale.Probability)
require (explanation.InputNames.ToArray() = [| "age"; "group" |]) "The inputs must follow the formula."
near "mean probability" neither explanation.BaseValues[0]
near "contribution of age" ((ageOnly - neither + both - groupOnly) / 2.) (explanation.GetValues(0)[0])
near "contribution of group" ((groupOnly - neither + both - ageOnly) / 2.) (explanation.GetValues(0)[1])
near "probability" both explanation.Predictions[0]
