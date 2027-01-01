// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Axiotypic.Numerics;
using Axiotypic.Plot.Tests;

namespace Axiotypic.MachineLearning.Samples;

[Trait("Tier", "Functional")]
public sealed class ShapSampleTests
{
    [Fact]
    public async Task BothProgramsExplainTheTwoPredictionsFromTheFitInR()
    {
        var rows = await SampleOutput.BothLanguagesAsync("FormulaShap");
        var (first, second) = Reference();
        Check(rows[..7], "Age 12, group B", first);
        Check(rows[7..14], "Age 8, group A", second);
        Assert.Equal(["Both predictions", "================", "Input | Mean absolute SHAP"], rows[14..17]);
        Assert.Contains("Exact SHAP on the Probability scale for 2 query rows and 9 reference rows.", rows);

        static void Check(string[] rows, string query, Explanation expected) =>
            Assert.Equal([
                query,
                new string('=', query.Length),
                FormattableString.Invariant($"The reference mean is {expected.Baseline:F2}%."),
                FormattableString.Invariant($"The prediction is {expected.Prediction:F2}%."),
                "Input | Contribution (percentage points)",
                FormattableString.Invariant($"age | {expected.Age:+0.00;-0.00;0.00}"),
                FormattableString.Invariant($"group | {expected.Group:+0.00;-0.00;0.00}")
            ], rows);
    }

    [Fact]
    public async Task PosteriorMeansAgreeWithIntegrationAndBothContributionsMixAcrossChains()
    {
        var rows = await SampleOutput.BothLanguagesAsync("PosteriorShap");
        Assert.Equal("There were 0 divergences and 0 hits on the depth limit.", rows[0]);
        Assert.StartsWith("Every sampling check ran and found no problem.", rows[1], StringComparison.Ordinal);

        // The PosteriorShap guide describes the independent integration of the nine probabilities.
        var baseline = Value(rows[2], "The reference mean is ");
        var prediction = Value(rows[3], "The prediction is ");
        Assert.Equal(46.89385, baseline, tolerance: 1.0);
        Assert.Equal(69.27158, prediction, tolerance: 1.0);
        Assert.Equal("Input | Mean | Lower | Upper | Positive (%) | MCSE | Rank R-hat | Bulk ESS | Tail ESS", rows[4]);
        var age = Check(rows[5], "age", 18.25109, 97, 100);
        var group = Check(rows[6], "group", 4.12664, 65, 80);
        Assert.Contains("Mean absolute SHAP across queries", rows);
        Assert.Contains("Exact SHAP on the Probability scale for 1 query row and 9 reference rows.", rows);
        var mean = Assert.Single(rows, row => row.StartsWith("The posterior mean of the base value is ", StringComparison.Ordinal));
        Assert.Equal(baseline, 100 * double.Parse(mean.Split(' ')[^1].TrimEnd('.'), CultureInfo.InvariantCulture), 0.0051); // Two decimals.
        Assert.Contains("The mean and central 95% credible interval use the posterior weights of the draws.", rows);
        Assert.Equal(prediction, baseline + age + group, 0.02001); // Four rounded values.

        static double Check(string row, string input, double reference, double minPositive, double maxPositive)
        {
            var cells = row.Split(" | ");
            Assert.Equal(input, cells[0]);
            double[] values = [.. cells.Skip(1).Select(cell => double.Parse(cell, CultureInfo.InvariantCulture))];
            Assert.Equal(8, values.Length);
            var (mean, lower, upper, error) = (values[0], values[1], values[2], values[4]);
            Assert.True(lower < mean && mean < upper);
            Assert.True(input == "age" ? lower > 0 : lower < 0);
            Assert.InRange(values[3], minPositive, maxPositive);
            Assert.InRange(error, 0.01, 0.5);
            // Allow four Monte Carlo standard errors plus rounding of the printed mean and error.
            Assert.Equal(reference, mean, 4 * error + 0.006);
            Assert.InRange(values[5], 0.99, 1.01); // Rank R-hat.
            Assert.InRange(values[6], 400, double.MaxValue); // Bulk ESS.
            Assert.InRange(values[7], 400, double.MaxValue); // Tail ESS.
            return mean;
        }

        static double Value(string line, string prefix)
        {
            Assert.StartsWith(prefix, line, StringComparison.Ordinal);
            Assert.EndsWith("%.", line, StringComparison.Ordinal);
            return double.Parse(line[prefix.Length..^2], CultureInfo.InvariantCulture);
        }
    }

