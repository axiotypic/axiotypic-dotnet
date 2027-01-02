// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

// The package checks also publish this program for the browser, where it must print the same lines. The last bits of a
// result can differ there, so a result is checked to a tolerance and printed with six decimals.
// Allow rounding in the linear predictors and the predicted means.
const double Tolerance = 1e-12;

// The fits in the saved predictors stopped this close to the exact estimates.
const double FitTolerance = 1e-7;

int[] successCounts = [2, 3, 4, 3, 5, 7, 4, 6, 8];
int[] trialCounts = [10, 10, 10, 10, 10, 10, 10, 10, 10];
var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group",
    categories: new CategorySet<string>(["C", "A", "B"]));
var successes = Series.Create(successCounts, name: "successes");
var trials = Series.Create(trialCounts, name: "trials");

// A is the reference group. Each row is the intercept, age, B, C, age in B and age in C.
string[] names = ["Intercept", "age", "group[B]", "group[C]", "age:group[B]", "age:group[C]"];
double[][] matrix =
[
    [1, 8, 0, 0, 0, 0], [1, 10, 0, 0, 0, 0], [1, 12, 0, 0, 0, 0],
    [1, 8, 1, 0, 8, 0], [1, 10, 1, 0, 10, 0], [1, 12, 1, 0, 12, 0],
    [1, 8, 0, 1, 0, 8], [1, 10, 0, 1, 0, 10], [1, 12, 0, 1, 0, 12],
];

// These coefficients give the log odds below, row by row, with no rounding.
double[] crossedBeta = [-2.5, 0.25, -4, 2, 0.5, -0.25];
double[] crossedLogOdds = [-0.5, 0, 0.5, -0.5, 1, 2.5, -0.5, -0.5, -0.5];
double[] additiveBeta = [-2.5, 0.25, 1, -0.5];
double[] additiveLogOdds = [-0.5, 0, 0.5, 0.5, 1, 1.5, -1, -0.5, 0];

var ageTerm = Formula.Continuous<double>("age");
var groupTerm = Formula.Categorical<string>("group");
var counts = Formula.Binomial("successes", "trials");
DataFrame observations = [age, group, successes, trials];
Console.Write(observations);
var groupColumn = Col.Named<string>("group");
var ageColumn = Col.Named<double>("age");
var inputs = FrameSchema.Create(groupColumn, ageColumn);
var bound = observations.Bind(inputs);
Require(ReferenceEquals(bound.Column(ageColumn), age) && ReferenceEquals(bound.Column(groupColumn), group),
    "The schema must select the original series in either order.");
Require(observations.Check(inputs, exact: true).Issues.Count == 2, "Both response columns are extra.");
var selected = observations.SelectColumns(groupColumn, ageColumn).WithColumn(successes).WithColumn(trials)
    .TakeRows(observations.SelectRows(ageColumn.IsPresent()));
Check("selected frame", counts.On(Formula.Intercept + (ageTerm * groupTerm), Link.Logit).Bind(selected),
    6, crossedBeta, crossedLogOdds);

// Exercise categorical columns after trimming the browser program. Each group has one count pair per age.
var batch = selected.SliceRows(0, 3).AppendRows(selected.SliceRows(3, 6));
var stacked = batch.PivotLonger("outcome", "count", Col.Named<int>("successes"), Col.Named<int>("trials"));
var paired = stacked.PivotWider(Col.Named<string>("outcome"), Col.Named<int>("count"), maxColumns: 4);
var groups = selected.SelectColumns(groupColumn).DistinctRows(DuplicateRetention.First, groupColumn);
var matched = paired.JoinWithPositions(groups, groupColumn, groupColumn, JoinKind.Inner, JoinRelationship.ManyToOne, 9);
Require(matched.RightRows.SequenceEqual(new[] { 0, 0, 0, 1, 1, 1, 2, 2, 2 })
    && matched.Frame.Column<int>("successes").SequenceEqual(successCounts)
    && matched.Frame.Column<int>("trials").SequenceEqual(trialCounts), "Each count pair must stay with its group.");

var crossed = Binomial(successes, trials).On(Intercept + (age * group), Link.Logit);
Check("series operators", crossed, 6, crossedBeta, crossedLogOdds);
Check("series Cross", Binomial(successes, trials).On(Intercept + Cross(age, group), Link.Logit),
    6, crossedBeta, crossedLogOdds);
Check("series Effect", Binomial(successes, trials).On(Intercept + (Effect(age) * Effect(group)), Link.Logit),
    6, crossedBeta, crossedLogOdds);
