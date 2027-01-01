// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics.Tensors;
using System.Threading;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics;

// Trains each model, saves it, loads it and predicts. The package checks also publish this program trimmed, with Native
// AOT and for the browser, and every form must print the same lines. The last bits of a sum can depend on the vector
// instructions that a form uses, so a result is checked to a tolerance and printed with six decimals.
const double Tolerance = 1e-12;

// The check in docs/machine-learning-plan.md: predict at 2 from three rows.
var x = Matrix([-1d, 0, 1], 1);
double[] y = [1, 4, 4];
var query = Matrix([2d], 1);
var start = Pipeline.Start(Transforms.Standardize());

Check("ridge", start.Then(Regressors.Ridge(penalty: 3)).Fit(x, y), query, 4.5, SavedTrainingData.Derived);
Check("least squares", start.Then(Regressors.OrdinaryLeastSquares()).Fit(x, y), query, 6, SavedTrainingData.None);
Check("mean", start.Then(Regressors.Mean()).Fit(x, y), query, 3, SavedTrainingData.None);

// The slopes are 2 and 2/3. They cancel on this row, so the model solves again from exact sums. The answer is 1.
var factorial = Matrix([-1d, -1, -1, 1, 1, -1, 1, 1, -1, -1, -1, 1, 1, -1, 1, 1], 2);
var large = Math.ScaleB(1, 100);
Check("ridge with cancellation", start.Then(Regressors.Ridge(penalty: 4)).Fit(factorial, [-3, -1, 3, 5, -3, -1, 3, 5]),
    Matrix([large, -3 * large], 2), 1, SavedTrainingData.Derived);

// Both columns have Σx² = 4 and mean 0, and Σxy is 12 and 4. So the lasso slopes are (12 − 6) / 4 and 0. With a ratio of
// 0.5, they are (12 − 6) / (4 + 6) and 0. The mean of the targets is 5.
var factors = Matrix([-1d, -1, -1, 1, 1, -1, 1, 1], 2);
var corner = Matrix([1d, 1], 2);
Near("lasso", 6.5, Regressors.Lasso(penalty: 6).Fit(factors, [1, 3, 7, 9]).Predict(corner)[0]);
Near("elastic net", 5.6, Regressors.ElasticNet(penalty: 12, l1Ratio: 0.5).Fit(factors, [1, 3, 7, 9]).Predict(corner)[0]);

// Rows wide enough to use vector instructions. The targets are 1 + Σ(j + 1)xⱼ with no noise, so least squares finds that
// rule. A new row of ones gives 1 + 45.
const int Rows = 40;
const int Width = 9;
var wide = new double[Rows * Width];
var sums = new double[Rows];
Array.Fill(sums, 1);
for (var row = 0; row < Rows; row++)
{
    for (var column = 0; column < Width; column++)
    {
        var value = row * (column + 3) * (column + 5) % 41 / 41d;
        wide[(row * Width) + column] = value;
        sums[row] += (column + 1) * value;
    }
}

Check("nine features", start.Then(Regressors.OrdinaryLeastSquares()).Fit(Matrix(wide, Width), sums),
    Matrix([.. Enumerable.Repeat(1d, Width)], Width), 46, SavedTrainingData.None);

// The first example again, from a sparse matrix, then without scaling. There the slope is 3 / (2 + 1).
var sparse = SparseMatrix.FromDense<double>(x);
var sparseQuery = SparseMatrix.FromDense<double>(query);
var scaled = SparsePipeline.Start(Transforms.ScaleSparse()).Then(Regressors.SparseRidge(penalty: 3)).Fit(sparse, y);
CheckSparse("sparse ridge with scaling", scaled, scaled.Save, SparsePipeline.Load<ISparseRegressionModel>, 4.5);
var unscaled = Regressors.SparseRidge(penalty: 1).Fit(sparse, y);
CheckSparse("sparse ridge", unscaled, unscaled.Save, SparseRidgeRegressionModel.Load, 5);

