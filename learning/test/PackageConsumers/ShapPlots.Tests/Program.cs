// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics.Tensors;
using System.Text.Json;
using System.Xml.Linq;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.MachineLearning.Explainability.Plot;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

// Draws the age and group example in docs/shap-plan.md. Each expected mean averages the probabilities that R fitted. The
// values behind a figure must also equal the explanation that it shows. The package checks publish this program trimmed,
// with Native AOT and for the browser, and every form must print the same lines.
CheckFormula();
CheckDense();

static void CheckFormula()
{
    ReadOnlyDataFrame reference =
    [
        ReadOnlySeries.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], "age"),
        ReadOnlySeries.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], "group"),
        ReadOnlySeries.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], "hits"),
    ];
    ReadOnlyDataFrame queries = [ReadOnlySeries.Create(["B", "A"], "group"), ReadOnlySeries.Create([12d, 8], "age")];
    var age = Formula.Continuous<double>("age", Center.Mean);
    var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
    var specification = Formula.Binomial("hits", 10).On(Formula.Intercept + (age * group)).Bind(reference);
    var fit = GeneralizedLinearModel.FitBinomial(specification, tolerance: 1e-13).GetFitOrThrow();
    var result = FormulaShap.Exact(fit, reference, queries, PredictionScale.Probability);
    var plots = ShapPlot.FromFormula(result, "Training rows");

    // R lists ages 8, 10 and 12 within each group. The first query has age 12 in group B, and the second age 8 in A.
    var probabilities = ReadFittedProbabilities();
    CheckWaterfall(plots.CreateWaterfall(0), result, 0, Expected(probabilities, age: 2, group: 1), "increases");
    CheckWaterfall(plots.CreateWaterfall(1), result, 1, Expected(probabilities, age: 0, group: 0), "decreases");

    var distribution = plots.CreateDistribution();
    Require(distribution.Inputs.Select(input => input.Name).SequenceEqual(["age", "group"]), "Age has the larger mean.");
    double[] changes = [result.GetValues(0)[0], result.GetValues(1)[0], result.GetValues(0)[1], result.GetValues(1)[1]];
    Require(changes.AsSpan().SequenceEqual([.. distribution.Inputs.SelectMany(input => input.Values)]),
        "The distribution must keep every signed contribution.");
    foreach (var input in distribution.Inputs)
    {
        Same((Math.Abs(input.Values[0]) + Math.Abs(input.Values[1])) / 2, input.MeanAbsoluteContribution);
        Require(input.Values[0] > 0 && input.Values[1] < 0, "The two queries move in opposite directions.");
        Console.WriteLine($"mean size of {input.Name}: {Percent(input.MeanAbsoluteContribution)}");
    }

    CheckPicture(distribution, "age   15.75", "Queries: 2", "percentage points");
}

static void CheckWaterfall(
    ShapWaterfall waterfall, FormulaShapResult result, int row, double[] expected, string bars)
{
    // The chart returns the probabilities and contributions of the result. Only its drawing multiplies them by 100.
    Same(expected[0], waterfall.BaseValue);
    Same(expected[3], waterfall.Prediction);
    Require(waterfall.BaseValue == result.BaseValues[row], "The figure must start at the mean of the result.");
    Require(waterfall.Prediction == result.Predictions[row], "The figure must end at the prediction.");
    Require(waterfall.Steps.Length == 2, "Each input has one step.");

    var level = waterfall.BaseValue;
    for (var i = 0; i < 2; i++)
    {
        var step = waterfall.Steps[i];
        Require(step.Name == result.InputNames[i], "Age has the larger change for both queries.");
        Same(expected[i + 1], step.Change);
        Require(step.Change == result.GetValues(row)[i], "The step must keep the change in the result.");
        Require(step.Start == level, "Each step must start where the last one ended.");
        level = step.End;
    }

    // The level where the bars meet comes from the reference, because the figure takes both bars from its own steps.
    Same(expected[0] + expected[1], waterfall.Steps[0].End);
    Same(waterfall.Prediction, level);
    Console.WriteLine($"{Percent(waterfall.BaseValue)} {Percent(waterfall.Steps[0].Change)} "
        + $"{Percent(waterfall.Steps[1].Change)} = {Percent(waterfall.Prediction)}");

    // Both bars have the same direction, so one layer holds them.
    var table = waterfall.Figure.Prepare().GetTable(bars);
    Require(table.Values<double>("lower").SequenceEqual(waterfall.Steps.Select(step => 100 * Math.Min(step.Start, step.End))),
        "A bar has the wrong lower end.");
    Require(table.Values<double>("upper").SequenceEqual(waterfall.Steps.Select(step => 100 * Math.Max(step.Start, step.End))),
        "A bar has the wrong upper end.");
    CheckPicture(waterfall,
        $"Reference mean   {(100 * expected[0]).ToString("F2", CultureInfo.InvariantCulture)}%",
        $"1. age   {Percent(expected[1])}",
        $"2. group   {Percent(expected[2])}",
        $"Prediction   {(100 * expected[3]).ToString("F2", CultureInfo.InvariantCulture)}%",
        "Probability of success",
        "Training rows (n = 9)");
}

