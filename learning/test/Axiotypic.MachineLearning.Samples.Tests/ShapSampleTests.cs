// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning.Samples;

[Trait("Tier", "Functional")]
public sealed class ShapSampleTests
{
    [Fact]
    public async Task BothProgramsExplainTheTwoPredictionsFromTheFitInR()
    {
        var lines = await BothLanguagesAsync("FormulaShap");
        var (first, second) = Reference();
        Check(lines[..5], "Age 12, group B", first);
        Check(lines[5..10], "Age 8, group A", second);
        Assert.Contains("Mean absolute SHAP", lines[10], StringComparison.Ordinal);
        Assert.Contains("Exact SHAP on the Probability scale for 2 query rows and 9 reference rows.", lines);

        static void Check(string[] rows, string query, Explanation expected) =>
            Assert.Equal([
                query,
                FormattableString.Invariant($"Reference mean {expected.Baseline:F2}%"),
                FormattableString.Invariant($"age {expected.Age:+0.00;-0.00;0.00} percentage points"),
                FormattableString.Invariant($"group {expected.Group:+0.00;-0.00;0.00} percentage points"),
                FormattableString.Invariant($"Prediction {expected.Prediction:F2}%")
            ], rows);
    }

    [Fact]
    public async Task PosteriorMeansAgreeWithIntegrationAndBothContributionsMixAcrossChains()
    {
        var lines = await BothLanguagesAsync("PosteriorShap");
        Assert.Equal("Divergences 0", lines[0]);
        Assert.Equal("Depth limit hits 0", lines[1]);
        Assert.Equal("Sampling checks passed True", lines[2]);

        // The PosteriorShap guide describes the independent integration of the nine probabilities.
        var baseline = Value(lines[3], "Reference mean ", "%");
        var prediction = Value(lines[4], "Prediction ", "%");
        Assert.Equal(46.89385, baseline, tolerance: 1.0);
        Assert.Equal(69.27158, prediction, tolerance: 1.0);
        var age = Check(lines[5..12], "age", 18.25109, 97, 100);
        var group = Check(lines[12..19], "group", 4.12664, 65, 80);
        Assert.Equal("Mean absolute SHAP across queries", lines[19]);
        Assert.Contains("Exact SHAP on the Probability scale for 1 query row and 9 reference rows.", lines);
        Assert.Contains(lines, line => line.Contains("central 95% credible interval", StringComparison.Ordinal));
        Assert.Equal(prediction, baseline + age + group, 0.02001); // Four rounded values.

        static double Check(string[] rows, string input, double reference, double minPositive, double maxPositive)
        {
            Assert.Equal(7, rows.Length);
            var mean = Value(rows[0], input + " ", " percentage points");
            const string Interval = "95% credible interval [";
            Assert.StartsWith(Interval, rows[1], StringComparison.Ordinal);
            Assert.EndsWith("]", rows[1], StringComparison.Ordinal);
            var bounds = rows[1][Interval.Length..^1].Split(", ", StringSplitOptions.None);
            Assert.Equal(2, bounds.Length);
            var lower = double.Parse(bounds[0], CultureInfo.InvariantCulture);
            var upper = double.Parse(bounds[1], CultureInfo.InvariantCulture);
            Assert.True(lower < mean && mean < upper);
            Assert.True(input == "age" ? lower > 0 : lower < 0);
            Assert.InRange(Value(rows[2], "Probability positive ", "%"), minPositive, maxPositive);

            var error = Value(rows[3], "Monte Carlo standard error ", " percentage points");
            Assert.InRange(error, 0.01, 0.5);
            // Allow four Monte Carlo standard errors plus rounding of the printed mean and error.
            Assert.Equal(reference, mean, 4 * error + 0.006);
            Assert.InRange(Value(rows[4], "Rank R-hat "), 0.99, 1.01);
            Assert.InRange(Value(rows[5], "Bulk ESS "), 400, double.MaxValue);
            Assert.InRange(Value(rows[6], "Tail ESS "), 400, double.MaxValue);
            return mean;
        }

        static double Value(string line, string prefix, string suffix = "")
        {
            Assert.StartsWith(prefix, line, StringComparison.Ordinal);
            Assert.EndsWith(suffix, line, StringComparison.Ordinal);
            return double.Parse(line.AsSpan(prefix.Length, line.Length - prefix.Length - suffix.Length), CultureInfo.InvariantCulture);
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

            var distribution = await Read("distribution.svg");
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

            async Task<XElement> Read(string name)
            {
                var token = TestContext.Current.CancellationToken;
                var bytes = await File.ReadAllBytesAsync(Path.Combine(root.FullName, "cs", name), token);
                Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(root.FullName, "fsx", name), token));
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

    private static async Task<string[]> BothLanguagesAsync(string name)
    {
        var lines = await SampleProgram.OutputAsync(name + ".cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync(name + ".fsx"));
        return lines;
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
