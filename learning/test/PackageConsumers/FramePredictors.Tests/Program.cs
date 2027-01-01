// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

// Fits the attendance plan in docs/data-frames-plan.md, exchanges the saved predictor with F#, fits classifiers and
// explains a fitted formula. The package checks also publish this program trimmed, with Native AOT and for the browser,
// and every form must print the same lines. A calculated value is checked to a tolerance and printed with six decimals.
// A loaded predictor must give the same bits as the original.
const double Tolerance = 1e-12;

var hours = Col.Named<double>("hours");
var site = Col.Named<string>("site");
var score = Col.Named<double>("score");
var caseId = Col.Named<string>("case");
double[] trainingHours = [0, 2, 0, 2, double.NaN];
double[] trainingScores = [5, 8, 6, 7, 6];
ReadOnlyDataFrame training =
[
    ReadOnlySeries.Create(["case-001", "case-002", "case-003", "case-004", "case-005"], "case"),
    ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
    ReadOnlySeries.Create(trainingHours, "hours"),
    ReadOnlySeries.Create(trainingScores, "score"),
];

// The new visits have no score, and their columns are in another order.
ReadOnlyDataFrame visits =
[
    ReadOnlySeries.Create([double.NaN, 2d], "hours"),
    ReadOnlySeries.Create([" A ", "B"], "site"),
];
var plan = Features.Combine(
    hours.ImputeMean().Standardize(),
    site.Trim().Treatment(reference: "A", levels: ["A", "B"])).Then(Regressors.Ridge(penalty: 1));

// The mean is 1 and the population variance is 4/5, so two hours become 1 / √0.8. The indicators are exact.
var design = plan.Features.Fit(training, target: score, splitKey: caseId).Transform(visits);
Near("missing hours, encoded", 0, design[0, 0]);
Near("two hours, encoded", 1 / Math.Sqrt(0.8), design[1, 0]);
Require(design[0, 1] == 0 && design[1, 1] == 1, "The indicator of site B is wrong.");

// The first equation for the intercept a and the effect b of site B is 5a + 2b = 32, and the second is 2a + 3b = 14. So a
// is 68/11 and b is 6/11. The slope of the hours adds 5/6 at two hours.
var fitted = plan.Fit(training, target: score, splitKey: caseId);
var predictions = fitted.Predict(visits);
Near("site A, hours missing", 68d / 11, predictions[0]);
Near("site B, two hours", 499d / 66, predictions[1]);

CheckExchange();
CheckNoTrainingRows();
CheckHeldOutRows();
CheckInputs();
CheckSkewedHours();
CheckClassifier();
CheckClassifierSearch();
CheckSeveralClasses();
CheckExplanation();

void CheckExchange()
{
    // The F# program must write the same bytes from the same rows. So each program reads what the other one writes.
    var file = ReadResource("attendance-v2.frame");
    Require(file.AsSpan().SequenceEqual(Save(fitted)), "The saved predictor differs from the exchange file.");
    var loaded = Load(file);
    SameBits("the loaded predictor", predictions, loaded.Predict(visits));
    SameBits("the loaded predictor, saved again", predictions, Load(Save(loaded)).Predict(visits));

    // Version 0.26.0 wrote this file.
    SameBits("the predictor from version 1", predictions, Load(ReadResource("attendance-v1.frame")).Predict(visits));

    // The last byte belongs to the checksum.
    file[^1] ^= 1;
    Rejects<FormatException>("a damaged file", "", () => Load(file));
}

void CheckNoTrainingRows()
{
    var file = Save(fitted);
    Require(fitted.TrainingData == SavedTrainingData.Derived, "The predictor must declare values derived from its rows.");
    foreach (var text in (string[])["case-00", "score"])
    {
        Require(file.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) < 0, $"The file contains '{text}'.");
    }

    foreach (var values in (double[][])[trainingHours, trainingScores])
    {
        Require(file.AsSpan().IndexOf(MemoryMarshal.AsBytes(values.AsSpan(0, 2))) < 0, "The file contains a column.");
    }

    // 995 more rows add fewer than 995 bytes, so the file cannot hold even one byte for each row.
    var repeated = training.TakeRows([.. Enumerable.Range(0, 1000).Select(row => row % 5)]);
    var added = Save(plan.Fit(repeated, score)).Length - file.Length;
    Require(added < 995, $"995 more rows added {added} bytes to the file.");
    Console.WriteLine("training rows in the file: none");
}

