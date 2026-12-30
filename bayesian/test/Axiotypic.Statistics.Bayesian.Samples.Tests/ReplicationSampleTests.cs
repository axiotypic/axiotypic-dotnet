// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class ReplicationSampleTests
{
    private const string CSharp = "Replication.cs";
    private const string FSharp = "Replication.fsx";
    private const string Filled = "The rows fill the grid of the study. None is left out.";

    private static readonly string[] s_firstStudy = ["study.plan.json", "original.csv", "original.run", "original.posterior"];

    private static string Supplied => Path.Combine(SampleProgram.DirectoryFor("Replication"), "bundle");

    [Fact]
    public async Task BothProgramsVerifyTheSuppliedStudies()
    {
        var lines = await SampleProgram.OutputAsync(CSharp);
        Assert.Equal(lines, await SampleProgram.OutputAsync(FSharp));
        Assert.Equal("Verified.", lines[^1]);
        AssertEstimates(lines);

        // The rest of the report, which the other tests change one part at a time.
        Assert.Contains("9 rows, seed 4101, Succeeded", lines);
        Assert.Contains("9 rows, seed 9203, Succeeded", lines);
        Assert.Contains("Rows: original.csv. Draws: original.posterior.", lines);
        Assert.Contains("Rows: replication.csv. Draws: replication.posterior.", lines);
        Assert.Equal(2, lines.Count(line => line == Filled));
        Assert.Equal(2, lines.Count(line => line == "nuts sampling check: passed"));
        Assert.Contains("Differences between the plans: 0", lines);
        Assert.Contains("Why the studies are independent: Synthetic studies with separate trials in each cell", lines);
    }

    [Theory]
    [InlineData(CSharp, FSharp)]
    [InlineData(FSharp, CSharp)]
    public Task OneLanguageReplicatesAndVerifiesAStudyOfTheOther(string first, string second) => InFolderAsync(async folder =>
    {
        await SucceedAsync(first, "original", folder);
        Assert.Equal(ReadPlan(Supplied), ReadPlan(folder));

        // The replication must not need the first posterior, so take it away while the second study is fitted.
        var draws = Path.Combine(folder, "original.posterior");
        File.Move(draws, draws + ".away");
        Assert.Equal(["replication: Succeeded"], await SucceedAsync(second, "replicate", folder));
        File.Move(draws + ".away", draws);

        var lines = await SucceedAsync(second, "verify", folder);
        Assert.Equal(lines, await SucceedAsync(first, "verify", folder));
        Assert.Equal("Verified.", lines[^1]);
        AssertEstimates(lines);

        // On one computer the two languages get the same numbers to the last bit.
        Assert.Equal(2, lines.Count(line => line == "wald: Succeeded, repeated exactly"));
        Assert.Equal(2, lines.Count(line => line == "nuts: Succeeded, repeated exactly"));
    });

    [Theory]
    [InlineData(CSharp, FSharp)]
    [InlineData(FSharp, CSharp)]
    public Task AReusedSeedBlocksOnlyTheSampler(string first, string second) => InFolderAsync(async folder =>
    {
        foreach (var name in s_firstStudy)
        {
            File.Copy(Path.Combine(Supplied, name), Path.Combine(folder, name));
        }

        // A file from an earlier run. It is not a posterior, so a program that opens it fails.
        var stale = Path.Combine(folder, "replication.posterior");
        await File.WriteAllTextAsync(stale, "stale", TestContext.Current.CancellationToken);

        var run = await SucceedAsync(first, "replicate", folder, "4101");
        Assert.Equal("replication: Partial", run[0]);
        Assert.StartsWith("nuts: Blocked. StreamOverlap: ", run[1], StringComparison.Ordinal);
        Assert.Equal("stale", await File.ReadAllTextAsync(stale, TestContext.Current.CancellationToken));

        var lines = await SucceedAsync(second, "verify", folder);
        Assert.Equal(lines, await SucceedAsync(first, "verify", folder));
        Assert.Contains("nuts: Blocked, repeated", lines);
        Assert.Contains("Rows: replication.csv. Draws: none.", lines);
        Assert.Equal(["1.239", "1.136", "-0.103"], Rows(lines, "wald").Select(row => row[2]));
        Assert.Equal("original", Assert.Single(Rows(lines, "nuts"))[0]);
        Assert.Contains(lines, line => line.StartsWith("nuts, StreamOverlap: ", StringComparison.Ordinal));
        Assert.Equal("Verified.", lines[^1]);
    });

    [Theory]
    [InlineData(CSharp, "rows")]
    [InlineData(FSharp, "rows")]
    [InlineData(CSharp, "draws")]
    [InlineData(FSharp, "draws")]
    [InlineData(CSharp, "missing")]
    [InlineData(FSharp, "missing")]
    [InlineData(CSharp, "record")]
    [InlineData(FSharp, "record")]
    public Task FilesThatDoNotBelongTogetherAreNotVerified(string program, string change) => InFolderAsync(async folder =>
    {
        foreach (var file in Directory.GetFiles(Supplied))
        {
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        }

        var token = TestContext.Current.CancellationToken;
        var draws = Path.Combine(folder, "replication.posterior");
        string expected;
        switch (change)
        {
            case "rows":
                // One more success still fits the grid and the number of trials.
                var rows = Path.Combine(folder, "replication.csv");
                var text = await File.ReadAllTextAsync(rows, token);
                Assert.Contains("r5,12,B,14,20", text, StringComparison.Ordinal);
                await File.WriteAllTextAsync(rows, text.Replace("r5,12,B,14,20", "r5,12,B,15,20", StringComparison.Ordinal), token);
                expected = "The rows of the replication do not fit its record.";
                break;
            case "draws":
                File.Copy(Path.Combine(folder, "original.posterior"), draws, overwrite: true);
                expected = "The files do not support a change for nuts.";
                break;
            case "missing":
                File.Delete(draws);
                expected = "The files do not support a change for nuts.";
                break;
            default:
                // The first study is no replication of itself.
                File.Copy(Path.Combine(folder, "original.run"), Path.Combine(folder, "replication.run"), overwrite: true);
                expected = "The files do not support a change for wald.";
                break;
        }

        var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, "verify", folder);
        Assert.Equal(1, result.ExitCode);
        var lines = result.StandardOutput.Split('\n');
        Assert.Contains(expected, lines);
        Assert.Equal(change == "missing", lines.Contains("Rows: replication.csv. Draws: missing."));
        Assert.Equal(change is "rows" or "record" ? 1 : 2, lines.Count(line => line == Filled));
        Assert.Equal("Not verified.", lines[^1]);
    });

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public Task APlanWithoutAGridDoesNotSayThatTheRowsFillOne(string program) => InFolderAsync(async folder =>
    {
        // Each study has lost its last row. Only a grid can show that.
        SaveStudiesWithoutAGrid(folder);
        var lines = await SucceedAsync(program, "verify", folder);
        Assert.Contains("8 rows, seed 4101, Succeeded", lines);
        Assert.Contains("8 rows, seed 9203, Succeeded", lines);
        Assert.Equal(2, lines.Count(line => line == "The plan has no grid, so nothing checks for a missing row."));
        Assert.DoesNotContain(Filled, lines);
        Assert.Contains(lines, line => line.StartsWith("wald, ReuseNotChecked: ", StringComparison.Ordinal));
        Assert.Equal("Verified.", lines[^1]);
    });

    private static void SaveStudiesWithoutAGrid(string folder)
    {
        AnalysisPlan supplied;
        using (var file = File.OpenRead(Path.Combine(Supplied, "study.plan.json")))
        {
            supplied = AnalysisPlan.Load(file);
        }

        var plan = supplied.Methods.Aggregate(AnalysisPlan.Create(supplied.Id, supplied.Formula).WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell")).WithEstimand(supplied.Estimands[0]), (plan, method) => plan.WithMethod(method));
        using (var file = File.Create(Path.Combine(folder, "study.plan.json")))
        {
            plan.Save(file);
        }

        var original = Fit("original", RunRequest.Original(4101));
        _ = Fit("replication", RunRequest.Replicate(original, 9203, "Synthetic studies"));

        RunRecord Fit(string study, RunRequest request)
        {
            var lines = File.ReadAllLines(Path.Combine(Supplied, study + ".csv"))[..^1];
            File.WriteAllLines(Path.Combine(folder, study + ".csv"), lines);
            var rows = lines[1..].Select(line => line.Split(',')).ToArray();
            DataFrame frame =
            [
                Series.Create(rows.Select(row => row[0]).ToArray(), name: "cell"),
                Series.Create(rows.Select(row => double.Parse(row[1], CultureInfo.InvariantCulture)).ToArray(), name: "age"),
                Series.Create(rows.Select(row => row[2]).ToArray(), name: "group"),
                Series.Create(rows.Select(row => int.Parse(row[3], CultureInfo.InvariantCulture)).ToArray(), name: "successes"),
                Series.Create(rows.Select(row => int.Parse(row[4], CultureInfo.InvariantCulture)).ToArray(), name: "trials"),
            ];
            var bound = plan.Bind(StudyData.FromFrame(study, "v1", frame).WithUnit("age", "year"), request);
            var token = TestContext.Current.CancellationToken;
            var run = bound.StartRun();
            run.Record(WaldLogit.Run(bound, "wald", token).Outcome);
            var sampled = BayesianLogit.Run(bound, "nuts", cancellationToken: token);
            run.Record(sampled.Outcome);
            var record = run.Finish();
            using var file = File.Create(Path.Combine(folder, study + ".run"));
            record.Save(file);
            using var draws = File.Create(Path.Combine(folder, study + ".posterior"));
            sampled.Posterior!.Keep("estimands").Save(draws);
            return record;
        }
    }

    // R gives the Wald numbers and a grid calculation the others. See ReferenceValues/README.md of the Bayesian tests.
    private static void AssertEstimates(string[] lines)
    {
        Assert.Equal([
            ["original", "wald", "1.239", "-0.452", "2.930"],
            ["replication", "wald", "1.136", "0.345", "1.927"],
            ["change", "wald", "-0.103", "-1.970", "1.764"]
        ], Rows(lines, "wald"));

        // Five simulation errors of each number. The original limits have the largest, of about 0.035.
        double[][] exact = [[0.917, -0.604, 2.488], [1.019, 0.279, 1.789], [0.102, -1.635, 1.804]];
        var sampled = Rows(lines, "nuts");
        Assert.Equal(["original", "replication", "change"], sampled.Select(row => row[0]));
        foreach (var (row, target) in sampled.Zip(exact))
        {
            for (var i = 0; i < target.Length; i++)
            {
                Assert.Equal(target[i], double.Parse(row[i + 2], CultureInfo.InvariantCulture), i == 0 ? 0.065 : 0.18);
            }
        }
    }

    private static string[][] Rows(string[] lines, string method) =>
        [.. lines.Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(row => row.Length >= 5 && row[1] == method && row[0] is "original" or "replication" or "change")];

    private static string ReadPlan(string folder) =>
        File.ReadAllText(Path.Combine(folder, "study.plan.json")).ReplaceLineEndings("\n");

    private static async Task<string[]> SucceedAsync(string program, params string[] arguments)
    {
        var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, arguments);
        result.EnsureSuccess();
        return result.StandardOutput.Split('\n');
    }

    private static async Task InFolderAsync(Func<string, Task> test)
    {
        var folder = Directory.CreateTempSubdirectory("axiotypic-replication-");
        try
        {
            await test(folder.FullName);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