Check("builder", Build(interaction: true), 6, crossedBeta, crossedLogOdds);
Check("frame formula", counts.On(Formula.Intercept + (ageTerm * groupTerm), Link.Logit).Bind(observations),
    6, crossedBeta, crossedLogOdds);

// Arrays carry no names or categories, so the builder takes both.
var arrays = new DesignMatrixBuilder().Intercept()
    .Continuous("age", [8d, 10, 12, 8, 10, 12, 8, 10, 12])
    .Categorical("group", ["A", "A", "A", "B", "B", "B", "C", "C", "C"], levels: ["A", "B", "C"])
    .Interaction("age", "group").Build();
Check("builder from arrays", new RegressionSpec(arrays, Response.Binomial(successCounts, trialCounts), Link.Logit),
    6, crossedBeta, crossedLogOdds);

var readAge = ReadOnlySeries.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
var readGroup = ReadOnlySeries.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group",
    categories: ReadOnlyCategorySet.Create<string>(["C", "A", "B"]));
Check("read-only series", Binomial(successes, trials).On(Intercept + (readAge * readGroup), Link.Logit),
    6, crossedBeta, crossedLogOdds);

Check("additive series", Binomial(successes, trials).On(Intercept + age + group, Link.Logit),
    4, additiveBeta, additiveLogOdds);
Check("additive builder", Build(interaction: false), 4, additiveBeta, additiveLogOdds);
Check("additive frame formula", counts.On(Formula.Intercept + ageTerm + groupTerm, Link.Logit).Bind(observations),
    4, additiveBeta, additiveLogOdds);
Check("interaction removed", crossed.Without(crossed.Design.Schema.Interaction("age", "group")),
    4, additiveBeta, additiveLogOdds);

// Another program fitted these models and saved them. This one has no package that fits.
// The mean of the line is 3 + 1.5 x + shift.
CheckSaved("saved line", "line", [6, 1.5],
    [ReadOnlySeries.Create([3, -3], name: "shift"), ReadOnlySeries.Create([0d, 1], name: "x")]);

// Site a had two visits in 4 hours, and b had nine in 3 hours.
CheckSaved("saved visits", "visits", [6, 5],
    [ReadOnlySeries.Create(["b", "a"], name: "site"), ReadOnlySeries.Create([2, 10], name: "hours")]);

// The means of the four schools are 1, 3, 5 and 7. Each moves 5% of its distance to their mean, 4.
CheckSaved("saved schools", "schools", [6.85, 1.15], [ReadOnlySeries.Create(["West", "North"], name: "school")]);

// This one has two draws of a Bayesian model, with weights of 1/4 and 3/4. After 0.5 hours the log odds in class b are 0.55 and
// 0.8. Two hours before the start they are -3.5 and -3 in class a.
double[][] inDraws = [[Logistic(0.55), Logistic(0.8)], [Logistic(-3.5), Logistic(-3)]];
ReadOnlyDataFrame students =
[
    ReadOnlySeries.Create([0.5, -2], name: "hours"),
    ReadOnlySeries.Create(["b", "a"], name: "class"),
    ReadOnlySeries.Create([10, 10], name: "sat"),
];
CheckSaved("saved classes", "classes", [.. inDraws.Select(row => (0.25 * row[0]) + (0.75 * row[1]))], students);
CheckDraws("draws of the classes", "classes", [0.25, 0.75], inDraws, students);

// At a level of 0.9 each tail has less weight than either draw, so the limits are the two draws.
CheckIntervals("intervals of the classes", "classes", IntervalKind.Credible, [.. inDraws.Select(row => (row.Min(), row.Max()))], students);

// The standard error of a log rate is one over the square root of the count, and 1.6448536 is the 95% point of the normal
// distribution.
CheckIntervals("intervals of the visits", "visits", IntervalKind.Confidence,
    [(6 * Math.Exp(-1.6448536269514722 / 3), 6 * Math.Exp(1.6448536269514722 / 3))],
    [ReadOnlySeries.Create(["b"], name: "site"), ReadOnlySeries.Create([2], name: "hours")]);

RegressionSpec Build(bool interaction)
{
    var builder = new DesignMatrixBuilder().Intercept().Continuous(age).Categorical(group);
    if (interaction)
    {
        builder.Interaction(age, group);
    }

    return new RegressionSpec(builder.Build(), Response.Binomial(successes, trials), Link.Logit);
}

