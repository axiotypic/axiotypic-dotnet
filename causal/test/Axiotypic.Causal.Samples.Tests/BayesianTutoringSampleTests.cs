// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Axiotypic.Causal.Samples;

[Trait("Tier", "Functional")]
public sealed class BayesianTutoringSampleTests
{
    [Fact]
    public async Task BothProgramsAgreeWithNumericalIntegrationAndPassTheSamplingChecks()
    {
        var lines = await SampleProgram.OutputAsync("BayesianTutoring.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("BayesianTutoring.fsx"));

        var control = Row(lines, "control");
        var treated = Row(lines, "treated");
        var difference = Row(lines, "difference");
        // Averaging the two probabilities separately on the tutoring.R grid gives 47.15% and 59.92%.
        // Check each to one percentage point, then use the reference tolerance for their difference.
        Assert.Equal(0.4715, Parse(control[1]), 0.01);
        Assert.Equal(0.5992, Parse(treated[1]), 0.01);
        Assert.Equal(Parse(treated[1]) - Parse(control[1]), Parse(difference[1]),
            Rounding(treated[1]) + Rounding(control[1]) + Rounding(difference[1]) + 1e-12);
        Assert.InRange(Parse(difference[3]), -1, 0);
        Assert.InRange(Parse(difference[4]), Parse(difference[1]), 1);

        double error = Parse(difference[5]);
        Assert.True(double.IsFinite(error) && error > 0);
        Assert.InRange(Parse(difference[6]), 400, double.MaxValue);
        Assert.InRange(Parse(difference[7]), 400, double.MaxValue);
        Assert.InRange(Parse(difference[8]), double.Epsilon, 1.01);
        Assert.Contains("Divergences: 0. Hits on the depth limit: 0.", lines);
        Assert.Single(lines, line => line.StartsWith("Every sampling check ran and found no problem.", StringComparison.Ordinal));

        // Use the same integration bound and Monte Carlo tolerance as the per-draw tests.
        var path = Path.Combine(AppContext.BaseDirectory, "tutoring.json");
        using var file = JsonDocument.Parse(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        var example = file.RootElement.GetProperty("cases")[0];
        var reference = example.GetProperty("difference");
        Assert.Equal(reference.GetProperty("standardDeviation").GetDouble(), Parse(difference[2]), 0.01);
        double bound = reference.GetProperty("meanBound").GetDouble();
        double multiple = example.GetProperty("comparison").GetProperty("multiple").GetDouble();
        Assert.Equal(reference.GetProperty("mean").GetDouble(), Parse(difference[1]),
            (multiple * double.Hypot(error, bound)) + Rounding(difference[1]));
    }

    [Fact]
    public async Task BothPlotsShowTheSameEstimatesAndIntervalsWithAndWithoutTheGraph()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var output = await Run("cs");
            Assert.Equal(output, await Run("fsx"));
            var summary = Assert.Single(output.Split('\n'), line => line.StartsWith("All 200 training rows", StringComparison.Ordinal));
            Assert.Contains("Frequentist probabilities are 0.45 under tutoring = 0 and 0.6 under tutoring = 1. " +
                "The probability difference is 0.15. Confidence interval from 0.00588932 to 0.294111.", summary, StringComparison.Ordinal);

            // The other sample shows the same Bayesian estimates with fewer digits.
            var lines = await SampleProgram.OutputAsync("BayesianTutoring.cs");
            var difference = Row(lines, "difference");
            string[] shown = [Row(lines, "control")[1], Row(lines, "treated")[1], difference[1], difference[3], difference[4]];
            var bayesian = Regex.Match(summary, @"Bayesian probabilities are (\S+) under tutoring = 0 and (\S+) under tutoring = 1\. " +
                @"The probability difference is (\S+)\. Credible interval from (\S+) to (\S+)\.$");
            Assert.True(bayesian.Success, summary);
            Assert.All(shown, (text, index) =>
                Assert.Equal(Parse(text), Parse(bayesian.Groups[index + 1].Value), Rounding(text) + 1e-6));

            XNamespace svg = "http://www.w3.org/2000/svg";
            var estimates = await Check("estimates.svg", "0 0 840 400", "All 200 training rows, equally weighted");
            var combined = await Check("tutoring.svg", "0 0 1194 400", "Causal graph and standardized probabilities");
            var graph = combined.Element(svg + "desc")!.Value;
            Assert.Contains("prior [observed] [adjusted]", graph, StringComparison.Ordinal);
            Assert.Contains("prior -> tutoring\nprior -> passed\ntutoring -> passed", graph, StringComparison.Ordinal);
            Assert.Contains("Outcome model check Pass", graph, StringComparison.Ordinal);
            Assert.Contains("tutoring.svg\n\n" + graph[..graph.IndexOf("\nAll 200", StringComparison.Ordinal)].TrimEnd(), output, StringComparison.Ordinal);
            Assert.Empty(Arrows(estimates));
            Assert.Equal(3, Arrows(combined).Length);

            XElement[] Arrows(XElement picture) =>
                picture.Elements(svg + "path").Where(path => (string?)path.Attribute("stroke") == "#435869").ToArray();

            async Task<string> Run(string extension)
            {
                var directory = Path.Combine(root.FullName, extension);
                var result = await SampleProgram.RunSampleAsync("Effects." + extension, SampleProgram.DefaultLimit, directory);
                result.EnsureSuccess();
                return result.StandardOutput;
            }

            async Task<XElement> Check(string name, string viewBox, string title)
            {
                var token = TestContext.Current.CancellationToken;
                var bytes = await File.ReadAllBytesAsync(Path.Combine(root.FullName, "cs", name), token);
                Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(root.FullName, "fsx", name), token));
                using var stream = new MemoryStream(bytes);
                var picture = XElement.Load(stream);
                Assert.Equal(svg + "svg", picture.Name);
                Assert.Equal(viewBox, (string?)picture.Attribute("viewBox"));
                Assert.Equal(title, picture.Element(svg + "title")!.Value);
                Assert.Contains(summary, picture.Element(svg + "desc")!.Value, StringComparison.Ordinal);
                var labels = picture.Descendants(svg + "title").Select(node => node.Value).ToArray();
                Assert.Contains("Confidence interval", labels);
                Assert.Contains("Credible interval", labels);

                // SVG y increases down the page. Only the credible interval crosses the zero line.
                var paths = picture.Descendants(svg + "path");
                var zero = Segments(paths.Single(path => (string?)path.Attribute("stroke") == "#5f6c7a")).Single().Start;

                // The end caps are horizontal, so only the intervals themselves have two different values of y.
                var intervals = paths.Where(path => (string?)path.Attribute("stroke") == "#007a7d").SelectMany(Segments)
                    .Where(segment => segment.Start != segment.End).ToArray();
                Assert.Equal(2, intervals.Length);
                var confidence = intervals[0];
                var credible = intervals[1];
                Assert.True(confidence.End < confidence.Start && confidence.Start < zero);
                Assert.True(credible.End < zero && zero < credible.Start);
                return picture;
            }

            // Each straight segment has the form M x y L x y. Keep just the two y coordinates.
            static (double Start, double End)[] Segments(XElement path) => path.Attribute("d")!.Value
                .Split('M', StringSplitOptions.RemoveEmptyEntries)
                .Select(segment => segment.Split(['L', ' '], StringSplitOptions.RemoveEmptyEntries))
                .Select(coords => (Parse(coords[1]), Parse(coords[3]))).ToArray();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    // No cell in this table has a space, so each row splits into its name, mean, sd, limits, error, two sample sizes and R-hat.
    private static string[] Row(string[] lines, string name) =>
        lines.Single(line => line.StartsWith(name + " ", StringComparison.Ordinal)).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    // Half a unit in the last place shown.
    private static double Rounding(string text) => 0.5 * Math.Pow(10, text.IndexOf('.', StringComparison.Ordinal) + 1 - text.Length);

    private static double Parse(string text) => double.Parse(text, CultureInfo.InvariantCulture);
}