static void CheckDense()
{
    // The explanation of a sum against zeros is the row itself. Changes of +3 and -3 have a mean size of 3.
    var zeros = Tensor.Create<double>([0, 0, 0], [1, 3]);
    var rows = Tensor.Create<double>([3, 1, -2, -3, 1, 2], [2, 3]);
    var result = Shap.Exact(new Sum(), zeros, rows);
    var plots = ShapPlot.FromDense(result, ["first", "second", "third"], "Zeros", "kg");
    var distribution = plots.CreateDistribution();
    Require(distribution.Inputs.Select(input => input.Name).SequenceEqual(["first", "third", "second"]),
        "The inputs must follow their mean size.");
    Require(distribution.Inputs[0].Values.SequenceEqual([3, -3]), "Both signs must remain.");
    Require(distribution.Inputs[0].MeanAbsoluteContribution == 3, "The signs must not cancel in the mean size.");
    CheckPicture(distribution, "first   3.00", "kg");

    // The last step adds the changes that do not fit, with their signs, and still lists each one.
    var waterfall = plots.CreateWaterfall(0, maxInputs: 2);
    var rest = waterfall.Steps[1];
    Require(rest.Change == -1 && rest.End == 2 && waterfall.Prediction == 2, "The remainder must keep its sign.");
    Require(rest.Members.Select(member => member.Name).SequenceEqual(["third", "second"]), "A member is missing.");
    Require(rest.Members.Select(member => member.Value).SequenceEqual([-2, 1]), "A member lost its sign.");
    CheckPicture(waterfall, "Other 2 inputs   -1.00", "Zeros (n = 1)");
    Console.WriteLine("signed changes of a sum: kept");
}

static void CheckPicture(ShapChart chart, params string[] labels)
{
    using var file = new MemoryStream();
    chart.Layout().WriteSvg(file);
    file.Position = 0;
    var picture = XElement.Load(file);
    var svg = picture.Name.Namespace;

    // Each drawn label has a title with its text, and paths from the bundled font. Leave out the title and description
    // of the whole picture, because they repeat the labels even if the picture shows others.
    string[] drawn = [.. picture.Elements().Descendants(svg + "title").Select(title => title.Value)];
    foreach (var label in labels)
    {
        Require(drawn.Any(text => text.Contains(label, StringComparison.Ordinal)), $"The picture does not show '{label}'.");
    }

    Require(picture.Descendants(svg + "path").Any(), "The picture has no paths.");
    var image = "data:image/svg+xml;base64," + Convert.ToBase64String(file.ToArray()) + "\"";
    Require(HtmlContentWriter.Render(chart).Contains(image, StringComparison.Ordinal), "The page has another picture.");
    Console.Write(chart);
}

// The starting value, the contributions of age and group, and the prediction, as probabilities.
static double[] Expected(double[] probabilities, int age, int group)
{
    var neither = probabilities.Average();
    var ageOnly = (probabilities[age] + probabilities[age + 3] + probabilities[age + 6]) / 3;
    var groupOnly = probabilities.Skip(3 * group).Take(3).Average();
    var both = probabilities[(3 * group) + age];
    return [neither, (ageOnly - neither + both - groupOnly) / 2, (groupOnly - neither + both - ageOnly) / 2, both];
}

static double[] ReadFittedProbabilities()
{
    using var source = typeof(Program).Assembly.GetManifestResourceStream("linear_models.json")
        ?? throw new InvalidOperationException("The program does not contain linear_models.json.");
    using var document = JsonDocument.Parse(source);
    var binomial = document.RootElement.GetProperty("cases").EnumerateArray()
        .Single(item => item.GetProperty("name").GetString() == "binomial");
    return [.. binomial.GetProperty("fittedValues").EnumerateArray().Select(value => value.GetDouble())];
}

// Writes a probability in percent, or a change in percentage points.
static string Percent(double value) => (100 * value).ToString("+0.00;-0.00", CultureInfo.InvariantCulture);

static void Same(double expected, double actual)
{
    // The unit tests allow 5e-13 for a mean of the values from R and 1e-12 for a change. A level adds a change to a mean.
    // The comparison is false for NaN, so NaN fails too.
    Require(Math.Abs(actual - expected) <= 2e-12, $"Expected {expected:R}, found {actual:R}.");
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

sealed class Sum() : RegressionModel(3)
{
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = features[i, 0] + features[i, 1] + features[i, 2];
        }
    }
}