// The additive model has the first four columns of the crossed one.
void Check(string label, RegressionSpec spec, int columns, double[] beta, double[] logOdds)
{
    var design = spec.Design;
    var found = design.Schema.Columns.Select(column => column.DisplayName).ToArray();
    Require(found.SequenceEqual(names[..columns]), $"{label}: found the columns {string.Join(", ", found)}.");
    Require(design.RowCount == matrix.Length, $"{label}: found {design.RowCount} rows.");
    for (var row = 0; row < matrix.Length; row++)
    {
        Require(design.RowSpan(row).SequenceEqual(matrix[row].AsSpan(0, columns)), $"{label}: row {row} differs.");
    }

    Require(spec.Link == Link.Logit && spec.Response is BinomialResponse response &&
        response.Successes.SequenceEqual(successCounts) && response.Trials.SequenceEqual(trialCounts),
        $"{label}: the link or the counts differ.");

    var coefficients = design.Schema.BindCoefficients(beta);
    var eta = spec.LinearPredictor(coefficients);
    var means = spec.PredictMean(coefficients);
    Require(means.Length == logOdds.Length, $"{label}: found {means.Length} predictions.");
    for (var row = 0; row < means.Length; row++)
    {
        var expected = 1 / (1 + Math.Exp(-logOdds[row]));
        Require(Math.Abs(eta[row] - logOdds[row]) <= Tolerance, $"{label}: unexpected log odds in row {row}.");
        Require(spec.InverseLink(eta[row]) == means[row], $"{label}: the inverse link differs in row {row}.");
        Require(Math.Abs(means[row] - expected) <= Tolerance,
            $"{label}: expected the prediction {expected:R} in row {row}, found {means[row]:R}.");
    }

    Console.WriteLine($"{label}: {string.Join(", ", means.Select(Text))}");
}

static RegressionPredictor Load(string label, string resource)
{
    using var file = typeof(Program).Assembly.GetManifestResourceStream(resource)
        ?? throw new InvalidOperationException($"{label}: the program has no file with this name.");
    return RegressionPredictor.Load(file);
}

static void CheckSaved(string label, string resource, double[] expected, ReadOnlyDataFrame frame)
{
    var predictor = Load(label, resource);
    Require(frame.Check(FrameSchema.Create([.. predictor.Inputs])).Issues.Count == 0, $"{label}: the frame has other columns.");
    var means = predictor.Predict(frame);
    Require(means.Length == expected.Length, $"{label}: found {means.Length} predictions.");
    for (var row = 0; row < means.Length; row++)
    {
        Require(Math.Abs(means[row] - expected[row]) <= FitTolerance,
            $"{label}: expected the prediction {expected[row]:R} in row {row}, found {means[row]:R}.");
    }

    Console.WriteLine($"{label} on the scale {predictor.DefaultScale}: {string.Join(", ", means.Select(Text))}");
}

static void CheckDraws(string label, string resource, double[] weights, double[][] expected, ReadOnlyDataFrame frame)
{
    var predictor = Load(label, resource);
    var draws = predictor.PredictDraws(frame);
    // The model calculated the weights from logs, so they are rounded.
    var hasWeights = draws.DrawCount == weights.Length && draws.Weights().Zip(weights, (x, y) => Math.Abs(x - y)).Max() <= Tolerance;
    Require(predictor.Source == PredictorSource.Posterior && hasWeights, $"{label}: the weights differ.");
    for (var row = 0; row < expected.Length; row++)
    {
        var found = draws.Row(row).ToArray();
        Require(found.Length == expected[row].Length && found.Zip(expected[row], (x, y) => Math.Abs(x - y)).Max() <= FitTolerance,
            $"{label}: found {string.Join(", ", found.Select(Text))} in row {row}.");
    }

    Console.WriteLine($"{label}: {string.Join(", ", expected.SelectMany(row => row).Select(Text))}");
}

static void CheckIntervals(string label, string resource, IntervalKind kind, (double Lower, double Upper)[] expected, ReadOnlyDataFrame frame)
{
    var intervals = Load(label, resource).PredictIntervals(frame, level: 0.9);
    Require(intervals.Kind == kind && intervals.RowCount == expected.Length, $"{label}: the kind or the number of rows differs.");
    for (var row = 0; row < expected.Length; row++)
    {
        var (lower, upper) = expected[row];
        Require(Math.Abs(intervals.Lower[row] - lower) <= 10 * FitTolerance && Math.Abs(intervals.Upper[row] - upper) <= 10 * FitTolerance,
            $"{label}: expected {lower:R} to {upper:R} in row {row}, found {intervals.Lower[row]:R} to {intervals.Upper[row]:R}.");
    }
}

static double Logistic(double logOdds) => 1 / (1 + Math.Exp(-logOdds));

static string Text(double value) => value.ToString("F6", CultureInfo.InvariantCulture);

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