void CheckHeldOutRows()
{
    // The only split trains on the first four rows, which give an intercept of 6.25, and tests case 005.
    var split = Splits.FromAssignments([-1, -1, -1, -1, 0]);
    var report = FrameValidation.CrossValidate(
        plan, training, score, split, Metrics.RootMeanSquaredError, splitKey: caseId);
    Near("held-out case 005", 6.25, report.Predictions[4]);

    // An extreme value in the held-out row must not reach the mean, the scale or a coefficient.
    var high = HoldOut(1000);
    var low = HoldOut(-1000);
    SameBits("the coefficients beside a held-out extreme",
        [high.Model.Intercept, .. high.Model.Slopes], [low.Model.Intercept, .. low.Model.Slopes]);
    Console.WriteLine("held-out extreme: no effect");

    FittedFrameRidge HoldOut(double extreme)
    {
        var rows = training
            .WithColumn(ReadOnlySeries.Create([0d, 2, 0, 2, extreme], "hours"))
            .WithColumn(ReadOnlySeries.Create([5d, 8, 6, 7, extreme], "score"));
        var model = FrameValidation.CrossValidateWithModels(
            plan, rows, score, split, Metrics.RootMeanSquaredError).FoldModels[0];
        var numeric = (FittedNumericFeature)model.Encoder.Features[0];
        Require(numeric is { FillValue: 1, Standardizer: { } scaler } && scaler.Means[0] == 1 && scaler.Scales[0] == 1,
            "The held-out row changed the training mean or scale.");
        return model;
    }
}

void CheckInputs()
{
    // Use the predictor that a file gives, because a program that predicts has no other.
    var loaded = Load(Save(fitted));
    var alone = loaded.Predict(Visits([double.NaN], ["A"]));
    var beside = loaded.Predict(Visits([double.NaN, 1000], ["A", "A"]));
    SameBits("missing hours beside an extreme", alone, beside[..1]);
    SameBits("missing hours and the training mean", alone, loaded.Predict(Visits([1], ["A"])));
    Require(loaded.Predict(Visits([], [])).Length == 0, "No rows must give no predictions.");

    Rejects<ArgumentException>("a missing column", "hours", () => loaded.Predict(visits.DropColumns(hours)));
    Rejects<ArgumentException>("a missing site", "site", () => loaded.Predict(Visits([1], [null!])));
    Rejects<ArgumentException>("an unknown site", "site", () => loaded.Predict(Visits([1], ["C"])));
    Rejects<ArgumentException>("infinite hours", "hours", () => loaded.Predict(Visits([double.PositiveInfinity], ["A"])));

    // A reserved key gives an unknown site a column of its own. No training row has it, so its coefficient is zero.
    var reserved = Load(Save(Features.Combine(
        hours.ImputeMean().Standardize(),
        site.Trim().Treatment(reference: "A", levels: ["A", "B"], unknownLevel: "other"))
        .Then(Regressors.Ridge(penalty: 1)).Fit(training, score)));
    var unknown = Visits([double.NaN], [" C "]);
    var row = reserved.Encoder.Transform(unknown);
    Require(row[0, 1] == 0 && row[0, 2] == 1, "The unknown site must use the reserved column.");
    Near("unknown site with a reserved key", 68d / 11, reserved.Predict(unknown)[0]);
}

void CheckSkewedHours()
{
    // The median of these hours is 5, the range is 8 and the quartiles are 3 and 7.
    ReadOnlyDataFrame rows = [ReadOnlySeries.Create([1d, 3, 5, 7, 9], "hours"), ReadOnlySeries.Create(trainingScores, "score")];
    ReadOnlyDataFrame later = [ReadOnlySeries.Create([double.NaN, 9, 90], "hours")];
    Check("quartiles", hours.ImputeMedian().ScaleByInterquartileRange(), NumericScaling.InterquartileRange, 5, 4);
    Check("range", hours.ImputeMedian().ScaleByRange(), NumericScaling.Range, 1, 8);

    void Check(string label, NumericFeature branch, NumericScaling scaling, double center, double scale)
    {
        var model = Features.Combine(branch).Then(Regressors.Ridge(penalty: 1)).Fit(rows, score);
        var loaded = Load(Save(model));
        var numeric = (FittedNumericFeature)loaded.Encoder.Features[0];
        Require(numeric.Scaling == scaling && numeric.FillValue == 5 && numeric.Center == center && numeric.Scale == scale,
            $"The {label} are not those of the training hours.");
        var encoded = loaded.Encoder.Transform(later);
        Near($"missing hours by {label}", (5 - center) / scale, encoded[0, 0]);
        Near($"nine hours by {label}", (9 - center) / scale, encoded[1, 0]);
        Near($"ninety hours by {label}", (90 - center) / scale, encoded[2, 0]);
        SameBits($"the predictor with {label}", model.Predict(later), loaded.Predict(later));
    }
}