// Counts of one word, in documents that write it in three ways. The slope is 1 / (1/2 + 1/2) and the intercept 5/2.
string[] documents = ["Caf\u00e9", ""];
string[] newDocuments = ["CAFE\u0301 caf\u00e9!", "tea"];
var text = TextPipeline.Start(Transforms.CountWords()).Then(Regressors.SparseRidge(penalty: 0.5)).Fit(documents, [3, 1]);
var textPredictions = text.Predict(newDocuments);
Near("two known words", 3.5, textPredictions[0]);
Near("no known word", 1.5, textPredictions[1]);
using (var file = new MemoryStream())
{
    text.Save(file);
    file.Position = 0;
    if (!TextPipeline.Load<SparseRidgeRegressionModel>(file).Predict(newDocuments).AsSpan().SequenceEqual(textPredictions))
    {
        throw new InvalidOperationException("documents: the loaded pipeline differs from the saved one.");
    }
}

// A classifier, on dense features, after column scales, on documents and alone. The rows mirror each other, so a slope
// of ln 3 gives the probabilities 1/4 and 3/4, and this penalty makes it the best one. The label 7 is the positive one.
var rule = new LabelRule(positiveLabel: 7, negativeLabel: 2, threshold: 0.7);
var logistic = Classifiers.Logistic(0.5 / Math.Log(3), rule, tolerance: 1e-13);
var ages = Matrix([-1d, 1], 1);
var classifier = start.Then(logistic).Fit(ages, [2, 7]);
CheckClassifier("classifier", classifier.PredictProbabilities(ages), classifier.PredictLabels(ages), classifier.Save, file =>
{
    var loaded = Pipeline.LoadClassifier<IBinaryClassificationModel>(file);
    return (loaded.PredictProbabilities(ages), loaded.PredictLabels(ages));
});
var sparseAges = SparseMatrix.FromDense<double>(ages);
var sparseClassifier = SparsePipeline.Start(Transforms.ScaleSparse()).Then(logistic).Fit(sparseAges, [2, 7]);
CheckClassifier("sparse classifier with scaling", sparseClassifier.PredictProbabilities(sparseAges),
    sparseClassifier.PredictLabels(sparseAges), sparseClassifier.Save, file =>
{
    var loaded = SparsePipeline.LoadClassifier<ISparseBinaryClassificationModel>(file);
    return (loaded.PredictProbabilities(sparseAges), loaded.PredictLabels(sparseAges));
});

// One document has no word and the other has a word twice. The counts 0 and 2 mirror each other around their mean, as
// the ages do, so the probabilities are 1/4 and 3/4 again.
string[] notes = ["", newDocuments[0]];
var textClassifier = TextPipeline.Start(Transforms.CountWords()).Then(logistic).Fit(notes, [2, 7]);
CheckClassifier("text classifier", textClassifier.PredictProbabilities(notes), textClassifier.PredictLabels(notes),
    textClassifier.Save, file =>
{
    var loaded = TextPipeline.LoadClassifier<ISparseBinaryClassificationModel>(file);
    return (loaded.PredictProbabilities(notes), loaded.PredictLabels(notes));
});

var classifierAlone = logistic.Fit(sparseAges, [2, 7]);
CheckClassifier("sparse classifier", classifierAlone.PredictProbabilities(sparseAges),
    classifierAlone.PredictLabels(sparseAges), classifierAlone.Save, file =>
{
    var loaded = LogisticClassificationModel.Load(file);
    return (loaded.PredictProbabilities(sparseAges), loaded.PredictLabels(sparseAges));
});

// A classifier for documents. Three customers sent the same four messages, which hold one word 2, 0, 1 and 1 times. The
// last two have both labels, so their probability is 1/2. After training on one customer the slope is ln 3, which gives
// the first two 3/4 and 1/4. After two customers, the first probability p solves 4(1 - p) = ln(p / (1 - p)) / (2 ln 3).
string[] fromEach = ["Late, late!", "", "late", "LATE"];
double[] answers = [7, 2, 2, 7];
string[] messages = [.. fromEach, .. fromEach, .. fromEach];
double[] urgent = [.. answers, .. answers, .. answers];
int[] customers = [0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2];
var strict = new LabelRule(positiveLabel: 7, negativeLabel: 2, threshold: 0.9);
var words = TextPipeline.Start(Transforms.CountWords());
var plans = Array.ConvertAll([0.5 / Math.Log(3), 1], penalty =>
    words.Then(Classifiers.Logistic(penalty, strict, tolerance: 1e-13)));
var unseen = Validation.CrossValidate(plans[0], new ValidationScores(ValidationScore.LogLoss), messages, urgent,
    Splits.FromAssignments([-1, -1, -1, -1, 0, 0, 0, 0, 0, 0, 0, 0]));
