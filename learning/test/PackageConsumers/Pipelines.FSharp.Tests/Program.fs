// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Trains each model, saves it, loads it and predicts. The package checks also publish this program trimmed, with Native
// AOT and for the browser, and every form must print the same lines. The last bits of a sum can depend on the vector
// instructions that a form uses, so a result is checked to a tolerance and printed with six decimals.
//
// It uses no printf, no interpolated string, and no union or record of its own. All of them use reflection, and the
// trimmer and the Native AOT compiler both warn about it.

open System
open System.Globalization
open System.IO
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Numerics.Serialization

let tolerance = 1e-12

let text (value: float) = value.ToString("R", CultureInfo.InvariantCulture)

let near (label: string) expected actual =
    // The comparison is false for NaN, so NaN fails too.
    if not (abs (actual - expected) <= tolerance) then
        failwith (label + ": expected " + text expected + ", found " + text actual + ".")

    Console.WriteLine(label + ": " + actual.ToString("F6", CultureInfo.InvariantCulture))

let matrix columns (values: 'T array) =
    Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint (values.Length / columns); nativeint columns |]))

let check label expected kept (rows: Tensor<float>) (model: FittedPipeline<'Model>) =
    // Save first, because a prediction can change the state that the file holds.
    use file = new MemoryStream()
    model.Save file
    let prediction = model.Predict(rows)[0]
    near label expected prediction

    let same (loaded: FittedPipeline<'Loaded>) =
        let bits = BitConverter.DoubleToInt64Bits(loaded.Predict(rows)[0])

        if bits <> BitConverter.DoubleToInt64Bits prediction || loaded.TrainingData <> kept then
            failwith (label + ": the loaded pipeline differs from the saved one.")

    file.Position <- 0L
    same (Pipeline.Load<'Model> file)
    file.Position <- 0L
    same (Pipeline.Load<IRegressionModel> file)

// The check in docs/machine-learning-plan.md: predict at 2 from three rows.
let x = matrix 1 [| -1.; 0.; 1. |]
let y = [| 1.; 4.; 4. |]
let query = matrix 1 [| 2. |]
let start = Pipeline.Start(Transforms.Standardize())

start.Then(Regressors.Ridge(penalty = 3.)).Fit(x, y) |> check "ridge" 4.5 SavedTrainingData.Derived query

start.Then(Regressors.OrdinaryLeastSquares()).Fit(x, y) |> check "least squares" 6. SavedTrainingData.None query

start.Then(Regressors.Mean()).Fit(x, y) |> check "mean" 3. SavedTrainingData.None query

// The slopes are 2 and 2/3. They cancel on this row, so the model solves again from exact sums. The answer is 1.
let factorial = matrix 2 [| -1.; -1.; -1.; 1.; 1.; -1.; 1.; 1.; -1.; -1.; -1.; 1.; 1.; -1.; 1.; 1. |]
let large = Math.ScaleB(1., 100)

start.Then(Regressors.Ridge(penalty = 4.)).Fit(factorial, [| -3.; -1.; 3.; 5.; -3.; -1.; 3.; 5. |])
|> check "ridge with cancellation" 1. SavedTrainingData.Derived (matrix 2 [| large; -3. * large |])

// Both columns have Σx² = 4 and mean 0, and Σxy is 12 and 4. So the lasso slopes are (12 − 6) / 4 and 0. With a ratio of
// 0.5, they are (12 − 6) / (4 + 6) and 0. The mean of the targets is 5.
let factors = matrix 2 [| -1.; -1.; -1.; 1.; 1.; -1.; 1.; 1. |]
let corner = matrix 2 [| 1.; 1. |]
let lasso = Regressors.Lasso(penalty = 6.).Fit(factors, [| 1.; 3.; 7.; 9. |])
lasso.Predict(corner)[0] |> near "lasso" 6.5
let net = Regressors.ElasticNet(penalty = 12., l1Ratio = 0.5).Fit(factors, [| 1.; 3.; 7.; 9. |])
net.Predict(corner)[0] |> near "elastic net" 5.6

// Rows wide enough to use vector instructions. The targets are 1 + Σ(j + 1)xⱼ with no noise, so least squares finds that
// rule. A new row of ones gives 1 + 45.
let width = 9
let feature row column = float (row * (column + 3) * (column + 5) % 41) / 41.
let wide = [| for row in 0..39 -> Array.init width (feature row) |]

let sums =
    wide
    |> Array.map (fun row ->
        Array.fold2 (fun sum column value -> sum + float (column + 1) * value) 1. [| 0 .. width - 1 |] row)

start.Then(Regressors.OrdinaryLeastSquares()).Fit(matrix width (Array.concat wide), sums)
|> check "nine features" 46. SavedTrainingData.None (matrix width (Array.create width 1.))

// The first example again, from a sparse matrix, then without scaling. There the slope is 3 / (2 + 1).
let toSparse (values: Tensor<float>) =
    let dense = values.AsReadOnlyTensorSpan()
    SparseMatrix.FromDense &dense

let checkSparse
    label
    expected
    (save: Stream -> unit)
    (load: Stream -> #ISparseRegressionModel)
    (model: ISparseRegressionModel)
    =
    use file = new MemoryStream()
    save file
    let prediction = model.Predict(toSparse query)[0]
    near label expected prediction
    file.Position <- 0L
    let bits = BitConverter.DoubleToInt64Bits((load file).Predict(toSparse query)[0])

    if bits <> BitConverter.DoubleToInt64Bits prediction then
        failwith (label + ": the loaded model differs from the saved one.")

let scaled =
    SparsePipeline
        .Start(Transforms.ScaleSparse())
        .Then(Regressors.SparseRidge(penalty = 3.))
        .Fit(toSparse x, ReadOnlySpan y)

checkSparse "sparse ridge with scaling" 4.5 scaled.Save SparsePipeline.Load<ISparseRegressionModel> scaled
let unscaled = Regressors.SparseRidge(penalty = 1.).Fit(toSparse x, ReadOnlySpan y)
checkSparse "sparse ridge" 5. unscaled.Save SparseRidgeRegressionModel.Load unscaled

// Counts of one word, in documents that write it in three ways. The slope is 1 / (1/2 + 1/2) and the intercept 5/2.
let documents = [ "Caf\u00e9"; "" ]
let newDocuments = [ "CAFE\u0301 caf\u00e9!"; "tea" ]

let textModel =
    TextPipeline
        .Start(Transforms.CountWords())
        .Then(Regressors.SparseRidge(penalty = 0.5))
        .Fit(documents, ReadOnlySpan [| 3.; 1. |])

let textPredictions = textModel.Predict newDocuments
near "two known words" 3.5 textPredictions[0]
near "no known word" 1.5 textPredictions[1]

let textFile = new MemoryStream()
textModel.Save textFile
textFile.Position <- 0L
let loadedText = TextPipeline.Load<SparseRidgeRegressionModel> textFile

if not ((loadedText.Predict newDocuments).AsSpan().SequenceEqual(ReadOnlySpan textPredictions)) then
    failwith "documents: the loaded pipeline differs from the saved one."

// A classifier, on dense features, after column scales, on documents and alone. The rows mirror each other, so a slope
// of ln 3 gives the probabilities 1/4 and 3/4, and this penalty makes it the best one. The label 7 is the positive one.
let rule = LabelRule(positiveLabel = 7., negativeLabel = 2., threshold = 0.7)
let logistic = Classifiers.Logistic(0.5 / log 3., rule, tolerance = 1e-13)
let ages = matrix 1 [| -1.; 1. |]
let sparseAges = toSparse ages
let passed = [| 2.; 7. |]

let checkClassifier
    label
    (save: Stream -> unit)
    (load: Stream -> 'Model)
    (probabilities: 'Model -> float array)
    (labels: 'Model -> float array)
    (model: 'Model)
    =
    use file = new MemoryStream()
    save file
    let expected = probabilities model
    near label 0.75 expected[1]
    near (label + ", first row") 0.25 expected[0]
    file.Position <- 0L
    let loaded = load file
    let same (left: float array) (right: float array) = left.AsSpan().SequenceEqual(ReadOnlySpan right)

    if
        not (same (probabilities loaded) expected)
        || not (same (labels loaded) passed)
        || not (same (labels model) passed)
    then
        failwith (label + ": the loaded classifier differs from the saved one.")

let classifier = start.Then(logistic).Fit(ages, passed)

classifier
|> checkClassifier
    "classifier"
    classifier.Save
    Pipeline.LoadClassifier<LogisticClassificationModel>
    _.PredictProbabilities(ages)
    _.PredictLabels(ages)

let sparseClassifier =
    SparsePipeline.Start(Transforms.ScaleSparse()).Then(logistic).Fit(sparseAges, ReadOnlySpan passed)

sparseClassifier
|> checkClassifier
    "sparse classifier with scaling"
    sparseClassifier.Save
    SparsePipeline.LoadClassifier<LogisticClassificationModel>
    _.PredictProbabilities(sparseAges)
    _.PredictLabels(sparseAges)

// One document has no word and the other has a word twice. The counts 0 and 2 mirror each other around their mean, as
// the ages do, so the probabilities are 1/4 and 3/4 again.
let notes = [ ""; newDocuments[0] ]

let textClassifier = TextPipeline.Start(Transforms.CountWords()).Then(logistic).Fit(notes, ReadOnlySpan passed)

textClassifier
|> checkClassifier
    "text classifier"
    textClassifier.Save
    TextPipeline.LoadClassifier<LogisticClassificationModel>
    _.PredictProbabilities(notes)
    _.PredictLabels(notes)

let classifierAlone = logistic.Fit(sparseAges, ReadOnlySpan passed)

classifierAlone
|> checkClassifier
    "sparse classifier"
    classifierAlone.Save
    LogisticClassificationModel.Load
    _.PredictProbabilities(sparseAges)
    _.PredictLabels(sparseAges)

// A classifier for documents. Three customers sent the same four messages, which hold one word 2, 0, 1 and 1 times. The
// last two have both labels, so their probability is 1/2. After training on one customer the slope is ln 3, which gives
// the first two 3/4 and 1/4. After two customers, the first probability p solves 4(1 - p) = ln(p / (1 - p)) / (2 ln 3).
let messages = List.replicate 3 [ "Late, late!"; ""; "late"; "LATE" ] |> List.concat
let urgent = Array.replicate 3 [| 7.; 2.; 2.; 7. |] |> Array.concat
let customers = [| 0; 0; 0; 0; 1; 1; 1; 1; 2; 2; 2; 2 |]
let strict = LabelRule(positiveLabel = 7., negativeLabel = 2., threshold = 0.9)

let plans =
    [
        for penalty in [ 0.5 / log 3.; 1. ] ->
            TextPipeline.Start(Transforms.CountWords()).Then(Classifiers.Logistic(penalty, strict, tolerance = 1e-13))
    ]

let unseen =
    Validation.CrossValidate(
        plans[0],
        ValidationScores ValidationScore.LogLoss,
        messages,
        urgent,
        Splits.FromAssignments [| -1; -1; -1; -1; 0; 0; 0; 0; 0; 0; 0; 0 |]
    )

near "held-out message, known word twice" 0.75 unseen.Predictions[4]
near "held-out message, empty" 0.25 unseen.Predictions[5]
near "held-out message, known word once" 0.5 unseen.Predictions[6]

// A false alarm costs 4 and a miss costs 1, so it is best to flag only the first message of each customer and miss the
// last one. Both penalties cost the same, so the first one wins.
let cost = ThresholdSearch(ValidationScore.TotalCost(LabelRule(7., 2.), falsePositiveCost = 4., falseNegativeCost = 1.))

let byCustomer = Splits.GroupKFold(3, customers, shuffle = false)

let withoutOne (rows: int seq) =
    let groups = rows |> Seq.map (fun row -> customers[row]) |> Seq.toArray
    Splits.GroupKFold(2, groups, shuffle = false) :> ValidationSplit

let nested = Validation.EvaluateThreshold(plans, messages, urgent, byCustomer, withoutOne, cost)

match nested.Selections[0].LabelRule with
| null -> failwith "The first fold has no rule."
| first -> near "threshold chosen without the first customer" 0.75 first.Threshold

near "cost on held-out customers" 3. nested.Outer.PooledScore
let chosen = Validation.SelectThreshold(plans, messages, urgent, byCustomer, cost)
let cutoff = chosen.LabelRule.Threshold
near "chosen threshold" (1. - log (cutoff / (1. - cutoff)) / (8. * log 3.)) cutoff

// The saved selection holds the chosen rule. The plan's own threshold of 0.9 would flag nothing.
let nextMessages = [ "late LATE"; "unknown words"; "" ]
let flags = [| 7.; 2.; 2. |]
let selectionFile = new MemoryStream()
chosen.Save selectionFile
selectionFile.Position <- 0L
let loadedSelection = TextPipeline.LoadClassifier<LogisticClassificationModel> selectionFile
let sameValues (left: float array) (right: float array) = left.AsSpan().SequenceEqual(ReadOnlySpan right)

if
    chosen.BestIndex <> 0
    || loadedSelection.LabelRule <> chosen.LabelRule
    || not (
        sameValues
            (loadedSelection.PredictProbabilities nextMessages)
            (chosen.ProbabilityModel.PredictProbabilities nextMessages)
    )
    || not (sameValues (loadedSelection.PredictLabels nextMessages) flags)
    || not (sameValues (chosen.PredictLabels nextMessages) flags)
    || not (sameValues (chosen.ProbabilityModel.PredictLabels nextMessages) [| 2.; 2.; 2. |])
then
    failwith "text classifier: the loaded selection differs from the saved one."

Console.WriteLine "text classifier: the saved selection keeps its decisions"

// Three classes with the shares 1/2, 1/4 and 1/4. The loss is 1.5 ln 2, and every prediction is A.
let classes = ClassLabels("A", "B", "C")
let observed = [| "A"; "A"; "B"; "C" |]
let classRows = matrix 1 [| 1.; 2.; 3.; 4. |]
let shares = Classifiers.ClassShares classes
let fittedShares = shares.Fit(classRows, observed)
let classChances = fittedShares.PredictProbabilities classRows
near "class share" 0.25 (Seq.last classChances)
near "class log loss" (1.5 * log 2.) (Metrics.MulticlassLogLoss(observed, classChances, classes))
let decisions = Metrics.MulticlassDecisionsFromLabels(observed, fittedShares.PredictLabels classRows, classes)
near "class accuracy" 0.5 decisions.Accuracy
near "B predicted as A" 1. (float (decisions.GetCount("B", "A")))

// One model for each class gives the same shares, and they already add up to 1.
let oneVersusRest = Classifiers.OneVersusRest(classes, Classifiers.PositiveShare()).Fit(classRows, observed)
near "one versus rest" 0.25 (Seq.last (oneVersusRest.PredictProbabilities classRows))
near "log odds of one class" (-log 3.) (Seq.last (oneVersusRest.PredictLogOdds classRows))
near "separate models" 0.5 (Array.head (oneVersusRest.Models[0].PredictProbabilities classRows))

// Hold out only the first A, then only the first B. Each has a share of 1/4 in the other four rows.
let folds =
    Validation.CrossValidate(
        ValidationScores(ValidationScore.LogLoss),
        shares,
        matrix 1 [| 1.; 2.; 3.; 4.; 5. |],
        [| "A"; "B"; "A"; "C"; "B" |],
        Splits.FromAssignments [| 0; 1; -1; -1; -1 |]
    )

near "held-out class share" 0.25 folds.Probabilities[ReadOnlySpan<nativeint> [| 1n; 1n |]]
near "held-out class log loss" (2. * log 2.) folds.PooledScore

// A classifier for three classes, where each class has its own column. By symmetry the slopes on the standardized columns
// are a(1 - 1/3) for the class of the column and -a/3 for the others. The loss and the penalty add up to
// 3 ln(1 + 2 exp(-3a/sqrt 2)) + penalty a^2. With this penalty the minimum is at a = sqrt 2 ln 2 / 3, which gives the class
// of a row the probability 1/2 and each of the others 1/4.
let declared = ClassLabels("C", "A", "B")
let rowClasses = [| "B"; "C"; "A" |]
let indicators = [| 0.; 0.; 1.; 1.; 0.; 0.; 0.; 1.; 0. |]

let classPlans: IMulticlassClassifier<_> list =
    [
        for penalty in [ 1000.; 27. / (8. * log 2.) ] ->
            start.Then(Classifiers.MultinomialLogistic(declared, penalty, tolerance = 1e-13))
    ]

let checkMulticlass label rows (save: Stream -> unit) (load: Stream -> #IMulticlassClassificationModel) model =
    let probabilities (model: IMulticlassClassificationModel) = Array.ofSeq (model.PredictProbabilities rows)
    let expected = probabilities model
    near label 0.5 expected[2]
    near (label + ", another class") 0.25 expected[0]
    use file = new MemoryStream()
    save file
    file.Position <- 0L
    let loaded = load file

    if loaded.Classes <> declared || probabilities loaded <> expected || loaded.PredictLabels rows <> rowClasses then
        failwith (label + ": the loaded classifier differs from the saved one.")

let multiclassPlan = start.Then(Classifiers.MultinomialLogistic(declared, 27. / (8. * log 2.), tolerance = 1e-13))
let multiclass = multiclassPlan.Fit(matrix 3 indicators, rowClasses)

multiclass
|> checkMulticlass
    "three classes"
    (matrix 3 indicators)
    multiclass.Save
    Pipeline.LoadMulticlassClassifier<MultinomialLogisticClassificationModel>

multiclass.Model
|> checkMulticlass
    "three classes, model alone"
    (multiclass.Standardizer.Transform(matrix 3 indicators))
    multiclass.Model.Save
    MultinomialLogisticClassificationModel.Load

// Without a type for the classifier, F# must still infer the one for two labels.
let standardizeNamed classifier = start.Then(classifier = classifier)
let standardizeStatic classifier = ClassificationPipelineExtensions.Then(start, classifier)
let standardizeClasses classifier = start.Then(multiclassClassifier = classifier)
let fourRows = matrix 1 [| 5.; 6.; 7.; 8. |]

for untyped in [ standardizeNamed (Classifiers.PositiveShare()); standardizeStatic (Classifiers.PositiveShare()) ] do
    let chances = untyped.Fit(fourRows, [| 0.; 0.; 1.; 0. |]).PredictProbabilities fourRows
    near "untyped classifier for two labels" 0.25 chances[0]

let untypedClasses = (standardizeClasses (Classifiers.ClassShares declared)).Fit(matrix 3 indicators, rowClasses)
if untypedClasses.Classes <> declared then failwith "untyped classifier for several classes: wrong classes."

// Twice the rows, so that each fold can train on every class. The weaker penalty wins.
let search =
    Validation.SelectBest(
        ValidationScores ValidationScore.LogLoss,
        classPlans,
        matrix 3 (Array.append indicators indicators),
        Array.append rowClasses rowClasses,
        Splits.KFold(2, shuffle = false)
    )

near "best of two penalties" 1. (float search.BestIndex)
near "held-out log loss" (log 2.) search.Best.PooledScore

// The same rows as a sparse matrix, without the standardization. The slopes on each column are a for its class and -a/2 for
// the others. With this penalty the minimum is at a = 2 ln 2 / 3, which gives the same probabilities as above. A row with
// no entries is as likely to be in any class, and the tie goes to the class declared first.
let sparseClasses =
    Classifiers
        .MultinomialLogistic(declared, 3. / (4. * log 2.), tolerance = 1e-13)
        .Fit(toSparse (matrix 3 indicators), rowClasses)

let sparseRows = toSparse (matrix 3 [| 0.; 0.; 1.; 0.; 0.; 0. |])
let sparseProbabilities = Array.ofSeq (sparseClasses.PredictProbabilities sparseRows)
near "three classes, sparse" 0.5 sparseProbabilities[2]
near "three classes, sparse, another class" 0.25 sparseProbabilities[0]
near "three classes, sparse, no entries" (1. / 3.) sparseProbabilities[5]

if sparseClasses.PredictLabels sparseRows <> [| "B"; "C" |] then failwith "three classes, sparse: wrong labels."

// Each fold trains on the same three rows, so every held-out row has the probability 1/2 again.
let sparseReport =
    Validation.CrossValidate(
        ValidationScores ValidationScore.LogLoss,
        Classifiers.MultinomialLogistic(declared, 3. / (4. * log 2.), tolerance = 1e-13),
        toSparse (matrix 3 (Array.append indicators indicators)),
        Array.append rowClasses rowClasses,
        Splits.KFold(2, shuffle = false),
        FitOptions(MaxDegreeOfParallelism = 2)
    )

near "three classes, sparse, held-out log loss" (log 2.) sparseReport.PooledScore

// The same rows as documents of one word each. The words are columns in the order apple, bread, cake. A document without a
// known word is as likely to be in any class.
let orders = [ "cake"; "apple"; "bread" ]

let orderPlans =
    [
        for penalty in [ 1000.; 3. / (4. * log 2.) ] ->
            TextPipeline
                .Start(Transforms.CountWords())
                .Then(Classifiers.MultinomialLogistic(declared, penalty, tolerance = 1e-13))
    ]

let orderSearch =
    Validation.SelectBest(
        ValidationScores ValidationScore.LogLoss,
        orderPlans,
        orders @ orders,
        Array.append rowClasses rowClasses,
        Splits.KFold(2, shuffle = false)
    )

near "three classes, documents, best of two penalties" 1. (float orderSearch.BestIndex)
near "three classes, documents, held-out log loss" (log 2.) orderSearch.Best.PooledScore
let orderModel = orderPlans[1].Fit(orders, rowClasses)
let orderProbabilities = Array.ofSeq (orderModel.PredictProbabilities [ "Cake!"; "unknown" ])
near "three classes, documents" 0.5 orderProbabilities[2]
near "three classes, documents, another class" 0.25 orderProbabilities[0]
near "three classes, documents, unknown word" (1. / 3.) orderProbabilities[5]

let orderFile = new MemoryStream()
orderModel.Save orderFile
orderFile.Position <- 0L
let loadedOrders = TextPipeline.LoadMulticlassClassifier<MultinomialLogisticClassificationModel> orderFile

if
    loadedOrders.Classes <> declared
    || not (sameValues (Array.ofSeq (loadedOrders.PredictProbabilities [ "Cake!"; "unknown" ])) orderProbabilities)
    || loadedOrders.PredictLabels [ "Cake!"; "unknown" ] <> [| "B"; "C" |]
    || orderModel.PredictLabels [ "Cake!"; "unknown" ] <> [| "B"; "C" |]
then
    failwith "three classes, documents: the loaded classifier differs from the saved one."

// The plan fits both kinds of features. A function that does not name one takes a tensor.
let validateClasses features =
    Validation.CrossValidate(
        ValidationScores ValidationScore.LogLoss,
        Classifiers.MultinomialLogistic(declared, 3. / (4. * log 2.), tolerance = 1e-13),
        features,
        Array.append rowClasses rowClasses,
        Splits.KFold(2, shuffle = false)
    )

near
    "three classes, dense, held-out log loss"
    (log 2.)
    (validateClasses (matrix 3 (Array.append indicators indicators))).PooledScore

// F# must find the type of each untyped parameter below. Documents, tensors, two labels and several classes all have calls with
// the same names, so another overload can stop these functions from compiling. This project uses F# 11.
let lossOnly = ValidationScores ValidationScore.LogLoss
let halves = Splits.KFold(2, shuffle = false)
let twiceClasses = Array.append rowClasses rowClasses
let twiceRows = matrix 3 (Array.append indicators indicators)
let comparePlans plans features = Validation.SelectBest(lossOnly, plans, features, twiceClasses, halves)

let searchPlans build features =
    Validation.SelectBest(
        lossOnly,
        SearchSpace.Grid [ 1000.; 27. / (8. * log 2.) ],
        (fun (penalty: float) -> build penalty),
        features,
        twiceClasses,
        halves
    )

let standardized penalty : IMulticlassClassifier<_> =
    start.Then(Classifiers.MultinomialLogistic(declared, penalty, tolerance = 1e-13))

near "untyped features, list of plans" (log 2.) (comparePlans classPlans twiceRows).Best.PooledScore
near "untyped features, typed settings" (log 2.) (searchPlans standardized twiceRows).Result.Best.PooledScore

let squaredError = ValidationScores ValidationScore.RootMeanSquaredError
let validateText plan targets = Validation.CrossValidate(squaredError, plan, orders @ orders, targets, halves)
let compareText plans targets = Validation.SelectBest(squaredError, plans, orders @ orders, targets, halves)

let searchText build targets =
    Validation.SelectBest(
        squaredError,
        SearchSpace.Grid [ 1. ],
        (fun (penalty: float) -> build penalty),
        orders @ orders,
        targets,
        halves
    )

// Every target is 4, so the intercept predicts it without an error.
let constant = Array.replicate 6 4.
let ridgeText penalty = TextPipeline.Start(Transforms.CountWords()).Then(Regressors.SparseRidge penalty)
near "untyped text regression" 0. (validateText (ridgeText 1.) constant).PooledScore
near "untyped text regression, list of plans" 0. (compareText [ ridgeText 1. ] constant).Scores[0].PooledScore
near "untyped text regression, typed settings" 0. (searchText ridgeText constant).Result.Scores[0].PooledScore

let countWords = TextPipeline.Start(Transforms.CountWords())
let finishNamed classifier = countWords.Then(classifier = classifier)
let finishStatic classifier = ClassificationPipelineExtensions.Then(countWords, classifier)

if
    (finishNamed logistic).Fit(notes, ReadOnlySpan passed).LabelRule <> textClassifier.LabelRule
    || (finishStatic logistic).Fit(notes, ReadOnlySpan passed).LabelRule <> textClassifier.LabelRule
then
    failwith "untyped classifier for two labels: wrong labels."

// Other number types.
let numeric = start.Then(Regressors.Ridge(penalty = 3.)).FitNumeric(matrix 1 [| -1; 0; 1 |], [| 1; 4; 4 |])
near "float query" 4.5 (numeric.Predict(matrix 1 [| 2.f |])[0])
near "decimal query" 4.5 (numeric.Predict(matrix 1 [| 2m |])[0])

// Two clusters with the means 1 and 9, from a seed and from given centers. The row 5 is halfway, so the first center wins.
let visits = matrix 1 [| 0.; 2.; 8.; 10. |]
let clusters = Clusterers.KMeans(clusters = 2).Fit(visits, FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 2))

let center (model: KMeansModel) (cluster: int) =
    let values = Array.zeroCreate<float>(model.ClusterCount * model.FeatureCount)
    model.Centers.FlattenTo(values.AsSpan())
    values[cluster]

near "k-means sum" 4. clusters.SumOfSquaredDistances
near "k-means centers" 9. (max (center clusters 0) (center clusters 1))
let given = Clusterers.KMeansFrom(matrix 1 [| 0.; 10. |]).Fit visits
near "first given center" 1. (center given 0)
near "cluster of a tie" 0. (float (given.Assign(matrix 1 [| 5. |])[0]))
near "cluster of a float query" 1. (float (given.AssignNumeric(matrix 1 [| 6.f |])[0]))

// The new rows must get the clusters 0, 0 and 1.
let checkClusters
    (label: string)
    (rows: Tensor<float>)
    (save: Stream -> unit)
    (load: Stream -> 'Model)
    (assign: 'Model -> Tensor<float> -> int array)
    (model: 'Model)
    =
    use file = new MemoryStream()
    save file
    file.Position <- 0L
    let loaded = load file
    let expected (assigned: int array) = assigned.AsSpan().SequenceEqual(ReadOnlySpan [| 0; 0; 1 |])

    if not (expected (assign model rows)) || not (expected (assign loaded rows)) then
        failwith (label + ": a row has the wrong cluster.")

    Console.WriteLine(label + ": 0 0 1")

let assignCenters (model: KMeansModel) (rows: Tensor<float>) = model.Assign rows
checkClusters "k-means" (matrix 1 [| 4.; 5.; 6. |]) given.Save KMeansModel.Load assignCenters given

// The rows lie on a line, so one component keeps everything. The new row (5, 5) is their mean, which is halfway.
let projected =
    ProjectionPipeline
        .Start(Transforms.PrincipalComponents(count = 1))
        .Then(Clusterers.KMeansFrom(matrix 1 [| -6.; 6. |]))
        .Fit(matrix 2 [| 0.; 0.; 2.; 2.; 8.; 8.; 10.; 10. |])

near "projected center" (sqrt 32.) (center projected.Model 1)
let assignProjected (model: FittedKMeansPipeline) (rows: Tensor<float>) = model.Assign rows

checkClusters
    "clusters after a projection"
    (matrix 2 [| 4.; 4.; 5.; 5.; 6.; 6. |])
    projected.Save
    FittedKMeansPipeline.Load
    assignProjected
    projected

// Leave one row out. The other two targets have means 4, 2.5 and 2.5.
let report =
    Validation.CrossValidate(
        start.Then(Regressors.Mean()),
        x,
        y,
        Splits.KFold(3, shuffle = false),
        (fun targets predictions -> Metrics.RootMeanSquaredError(targets, predictions)),
        FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 2)
    )

near "held-out prediction" 4. report.Predictions[0]
near "mean fold error" 2. report.MeanFoldScore
near "pooled error" (sqrt 4.5) report.PooledScore

// A damaged file must not load.
let damaged = new MemoryStream()
numeric.Save damaged
let position = int damaged.Length / 2
damaged.GetBuffer()[position] <- damaged.GetBuffer()[position] ^^^ 1uy
damaged.Position <- 0L

let loaded =
    try
        Pipeline.Load<RidgeRegressionModel> damaged |> ignore
        true
    with :? FormatException ->
        false

if loaded then failwith "damaged file: loaded."

Console.WriteLine "damaged file: rejected"