void CheckClassifier()
{
    // The two visits mirror each other, so the penalty makes the difference between their log odds 2 ln 3. The hours carry
    // 4/5 of it and the site 1/5. The label 7 marks a missed visit.
    ReadOnlyDataFrame rows =
    [
        ReadOnlySeries.Create([3d, 1], "hours"),
        ReadOnlySeries.Create([" B ", "A"], "site"),
        ReadOnlySeries.Create([7d, 2], "missed"),
    ];
    var model = ClassifierPlan(0.625 / Math.Log(3)).Fit(rows, Col.Named<double>("missed"));

    // The next visits have no outcome, and their columns are in another order. The mean fills the missing hours.
    ReadOnlyDataFrame next =
    [
        ReadOnlySeries.Create(["B", "A", " C "], "site"),
        ReadOnlySeries.Create([3d, 1, double.NaN], "hours"),
    ];
    var chances = model.PredictProbabilities(next);
    Near("chance to miss, site B, three hours", 0.75, chances[0]);
    Near("chance to miss, site A, one hour", 0.25, chances[1]);
    Near("chance to miss, unknown site, hours missing", 1 / (1 + Math.Pow(3, 0.2)), chances[2]);
    var loaded = Reload(model.Save);
    SameBits("the loaded classifier", chances, loaded.PredictProbabilities(next));
    SameBits("the log odds of the loaded classifier", model.PredictLogOdds(next), loaded.PredictLogOdds(next));
    Rejects<ArgumentException>("a classifier without its site", "site", () => loaded.PredictLabels(next.DropColumns(site)));
}

void CheckClassifierSearch()
{
    // Three people made the same four visits. The last two visits have both outcomes, so their probability is 1/2. After
    // training on one person, the first two have 3/4 and 1/4. After two people, the first probability p solves
    // 8(1 - p) = ln(p / (1 - p)) / ln 3. The site says nothing about the outcome.
    int[] people = [0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2];
    double[] eachHours = [3, 1, double.NaN, double.NaN];
    string[] eachSite = ["A", "A", "B", "B"];
    double[] eachMissed = [7, 2, 2, 7];
    ReadOnlyDataFrame rows =
    [
        ReadOnlySeries.Create([.. eachHours, .. eachHours, .. eachHours], "hours"),
        ReadOnlySeries.Create([.. eachSite, .. eachSite, .. eachSite], "site"),
        ReadOnlySeries.Create([.. eachMissed, .. eachMissed, .. eachMissed], "missed"),
        ReadOnlySeries.Create(people, "person"),
    ];
    var missed = Col.Named<double>("missed");
    var person = Col.Named<int>("person");
    FrameLogisticPlan[] plans = [ClassifierPlan(1 / Math.Log(3)), ClassifierPlan(2)];

    // A false alarm costs 4 and a miss costs 1, so it is best to flag only the first visit of each person and miss the
    // last one. Both penalties cost the same, so the first one wins.
    var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(7, 2), falsePositiveCost: 4, falseNegativeCost: 1));
    var byPerson = Splits.GroupKFold(3, people, shuffle: false);
    var nested = FrameValidation.EvaluateThreshold(plans, rows, missed, byPerson,
        training => Splits.GroupKFold(2, [.. training.Select(row => people[row])], shuffle: false), search, splitKey: person);
    Near("threshold chosen without the first person", 0.75, nested.Selections[0].LabelRule!.Threshold);
    Near("cost on held-out people", 3, nested.Outer.PooledScore);
    var chosen = FrameValidation.SelectThreshold(plans, rows, missed, byPerson, search, splitKey: person);
    var cutoff = chosen.LabelRule.Threshold;
    Near("chosen threshold", 1 - (Math.Log(cutoff / (1 - cutoff)) / (8 * Math.Log(3))), cutoff);

    // The saved selection holds the chosen rule. The plan's own threshold of 0.9 would flag nothing.
    var next = Visits([3, 1], ["C", "B"]);
    var loaded = Reload(chosen.Save);
    Require(chosen.BestIndex == 0 && loaded.LabelRule == chosen.LabelRule, "The loaded classifier has another rule.");
    SameBits("the loaded selection", chosen.ProbabilityModel.PredictProbabilities(next), loaded.PredictProbabilities(next));
    SameBits("the decisions of the selection", [7, 2], chosen.PredictLabels(next));
    SameBits("the decisions of the loaded selection", [7, 2], loaded.PredictLabels(next));
    SameBits("the decisions of the plan's own rule", [2, 2], chosen.ProbabilityModel.PredictLabels(next));
    Console.WriteLine("classifier: the saved selection keeps its decisions");
}