Near("held-out message, known word twice", 0.75, unseen.Predictions[4]);
Near("held-out message, empty", 0.25, unseen.Predictions[5]);
Near("held-out message, known word once", 0.5, unseen.Predictions[6]);

// A false alarm costs 4 and a miss costs 1, so it is best to flag only the first message of each customer and miss the
// last one. Both penalties cost the same, so the first one wins.
var cost = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(7, 2), falsePositiveCost: 4, falseNegativeCost: 1));
var byCustomer = Splits.GroupKFold(3, customers, shuffle: false);
var nested = Validation.EvaluateThreshold(plans, messages, urgent, byCustomer,
    rows => Splits.GroupKFold(2, [.. rows.Select(row => customers[row])], shuffle: false), cost);
Near("threshold chosen without the first customer", 0.75, nested.Selections[0].LabelRule!.Threshold);
Near("cost on held-out customers", 3, nested.Outer.PooledScore);
var chosen = Validation.SelectThreshold(plans, messages, urgent, byCustomer, cost);
var cutoff = chosen.LabelRule.Threshold;
Near("chosen threshold", 1 - (Math.Log(cutoff / (1 - cutoff)) / (8 * Math.Log(3))), cutoff);

// The saved selection holds the chosen rule. The plan's own threshold of 0.9 would flag nothing.
string[] nextMessages = ["late LATE", "unknown words", ""];
double[] flags = [7, 2, 2];
var chances = chosen.ProbabilityModel.PredictProbabilities(nextMessages);
using (var file = new MemoryStream())
{
    chosen.Save(file);
    file.Position = 0;
    var loaded = TextPipeline.LoadClassifier<LogisticClassificationModel>(file);
    if (chosen.BestIndex != 0 || loaded.LabelRule != chosen.LabelRule ||
        !loaded.PredictProbabilities(nextMessages).AsSpan().SequenceEqual(chances) ||
        !loaded.PredictLabels(nextMessages).AsSpan().SequenceEqual(flags) ||
        !chosen.PredictLabels(nextMessages).AsSpan().SequenceEqual(flags) ||
        !chosen.ProbabilityModel.PredictLabels(nextMessages).AsSpan().SequenceEqual([2, 2, 2]))
    {
        throw new InvalidOperationException("text classifier: the loaded selection differs from the saved one.");
    }

    Console.WriteLine("text classifier: the saved selection keeps its decisions");
}

// Three classes with the shares 1/2, 1/4 and 1/4. The loss is 1.5 ln 2, and every prediction is A.
var classes = new ClassLabels("A", "B", "C");
string[] observed = ["A", "A", "B", "C"];
var classRows = Matrix([1d, 2, 3, 4], 1);
var shares = Classifiers.ClassShares(classes);
var fittedShares = shares.Fit(classRows, observed);
var classChances = fittedShares.PredictProbabilities(classRows);
Near("class share", 0.25, classChances[3, 2]);
Near("class log loss", 1.5 * Math.Log(2), Metrics.MulticlassLogLoss(observed, classChances, classes));
var decisions = Metrics.MulticlassDecisionsFromLabels(observed, fittedShares.PredictLabels(classRows), classes);
Near("class accuracy", 0.5, decisions.Accuracy);
Near("B predicted as A", 1, decisions.GetCount("B", "A"));

// One model for each class gives the same shares, and they already add up to 1.
var oneVersusRest = Classifiers.OneVersusRest(classes, Classifiers.PositiveShare()).Fit(classRows, observed);
Near("one versus rest", 0.25, oneVersusRest.PredictProbabilities(classRows)[3, 2]);
Near("log odds of one class", -Math.Log(3), oneVersusRest.PredictLogOdds(classRows)[3, 2]);
Near("separate models", 0.5, oneVersusRest.Models[0].PredictProbabilities(classRows)[0]);

// Hold out only the first A, then only the first B. Each has a share of 1/4 in the other four rows.
var folds = Validation.CrossValidate(new ValidationScores(ValidationScore.LogLoss), shares, Matrix([1d, 2, 3, 4, 5], 1),
    ["A", "B", "A", "C", "B"], Splits.FromAssignments([0, 1, -1, -1, -1]));
Near("held-out class share", 0.25, folds.Probabilities[1, 1]);
Near("held-out class log loss", 2 * Math.Log(2), folds.PooledScore);

