// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class PriorScalesTests
{
    private const string CSharp = "PriorScales.cs";
    private const string FSharp = "PriorScales.fsx";
    private const string Question = "Question: B-A-at-12, a log odds ratio.";

    // Every file of the example, from one run of its first three steps.
    private static readonly Lazy<Task<Dictionary<string, byte[]>>> s_files = new(MakeFilesAsync);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BothProgramsShowEveryAttemptBesideTheSensitivity()
    {
        var lines = await SampleProgram.OutputAsync(CSharp);
        Assert.Equal(lines, await SampleProgram.OutputAsync(FSharp));
        Assert.Equal("Verified.", lines[^1]);

        // The history says what each attempt follows. The failed one is there, and the two later ones say that nobody planned them.
        var attempts = new SampleTable(SampleTable.Section(lines, "Attempts"), "Attempt").Rows;
        Assert.Equal([
            ("1", "", "prior-1", "First run", "Succeeded"), ("2", "1", "prior-0.5", "Planned", "Succeeded"),
            ("3", "1", "prior-2", "Planned", "Unsuccessful"), ("4", "3", "prior-2-again", "Exploratory", "Succeeded"),
            ("5", "4", "prior-4", "Exploratory", "Succeeded"),
        ], attempts.Select(row => (row["Attempt"], row["Follows"], row["Plan"], row["Kind"], row["Status"])));
        Assert.Contains(lines, line => line.StartsWith("Attempt 4. Reason: The declared plan asked for too many draws by mistake.", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("EstimateUnavailable: Attempt 3: ", StringComparison.Ordinal));
        AssertEstimates(lines);

        var changes = new SampleTable(SampleTable.Section(lines, "Small changes to the first run"), "Part").Rows;
        Assert.Equal([("Prior", "0.99", "1.005"), ("Prior", "1.01", "0.995"), ("Likelihood", "0.99", "1.000"), ("Likelihood", "1.01", "1.000")],
            changes.Select(row => (row["Part"], row["Power"], row["Prior scale"])));
        Assert.All(changes, row => Assert.Equal("passed", row["Weight check"]));

        // A weaker prior lets the estimate grow, as the refit with a wider prior does. Weaker rows do the reverse.
        Assert.True(Number(changes[0], "Estimate") > Number(changes[1], "Estimate"));
        Assert.True(Number(changes[2], "Estimate") < Number(changes[3], "Estimate"));
        var sentence = Assert.Single(lines, line => line.StartsWith("Sensitivity to the prior: ", StringComparison.Ordinal)).Split(' ');
        Assert.InRange(double.Parse(sentence[4].TrimEnd('.'), CultureInfo.InvariantCulture), 0.03, 0.12);
        Assert.InRange(double.Parse(sentence[^1].TrimEnd('.'), CultureInfo.InvariantCulture), 0.03, 0.2);
    }

    [Theory]
    [InlineData(CSharp, FSharp)]
    [InlineData(FSharp, CSharp)]
    public async Task EachStepCanFollowOneInTheOtherLanguage(string first, string second)
    {
        using var folder = new TemporaryFolder();
        await SucceedAsync(first, "declare", folder.Path);
        await SucceedAsync(second, "fit", folder.Path);
        await SucceedAsync(first, "explore", folder.Path);
        var lines = await SucceedAsync(second, "report", folder.Path);
        Assert.Equal("Verified.", lines[^1]);
        Assert.Equal(lines, await SampleProgram.OutputAsync(CSharp));
    }

    [Theory]
    [InlineData("failed", "no record here is that run. It is missing, or someone changed it.")]
    [InlineData("planned", "There is no run of the declared plan prior-0.5.")]
    [InlineData("prior", "Attempt 2 did not use the declared plan prior-0.5.")]
    [InlineData("record", "")]
    [InlineData("twice", "More than one declared plan has the name prior-0.5.")]
    [InlineData("rows", "The rows do not fit the record of the first run.")]
    [InlineData("cut", "Line 7 of rows.csv has 4 values, not 5.")]
    [InlineData("empty", "The frame has no rows.")]
    [InlineData("missing", "rows.csv")]
    public async Task AFolderThatLostOrChangedAFileIsNotVerified(string change, string expected)
    {
        using var folder = new TemporaryFolder();
        foreach (var (name, bytes) in await s_files.Value)
        {
            await File.WriteAllBytesAsync(Path.Combine(folder.Path, name), bytes, Token);
        }

        switch (change)
        {
            case "failed":
                File.Delete(Path.Combine(folder.Path, "prior-2.run"));
                break;
            case "planned":
                // No other attempt follows this one, so only its declared plan shows that it is gone.
                File.Delete(Path.Combine(folder.Path, "prior-0.5.run"));
                break;
            case "prior":
                await ReplaceAsync("prior-0.5.plan.json", "\"priorStandardDeviation\": 0.5", "\"priorStandardDeviation\": 0.25");
                break;
            case "record":
                await ReplaceAsync("prior-1.run", "\"seed\":\"4101\"", "\"seed\":\"4109\"");
                break;
            case "twice":
                // The first file in order still agrees with the run. The copy asks for another prior under the same name.
                File.Copy(Path.Combine(folder.Path, "prior-0.5.plan.json"), Path.Combine(folder.Path, "z.plan.json"));
                await ReplaceAsync("z.plan.json", "\"priorStandardDeviation\": 0.5", "\"priorStandardDeviation\": 0.25");
                break;
            case "cut":
                await ReplaceAsync("rows.csv", "o6,12,B,7,10", "o6,12,B,7");
                break;
            case "empty":
                await File.WriteAllTextAsync(Path.Combine(folder.Path, "rows.csv"), "", Token);
                break;
            case "missing":
                File.Delete(Path.Combine(folder.Path, "rows.csv"));
                break;
            default:
                await ReplaceAsync("rows.csv", "o6,12,B,7,10", "o6,12,B,8,10");
                break;
        }

        AssertNotVerified(await ReportAsync(folder.Path, exitCode: 1), expected);

        Task ReplaceAsync(string name, string before, string after) => ReplaceInAsync(Path.Combine(folder.Path, name), before, after);
    }

    [Fact]
    public async Task AFirstRunThatFailedStaysInTheReport()
    {
        using var folder = new TemporaryFolder();
        await SucceedAsync(CSharp, "declare", folder.Path);
        await ReplaceInAsync(Path.Combine(folder.Path, "prior-1.plan.json"), "\"draws\": 2000,", "\"draws\": 200000000,");
        await SucceedAsync(CSharp, "fit", folder.Path);
        var lines = await ReportAsync(folder.Path, exitCode: 1);
        AssertNotVerified(lines, "The first run gave no estimate, so it has no sensitivity.");
        Assert.Contains(lines, line => line.StartsWith("EstimateUnavailable: Attempt 1: ", StringComparison.Ordinal) &&
            line.EndsWith("The plan asks for more draws than an array can hold.", StringComparison.Ordinal));
        Assert.Equal(["Unsuccessful", "Succeeded", "Unsuccessful"], new SampleTable(SampleTable.Section(lines, "Attempts"), "Attempt").Rows.Select(row => row["Status"]));
    }

    [Fact]
    public async Task TheScalesAndLevelsComeFromThePlans()
    {
        using var folder = new TemporaryFolder();
        await SucceedAsync(CSharp, "declare", folder.Path);
        var plan = Path.Combine(folder.Path, "prior-1.plan.json");
        await ReplaceInAsync(plan, "\"priorStandardDeviation\": 1,", "\"priorStandardDeviation\": 1.5,");
        await ReplaceInAsync(plan, "\"level\": 0.95,", "\"level\": 0.9,");
        await SucceedAsync(CSharp, "fit", folder.Path);
        var lines = await ReportAsync(folder.Path, exitCode: 0);
        Assert.Equal("Verified.", lines[^1]);
        var estimates = new SampleTable(SampleTable.Section(lines, "Estimates"), "Attempt").Rows;
        Assert.Equal([("1.5", "0.9"), ("0.5", "0.95"), ("2", "")], estimates.Select(row => (row["Prior scale"], row["Level"])));

        // The prior scale is 1.5 divided by the square root of 0.99 and of 1.01.
        var changes = new SampleTable(SampleTable.Section(lines, "Small changes to the first run"), "Part").Rows;
        Assert.Equal(["1.508", "1.493", "1.500", "1.500"], changes.Select(row => row["Prior scale"]));
    }

    /// <summary>Makes the report in both languages, which must agree.</summary>
    private static async Task<string[]> ReportAsync(string folder, int exitCode)
    {
        var results = await Task.WhenAll(new[] { CSharp, FSharp }
            .Select(program => SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, "report", folder)));
        Assert.Equal(results[0].StandardOutput, results[1].StandardOutput);
        Assert.All(results, result => Assert.Equal(exitCode, result.ExitCode));
        return results[0].StandardOutput.Split('\n');
    }

    private static void AssertNotVerified(string[] lines, string expected)
    {
        var problems = SampleTable.Section(lines, "Result");
        Assert.Equal("Not verified.", problems[^1]);
        Assert.Contains(expected, Assert.Single(problems[..^1], line => line.Length > 0), StringComparison.Ordinal);
    }

    private static async Task ReplaceInAsync(string path, string before, string after)
    {
        // A record can end with bytes that are not text. One character for each byte keeps them.
        var text = await File.ReadAllTextAsync(path, Encoding.Latin1, Token);
        Assert.Contains(before, text, StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, text.Replace(before, after, StringComparison.Ordinal), Encoding.Latin1, Token);
    }

    // prior_scales.py adds up each posterior on a grid. See ReferenceValues/README.md of the Bayesian tests.
    private static void AssertEstimates(string[] lines)
    {
        Assert.Contains(Question, lines);
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "prior_scales.json"));
        using var reference = JsonDocument.Parse(file);
        var exact = reference.RootElement.GetProperty("posteriors").EnumerateArray().ToDictionary(item => item.GetProperty("standardDeviation").GetDouble());
        var rows = new SampleTable(SampleTable.Section(lines, "Estimates"), "Attempt").Rows;
        Assert.Equal(["1", "0.5", "2", "2", "4"], rows.Select(row => row["Prior scale"]));
        Assert.Equal(["passed", "passed", "no draws", "passed", "passed"], rows.Select(row => row["Sampling check"]));
        Assert.Equal(("", "", "", ""), (rows[2]["Estimate"], rows[2]["Lower"], rows[2]["Upper"], rows[2]["Simulation error"]));
        Assert.Equal(["0.95", "0.95", "", "0.95", "0.95"], rows.Select(row => row["Level"]));
        foreach (var row in rows.Where((_, i) => i != 2))
        {
            // Five simulation errors of the estimate. Those of the limits are up to about 0.04.
            var target = exact[Number(row, "Prior scale")];
            Assert.InRange(Number(row, "Simulation error"), 0.004, 0.02);
            Assert.Equal(target.GetProperty("mean").GetDouble(), Number(row, "Estimate"), (5 * Number(row, "Simulation error")) + 0.001);
            Assert.Equal(target.GetProperty("lower").GetDouble(), Number(row, "Lower"), 0.2);
            Assert.Equal(target.GetProperty("upper").GetDouble(), Number(row, "Upper"), 0.2);
        }
    }

    private static double Number(IReadOnlyDictionary<string, string> row, string column) =>
        double.Parse(row[column], CultureInfo.InvariantCulture);

    private static async Task<string[]> SucceedAsync(string program, params string[] arguments)
    {
        var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, arguments);
        result.EnsureSuccess();
        return result.StandardOutput.Split('\n');
    }

    private static async Task<Dictionary<string, byte[]>> MakeFilesAsync()
    {
        using var folder = new TemporaryFolder();
        foreach (var step in new[] { "declare", "fit", "explore" })
        {
            await SucceedAsync(CSharp, step, folder.Path);
        }

        return Directory.GetFiles(folder.Path).ToDictionary(path => Path.GetFileName(path), File.ReadAllBytes);
    }

    private sealed class TemporaryFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("axiotypic-prior-scales-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
