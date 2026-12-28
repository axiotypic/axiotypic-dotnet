// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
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

        double control = Number("ControlProbability");
        double treated = Number("TreatedProbability");
        double difference = Number("ProbabilityDifference");
        // Averaging the two probabilities separately on the tutoring.R grid gives 47.15% and 59.92%.
        // Check each to one percentage point, then use the reference tolerance for their difference.
        Assert.Equal(0.4715, control, 0.01);
        Assert.Equal(0.5992, treated, 0.01);
        // Each of the three printed probabilities can round by half a unit in the sixth decimal place.
        Assert.Equal(treated - control, difference, 1.5e-6);
        var (lower, upper) = Interval(lines);
        Assert.InRange(Parse(lower), -1, 0);
        Assert.InRange(Parse(upper), difference, 1);

        double error = Number("Monte Carlo standard error");
        double size = Number("Mean ESS");
        Assert.InRange(size, 400, double.MaxValue);
        Assert.True(double.IsFinite(error) && error > 0);
        Assert.Equal(Number("Posterior SD") / Math.Sqrt(size), error, 2e-8);
        Assert.InRange(Number("Rank R-hat"), double.Epsilon, 1.01);
        Assert.InRange(Number("Bulk ESS"), 400, double.MaxValue);
        Assert.InRange(Number("Tail ESS"), 400, double.MaxValue);
        Assert.Equal("0", Field(lines, "Divergences"));
        Assert.Equal("0", Field(lines, "Depth limit hits"));
        Assert.Equal("True", Field(lines, "Sampling checks passed"));

        // Use the same integration bound and Monte Carlo tolerance as the per-draw tests.
        var path = Path.Combine(AppContext.BaseDirectory, "tutoring.json");
        using var file = JsonDocument.Parse(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        var example = file.RootElement.GetProperty("cases")[0];
        var reference = example.GetProperty("difference");
        Assert.Equal(reference.GetProperty("standardDeviation").GetDouble(), Number("Posterior SD"), 0.01);
        double bound = reference.GetProperty("meanBound").GetDouble();
        double multiple = example.GetProperty("comparison").GetProperty("multiple").GetDouble();
        Assert.Equal(reference.GetProperty("mean").GetDouble(), difference, multiple * double.Hypot(error, bound) + 0.5e-6);

        double Number(string label) => Parse(Field(lines, label));
    }

    [Fact]
    public async Task BothPlotsShowTheSameEstimatesAndIntervalsWithAndWithoutTheGraph()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var summary = await Run("cs");
            Assert.Equal(summary, await Run("fsx"));
            Assert.Contains("Frequentist probabilities are 0.45 under tutoring = 0 and 0.6 under tutoring = 1. " +
                "The probability difference is 0.15. Confidence interval from 0.00588932 to 0.294111.", summary, StringComparison.Ordinal);

            var lines = await SampleProgram.OutputAsync("BayesianTutoring.cs");
            var (lower, upper) = Interval(lines);
            Assert.Contains($"Bayesian probabilities are {Field(lines, "ControlProbability")} under tutoring = 0 " +
                $"and {Field(lines, "TreatedProbability")} under tutoring = 1. " +
                $"The probability difference is {Field(lines, "ProbabilityDifference")}. " +
                $"Credible interval from {lower} to {upper}.", summary, StringComparison.Ordinal);

            XNamespace svg = "http://www.w3.org/2000/svg";
            var estimates = await Check("estimates.svg", "0 0 840 400", "All 200 training rows, equally weighted");
            var combined = await Check("tutoring.svg", "0 0 1194 400", "Causal graph and standardized probabilities");
            var graph = combined.Element(svg + "desc")!.Value;
            Assert.Contains("prior [observed] [adjusted]", graph, StringComparison.Ordinal);
            Assert.Contains("prior -> tutoring\nprior -> passed\ntutoring -> passed", graph, StringComparison.Ordinal);
            Assert.Contains("Outcome model check Pass", graph, StringComparison.Ordinal);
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
                var bars = paths.Where(path => (string?)path.Attribute("stroke") == "#007a7d").Select(Segments);
                var intervals = bars.Single(segments => segments.Length == 2); // The four end caps share a separate path.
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

    private static string Field(string[] lines, string label) =>
        lines.Single(line => line.StartsWith(label + " ", StringComparison.Ordinal))[(label.Length + 1)..];

    private static (string Lower, string Upper) Interval(string[] lines)
    {
        var limits = Field(lines, "95% credible interval")[1..^1].Split(", ", StringSplitOptions.None);
        Assert.Equal(2, limits.Length);
        return (limits[0], limits[1]);
    }

    private static double Parse(string text) => double.Parse(text, CultureInfo.InvariantCulture);
}