void CheckSeveralClasses()
{
    // The visits mirror each other around two hours. The standardized hours are -r, 0 and r with r = √1.5. Only the slopes
    // of "on time" and "missed" differ from zero, by -b and b. With u = exp(b r) and an intercept of ln 2 for "late", the
    // visit at one hour has the powers u, 2 and 1/u. This penalty makes u + 1/u = 6, so they add up to 8.
    var u = 3 + (2 * Math.Sqrt(2));
    var penalty = 1.5 * (1 - Math.Sqrt(0.5)) / Math.Log(u);
    var classes = new ClassLabels("on time", "late", "missed");
    var arrival = Col.Named<string>("arrival");
    FrameMultinomialLogisticPlan Plan(double strength) => Features.Combine(
        hours.ImputeMean().Standardize(),
        site.Trim().Treatment(reference: "A", levels: ["A", "B"], unknownLevel: "other"))
        .Then(Classifiers.MultinomialLogistic(classes, strength, tolerance: 1e-13));

    ReadOnlyDataFrame rows =
    [
        ReadOnlySeries.Create([1d, 2, 3], "hours"),
        ReadOnlySeries.Create([" A ", "A", "A"], "site"),
        ReadOnlySeries.Create(["on time", "late", "missed"], "arrival"),
    ];
    var model = Plan(penalty).Fit(rows, arrival);
    ReadOnlyDataFrame next =
    [
        ReadOnlySeries.Create([" C ", "A", "A"], "site"),
        ReadOnlySeries.Create([double.NaN, 3, 1], "hours"),
    ];
    var chances = Probabilities(model);
    Near("chance to be late, unknown site, hours missing", 0.5, chances[1]);
    Near("chance to miss, three hours", u / 8, chances[5]);
    Near("chance to miss, one hour", 1 / (8 * u), chances[8]);

    using var file = new MemoryStream();
    model.Save(file);
    file.Position = 0;
    var loaded = FittedFrameMultinomialLogistic.Load(file);
    Require(loaded.Classes == classes, "The loaded classifier has other classes.");
    SameBits("the loaded classifier for several classes", chances, Probabilities(loaded));
    Require(loaded.PredictLabels(next).SequenceEqual(["late", "missed", "on time"]), "The loaded labels are wrong.");
    Rejects<ArgumentException>("several classes without the site", "site",
        () => loaded.PredictLabels(next.DropColumns(site)));

    // Three people made the same three visits. Two people have twice the loss, so twice the penalty gives the same fit.
    int[] people = [0, 0, 0, 1, 1, 1, 2, 2, 2];
    var all = rows.TakeRows([0, 1, 2, 0, 1, 2, 0, 1, 2]).WithColumn(ReadOnlySeries.Create(people, "person"));
    var best = FrameValidation.SelectBest(new ValidationScores(ValidationScore.LogLoss), [Plan(1000), Plan(2 * penalty)],
        all, arrival, Splits.GroupKFold(3, people, shuffle: false), splitKey: Col.Named<int>("person"));
    Require(best.BestIndex == 1, "The larger penalty must score worse.");
    Near("held-out chance to miss", u / 8, best.Best.Probabilities[8, 2]);
    Near("held-out log loss of three classes", (Math.Log(2) - (2 * Math.Log(u / 8))) / 3, best.Best.PooledScore);

    double[] Probabilities(FittedFrameMultinomialLogistic classifier)
    {
        var values = new double[9];
        classifier.PredictProbabilitiesInto(next, values);
        return values;
    }
}