    [Fact]
    public async Task BothLanguagesDrawTheSameWaterfallAndSignedContributions()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var extension in new[] { "cs", "fsx" })
            {
                var directory = Path.Combine(root.FullName, extension);
                var result = await SampleProgram.RunSampleAsync("ShapPlots." + extension, SampleProgram.DefaultLimit, directory);
                result.EnsureSuccess();
                Assert.Equal(["waterfall.svg", "distribution.svg"], result.StandardOutput.Split('\n'));
            }

            var (first, second) = Reference();
            XNamespace svg = "http://www.w3.org/2000/svg";
            var waterfall = await Read("waterfall.svg");
            var levels = Labels(waterfall);
            Assert.Contains(FormattableString.Invariant($"Reference mean   {first.Baseline:F2}%"), levels);
            Assert.Contains(FormattableString.Invariant($"1. age   +{first.Age:F2}"), levels);
            Assert.Contains(FormattableString.Invariant($"2. group   +{first.Group:F2}"), levels);
            Assert.Contains(FormattableString.Invariant($"Prediction   {first.Prediction:F2}%"), levels);

            // The two bars meet at the end of the first contribution.
            var bars = PathData(waterfall, "#007571").Split('M', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(2, bars.Length);
            var age = bars[0].Split(['L', ' ']);
            var group = bars[1].Split(['L', ' ']);
            Assert.Equal(age[2], group[0]);
            var start = double.Parse(age[0], CultureInfo.InvariantCulture);
            var join = double.Parse(age[2], CultureInfo.InvariantCulture);
            var end = double.Parse(group[2], CultureInfo.InvariantCulture);
            Assert.True(start < join && join < end);
            Assert.Equal(first.Age / (first.Age + first.Group), (join - start) / (end - start), 0.0001);

            var distribution = await Read("distribution.svg", (0, 0));
            var labels = Labels(distribution);
            Assert.Contains("Queries: 2", distribution.Element(svg + "title")!.Value, StringComparison.Ordinal);
            Assert.Contains(FormattableString.Invariant($"age   {(first.Age - second.Age) / 2:F2}"), labels);
            Assert.Contains(FormattableString.Invariant($"group   {(first.Group - second.Group) / 2:F2}"), labels);

            // Compare signed distances from zero, independent of page size and font metrics.
            var line = PathData(distribution, "#69798a");
            var zero = double.Parse(line.AsSpan(1, line.IndexOf(' ', StringComparison.Ordinal) - 1), CultureInfo.InvariantCulture);
            var dots = distribution.Descendants(svg + "g").Single(g => (string?)g.Attribute("fill") == "#006086");
            var offsets = dots.Elements(svg + "use").Select(dot => (double)dot.Attribute("x")! - zero).ToArray();
            Assert.Equal(4, offsets.Length);
            Assert.True(offsets[0] > 0);
            var scale = offsets[0] / first.Age;
            Assert.Equal(second.Age, offsets[1] / scale, 0.001);
            Assert.Equal(first.Group, offsets[2] / scale, 0.001);
            Assert.Equal(second.Group, offsets[3] / scale, 0.001);

            string PathData(XElement chart, string color) => chart.Descendants(svg + "path")
                .Single(path => (string?)path.Attribute("stroke") == color).Attribute("d")!.Value;

            string[] Labels(XElement chart) => chart.Descendants(svg + "title").Select(node => node.Value).ToArray();

            async Task<XElement> Read(string name, params (int Panel, int Mark)[] rules)
            {
                var token = TestContext.Current.CancellationToken;
                var bytes = await File.ReadAllBytesAsync(Path.Combine(root.FullName, "cs", name), token);
                Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(root.FullName, "fsx", name), token));
                AxisClearance.Check(Encoding.UTF8.GetString(bytes), rules);
                using var stream = new MemoryStream(bytes);
                var chart = XElement.Load(stream);
                Assert.Equal(svg + "svg", chart.Name);
                var title = chart.Element(svg + "title")!.Value;
                Assert.Contains("Probability of success", title, StringComparison.Ordinal);
                Assert.Contains("Training rows (n = 9)", title, StringComparison.Ordinal);
                Assert.Contains("percentage points", chart.Element(svg + "desc")!.Value, StringComparison.Ordinal);
                return chart;
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private readonly record struct Explanation(double Baseline, double Age, double Group, double Prediction);

    private static (Explanation First, Explanation Second) Reference()
    {
        var cases = ReferenceFile.Load("linear_models.json").GetProperty("cases");
        var p = ReferenceFile.Doubles(ReferenceFile.Find(cases, "binomial").GetProperty("fittedValues"));
        return (Explain(2, 1), Explain(0, 0));

        // R lists ages 8, 10 and 12 within each group. Average the two orders of adding age and group.
        Explanation Explain(int age, int group)
        {
            var baseline = p.Average();
            var ageOnly = (p[age] + p[age + 3] + p[age + 6]) / 3;
            var groupOnly = (p[3 * group] + p[3 * group + 1] + p[3 * group + 2]) / 3;
            var prediction = p[3 * group + age];
            return new(100 * baseline, 50 * (ageOnly - baseline + prediction - groupOnly),
                50 * (groupOnly - baseline + prediction - ageOnly), 100 * prediction);
        }
    }
}