// A classifier for three classes, where each class has its own column. By symmetry the slopes on the standardized columns
// are a(1 - 1/3) for the class of the column and -a/3 for the others. The loss and the penalty add up to
// 3 ln(1 + 2 exp(-3a/sqrt 2)) + penalty a^2. With this penalty the minimum is at a = sqrt 2 ln 2 / 3, which gives the class
// of a row the probability 1/2 and each of the others 1/4.
var declared = new ClassLabels("C", "A", "B");
string[] rowClasses = ["B", "C", "A"];
var indicators = Matrix([0d, 0, 1, 1, 0, 0, 0, 1, 0], 3);
var classPlans = new[] { 1000, 27 / (8 * Math.Log(2)) }.Select(penalty =>
    start.Then(Classifiers.MultinomialLogistic(declared, penalty, tolerance: 1e-13))).ToArray();
var multiclass = classPlans[1].Fit(indicators, rowClasses);
CheckMulticlass("three classes", multiclass, multiclass.Save,
    file => Pipeline.LoadMulticlassClassifier<IMulticlassClassificationModel>(file));
CheckMulticlass("three classes, model alone", multiclass.Model, multiclass.Model.Save,
    file => MultinomialLogisticClassificationModel.Load(file));

// Twice the rows, so that each fold can train on every class. The weaker penalty wins.
var twice = Matrix([.. indicators, .. indicators], 3);
var search = Validation.SelectBest(new ValidationScores(ValidationScore.LogLoss), classPlans, twice, [.. rowClasses, .. rowClasses],
    Splits.KFold(2, shuffle: false));
Near("best of two penalties", 1, search.BestIndex);
Near("held-out log loss", Math.Log(2), search.Best.PooledScore);

// The same rows as a sparse matrix, without the standardization. The slopes on each column are a for its class and -a/2 for
// the others. With this penalty the minimum is at a = 2 ln 2 / 3, which gives the same probabilities as above. A row with
// no entries is as likely to be in any class, and the tie goes to the class declared first.
var sparseClasses = Classifiers.MultinomialLogistic(declared, 3 / (4 * Math.Log(2)), tolerance: 1e-13)
    .Fit(SparseMatrix.FromDense<double>(indicators), rowClasses);
var sparseRows = SparseMatrix.FromCoordinates<double>(2, 3, [0], [2], [1]);
var sparseProbabilities = sparseClasses.PredictProbabilities(sparseRows);
Near("three classes, sparse", 0.5, sparseProbabilities[0, 2]);
Near("three classes, sparse, another class", 0.25, sparseProbabilities[0, 0]);
Near("three classes, sparse, no entries", 1.0 / 3, sparseProbabilities[1, 2]);
if (!sparseClasses.PredictLabels(sparseRows).AsSpan().SequenceEqual(["B", "C"]))
{
    throw new InvalidOperationException("three classes, sparse: wrong labels.");
}

// Each fold trains on the same three rows, so every held-out row has the probability 1/2 again.
var sparseReport = Validation.CrossValidate(new ValidationScores(ValidationScore.LogLoss),
    Classifiers.MultinomialLogistic(declared, 3 / (4 * Math.Log(2)), tolerance: 1e-13), SparseMatrix.FromDense<double>(twice),
    [.. rowClasses, .. rowClasses], Splits.KFold(2, shuffle: false), new FitOptions { MaxDegreeOfParallelism = 2 });
Near("three classes, sparse, held-out log loss", Math.Log(2), sparseReport.PooledScore);

// The same rows as documents of one word each. The words are columns in the order apple, bread, cake. A document without a
// known word is as likely to be in any class.
string[] orders = ["cake", "apple", "bread"];
var orderPlans = new[] { 1000, 3 / (4 * Math.Log(2)) }.Select(penalty =>
    words.Then(Classifiers.MultinomialLogistic(declared, penalty, tolerance: 1e-13))).ToArray();
var orderSearch = Validation.SelectBest(new ValidationScores(ValidationScore.LogLoss), orderPlans, [.. orders, .. orders],
    [.. rowClasses, .. rowClasses], Splits.KFold(2, shuffle: false));