FrameLogisticPlan ClassifierPlan(double penalty) => Features.Combine(
    hours.ImputeMean().Standardize(),
    site.Trim().Treatment(reference: "A", levels: ["A", "B"], unknownLevel: "other"))
    .Then(Classifiers.Logistic(penalty, new LabelRule(7, 2, threshold: 0.9), tolerance: 1e-13));

static FittedFrameLogistic Reload(Action<Stream, SavedFileLimits?> save)
{
    using var file = new MemoryStream();
    save(file, null);
    file.Position = 0;
    return FittedFrameLogistic.Load(file);
}

void CheckExplanation()
{
    // The worked example in docs/shap-plan.md. Each expected mean averages the probabilities that R fitted.
    ReadOnlyDataFrame reference =
    [
        ReadOnlySeries.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], "age"),
        ReadOnlySeries.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], "group"),
        ReadOnlySeries.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], "hits"),
    ];
    ReadOnlyDataFrame query = [ReadOnlySeries.Create(["B"], "group"), ReadOnlySeries.Create([12d], "age")];
    var age = Formula.Continuous<double>("age", Center.Mean);
    var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
    var specification = Formula.Binomial("hits", 10).On(Formula.Intercept + (age * group)).Bind(reference);
    var fit = GeneralizedLinearModel.FitBinomial(specification, tolerance: 1e-13).GetFitOrThrow();

    var probabilities = ReadFittedProbabilities();
    var neither = probabilities.Average();
    var ageOnly = (probabilities[2] + probabilities[5] + probabilities[8]) / 3;
    var groupOnly = (probabilities[3] + probabilities[4] + probabilities[5]) / 3;
    var both = probabilities[5];

    var explanation = FormulaShap.Exact(fit, reference, query, PredictionScale.Probability);
    Require(explanation.InputNames.SequenceEqual(["age", "group"]), "The inputs must follow the formula.");
    Near("mean probability", neither, explanation.BaseValues[0]);
    Near("contribution of age", (ageOnly - neither + both - groupOnly) / 2, explanation.GetValues(0)[0]);
    Near("contribution of group", (groupOnly - neither + both - ageOnly) / 2, explanation.GetValues(0)[1]);
    Near("probability", both, explanation.Predictions[0]);
}

static ReadOnlyDataFrame Visits(double[] hours, string[] sites) =>
    [ReadOnlySeries.Create(hours, "hours"), ReadOnlySeries.Create(sites, "site")];

static List<double> ReadFittedProbabilities()
{
    using var document = JsonDocument.Parse(ReadResource("linear_models.json"));
    foreach (var item in document.RootElement.GetProperty("cases").EnumerateArray())
    {
        if (item.GetProperty("name").GetString() == "binomial")
        {
            return [.. item.GetProperty("fittedValues").EnumerateArray().Select(value => value.GetDouble())];
        }
    }

    throw new InvalidOperationException("The reference file has no binomial case.");
}

static byte[] ReadResource(string name)
{
    using var source = typeof(Program).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"The program does not contain {name}.");
    using var copy = new MemoryStream();
    source.CopyTo(copy);
    return copy.ToArray();
}

static byte[] Save(FittedFrameRidge predictor)
{
    using var file = new MemoryStream();
    predictor.Save(file);
    return file.ToArray();
}

static FittedFrameRidge Load(byte[] file)
{
    using var source = new MemoryStream(file);
    return FittedFrameRidge.Load(source);
}

static void Rejects<TException>(string label, string word, Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException error) when (error.Message.Contains(word, StringComparison.Ordinal))
    {
        Console.WriteLine($"{label}: rejected");
        return;
    }

    throw new InvalidOperationException($"{label}: accepted.");
}

static void SameBits(string label, ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
{
    Require(MemoryMarshal.AsBytes(expected).SequenceEqual(MemoryMarshal.AsBytes(actual)), $"{label}: the bits differ.");
}

static void Near(string label, double expected, double actual)
{
    // The comparison is false for NaN, so NaN fails too.
    Require(Math.Abs(actual - expected) <= Tolerance, $"{label}: expected {expected:R}, found {actual:R}.");
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{label}: {actual:F6}"));
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