Near("three classes, documents, best of two penalties", 1, orderSearch.BestIndex);
Near("three classes, documents, held-out log loss", Math.Log(2), orderSearch.Best.PooledScore);
var orderModel = orderPlans[1].Fit(orders, rowClasses);
var orderProbabilities = orderModel.PredictProbabilities(["Cake!", "unknown"]);
Near("three classes, documents", 0.5, orderProbabilities[0, 2]);
Near("three classes, documents, another class", 0.25, orderProbabilities[0, 0]);
Near("three classes, documents, unknown word", 1.0 / 3, orderProbabilities[1, 2]);
using (var file = new MemoryStream())
{
    orderModel.Save(file);
    file.Position = 0;
    var loaded = TextPipeline.LoadMulticlassClassifier<ISparseMulticlassClassificationModel>(file);
    if (!loaded.Classes.Equals(declared) ||
        !loaded.PredictProbabilities(["Cake!", "unknown"]).SequenceEqual(orderProbabilities) ||
        !loaded.PredictLabels(["Cake!", "unknown"]).AsSpan().SequenceEqual(["B", "C"]) ||
        !orderModel.PredictLabels(["Cake!", "unknown"]).AsSpan().SequenceEqual(["B", "C"]))
    {
        throw new InvalidOperationException("three classes, documents: the loaded classifier differs from the saved one.");
    }
}

// Other number types.
var numeric = start.Then(Regressors.Ridge(penalty: 3)).FitNumeric(Matrix([-1, 0, 1], 1), [1, 4, 4]);
Near("float query", 4.5, numeric.Predict(Matrix([2f], 1))[0]);
Near("decimal query", 4.5, numeric.Predict(Matrix([2m], 1))[0]);

// Two clusters with the means 1 and 9, from a seed and from given centers. The row 5 is halfway, so the first center wins.
var visits = Matrix([0d, 2, 8, 10], 1);
var clusters = Clusterers.KMeans(clusters: 2).Fit(visits, new FitOptions { Seed = 42, MaxDegreeOfParallelism = 2 });
Near("k-means sum", 4, clusters.SumOfSquaredDistances);
Near("k-means centers", 9, Math.Max(clusters.Centers[0, 0], clusters.Centers[1, 0]));
var given = Clusterers.KMeansFrom(Matrix([0d, 10], 1)).Fit(visits);
Near("first given center", 1, given.Centers[0, 0]);
Near("cluster of a tie", 0, given.Assign(Matrix([5d], 1))[0]);
Near("cluster of a float query", 1, given.AssignNumeric(Matrix([6f], 1))[0]);
CheckClusters("k-means", Matrix([4d, 5, 6], 1), given.Assign, given.Save, file => KMeansModel.Load(file).Assign);

// The rows lie on a line, so one component keeps everything. The new row (5, 5) is their mean, which is halfway.
var projected = ProjectionPipeline.Start(Transforms.PrincipalComponents(count: 1)).Then(Clusterers.KMeansFrom(Matrix([-6d, 6], 1)))
    .Fit(Matrix([0d, 0, 2, 2, 8, 8, 10, 10], 2));
Near("projected center", Math.Sqrt(32), projected.Model.Centers[1, 0]);
CheckClusters("clusters after a projection", Matrix([4d, 4, 5, 5, 6, 6], 2), projected.Assign, projected.Save,
    file => FittedKMeansPipeline.Load(file).Assign);

// Leave one row out. The other two targets have means 4, 2.5 and 2.5.
var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = 2 };
var report = Validation.CrossValidate(start.Then(Regressors.Mean()), x, y, Splits.KFold(3, shuffle: false),
    Metrics.RootMeanSquaredError, options);
Near("held-out prediction", 4, report.Predictions[0]);
Near("mean fold error", 2, report.MeanFoldScore);
Near("pooled error", Math.Sqrt(4.5), report.PooledScore);

// A damaged file must not load.
using (var damaged = new MemoryStream())
{
    numeric.Save(damaged);
    damaged.GetBuffer()[damaged.Length / 2] ^= 1;
    damaged.Position = 0;
    try
    {
        _ = Pipeline.Load<RidgeRegressionModel>(damaged);
    }
    catch (FormatException)
    {
        Console.WriteLine("damaged file: rejected");
        return;
    }

    throw new InvalidOperationException("damaged file: loaded.");
}

void CheckSparse(string label, ISparseRegressionModel model, Action<Stream, SavedFileLimits?> save,
    Func<Stream, SavedFileLimits?, ISparseRegressionModel> load, double expected)
{
    using var file = new MemoryStream();
    save(file, null);
    var prediction = model.Predict(sparseQuery)[0];
    Near(label, expected, prediction);
    file.Position = 0;
    if (BitConverter.DoubleToInt64Bits(load(file, null).Predict(sparseQuery)[0]) != BitConverter.DoubleToInt64Bits(prediction))
    {
        throw new InvalidOperationException($"{label}: the loaded model differs from the saved one.");
    }
}

static void CheckClassifier(string label, double[] probabilities, double[] labels, Action<Stream, SavedFileLimits?> save,
    Func<Stream, (double[] Probabilities, double[] Labels)> loadAndPredict)
{
    Near(label, 0.75, probabilities[1]);
    Near(label + ", first row", 0.25, probabilities[0]);
    using var file = new MemoryStream();
    save(file, null);
    file.Position = 0;
    var loaded = loadAndPredict(file);
    if (!loaded.Probabilities.AsSpan().SequenceEqual(probabilities) || !loaded.Labels.AsSpan().SequenceEqual(labels) ||
        !labels.AsSpan().SequenceEqual([2, 7]))
    {
        throw new InvalidOperationException($"{label}: the loaded classifier differs from the saved one.");
    }
}

void CheckMulticlass(string label, IMulticlassClassificationModel model, Action<Stream, SavedFileLimits?> save,
    Func<Stream, IMulticlassClassificationModel> load)
{
    // The scales of a pipeline make these rows, and the model alone takes them as they are.
    var rows = model is MultinomialLogisticClassificationModel ? Transforms.Standardize().Fit(indicators).Transform(indicators)
        : indicators;
    var probabilities = model.PredictProbabilities(rows);
    Near(label, 0.5, probabilities[0, 2]);
    Near(label + ", another class", 0.25, probabilities[0, 0]);
    using var file = new MemoryStream();
    save(file, null);
    file.Position = 0;
    var loaded = load(file);
    if (!loaded.Classes.Equals(declared) || !loaded.PredictProbabilities(rows).SequenceEqual(probabilities) ||
        !loaded.PredictLabels(rows).SequenceEqual(rowClasses))
    {
        throw new InvalidOperationException($"{label}: the loaded classifier differs from the saved one.");
    }
}

// The new rows must get the clusters 0, 0 and 1.
static void CheckClusters(string label, Tensor<double> rows, Func<Tensor<double>, CancellationToken, int[]> assign,
    Action<Stream, SavedFileLimits?> save, Func<Stream, Func<Tensor<double>, CancellationToken, int[]>> load)
{
    using var file = new MemoryStream();
    save(file, null);
    file.Position = 0;
    var loaded = load(file);
    if (!assign(rows, CancellationToken.None).AsSpan().SequenceEqual([0, 0, 1]) ||
        !loaded(rows, CancellationToken.None).AsSpan().SequenceEqual([0, 0, 1]))
    {
        throw new InvalidOperationException($"{label}: a row has the wrong cluster.");
    }

    Console.WriteLine($"{label}: 0 0 1");
}

static void Check<TModel>(string label, FittedPipeline<TModel> model, Tensor<double> rows, double expected,
    SavedTrainingData kept) where TModel : IRegressionModel
{
    // Save first, because a prediction can change the state that the file holds.
    using var file = new MemoryStream();
    model.Save(file);
    var prediction = model.Predict(rows)[0];
    Near(label, expected, prediction);

    file.Position = 0;
    Same(Pipeline.Load<TModel>(file));
    file.Position = 0;
    Same(Pipeline.Load<IRegressionModel>(file));

    void Same<TLoaded>(FittedPipeline<TLoaded> loaded) where TLoaded : IRegressionModel
    {
        if (BitConverter.DoubleToInt64Bits(loaded.Predict(rows)[0]) != BitConverter.DoubleToInt64Bits(prediction) ||
            loaded.TrainingData != kept || loaded.Model is not TModel)
        {
            throw new InvalidOperationException($"{label}: the loaded pipeline differs from the saved one.");
        }
    }
}

static void Near(string label, double expected, double actual)
{
    // The comparison is false for NaN, so NaN fails too.
    if (!(Math.Abs(actual - expected) <= Tolerance))
    {
        throw new InvalidOperationException($"{label}: expected {expected:R}, found {actual:R}.");
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{label}: {actual:F6}"));
}

static Tensor<T> Matrix<T>(T[] values, int columns) => Tensor.Create(values, [values.Length / columns, columns]);
