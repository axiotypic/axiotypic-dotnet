// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Benchmarking;
using Axiotypic.Benchmarking.Weekly;

namespace Axiotypic.Engineering;

/// <summary>Checks how the weekly benchmark run chooses its baseline and tells a slowdown from a job that broke.</summary>
public sealed class WeeklyBenchmarkTests
{
    [Fact]
    public void TheBaselineComesFromTheNewestCompleteRunOnMain()
    {
        var artifacts = Artifacts(
            ("older", "main", 1, "2027-01-03T05:00:00Z", WeeklyRun.Marker),
            ("newest", "main", 1, "2027-01-10T05:00:00Z", WeeklyRun.Marker),
            ("branch", "topic", 1, "2027-01-11T05:00:00Z", WeeklyRun.Marker),
            ("fork", "main", 2, "2027-01-12T05:00:00Z", WeeklyRun.Marker),
            ("incomplete", "main", 1, "2027-01-17T05:00:00Z", "benchmarks"));

        Assert.Equal("newest", WeeklyRun.LastComplete(artifacts));
        Assert.Null(WeeklyRun.LastComplete(Artifacts()));
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void ARunIsNeededOnlyWhenALibraryChangedSinceTheBaseline()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var root = directory.FullName;
            Git(root, null, "init", "--quiet", "--initial-branch=main");
            var first = Commit(root, "numerics/src/Library/One.cs", 20);
            var second = Commit(root, "numerics/src/Library/Two.cs", 10);
            var third = Commit(root, "docs/page.md", 3);
            var tools = Commit(root, "eng/src/Tool.cs", 2);

            // No run is complete yet.
            var baseline = WeeklyRun.ChooseBaseline(Artifacts(), root);
            Assert.Equal((second, false), (baseline.Commit, baseline.LibraryChanged));
            Assert.Contains("a week old", baseline.Origin, StringComparison.Ordinal);

            Assert.Equal((first, true), Choose(first));
            Assert.Equal((third, false), Choose(third));
            Assert.Equal((second, false), Choose(new string('0', 40)));
            _ = Commit(root, "Directory.Packages.props", 1);
            Assert.Equal((tools, true), Choose(tools));

            (string, bool) Choose(string timed)
            {
                var chosen = WeeklyRun.ChooseBaseline(Artifacts((timed, "main", 1, "2027-01-10T05:00:00Z", WeeklyRun.Marker)), root);
                return (chosen.Commit, chosen.LibraryChanged);
            }
        }
        finally
        {
            // Git makes the files of its objects read-only, and Windows refuses to delete those.
            foreach (var file in directory.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                file.Attributes = FileAttributes.Normal;
            }

            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void TheSummaryTellsASlowdownFromAJobThatBroke()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var suite = directory.CreateSubdirectory("family/benchmarks/Comparison").FullName;
            Write("steady", Table(_ => 1));
            Write("slow", Table(name => name == "one" ? 1.5 : 1));
            Write("odd", Table(name => name == "one" ? throw new InvalidDataException("different answers") : 1.5));
            var whole = Table(_ => 1);
            Write("stopped", whole[..whole.IndexOf(VersionTable.PassedLine, StringComparison.Ordinal)]);
            Write("old", Incomparable());

            using var output = new StringWriter();
            string[] runners = ["steady", "slow", "odd", "old"];
            Assert.True(WeeklyRun.WriteSummary(directory.FullName, runners, ["family/benchmarks/Comparison"], output));
            var text = output.ToString();
            Assert.Contains("| steady | No slowdown |", text, StringComparison.Ordinal);
            Assert.Contains("| slow | **Slower:** one (time) |", text, StringComparison.Ordinal);
            Assert.Contains("| odd | **Slower:** two (time). **Not compared:** one (different answers) |", text, StringComparison.Ordinal);
            Assert.Contains("| old | **Not compared:** any case (no such member) |", text, StringComparison.Ordinal);

            using var broken = new StringWriter();
            Assert.False(WeeklyRun.WriteSummary(directory.FullName, ["stopped", "steady"], ["family/benchmarks/Comparison"], broken));
            Assert.Contains("| stopped | **The job broke.**", broken.ToString(), StringComparison.Ordinal);
            Assert.False(WeeklyRun.WriteSummary(directory.FullName, ["missing"], ["family/benchmarks/Comparison"], TextWriter.Null));

            void Write(string runner, string table) => File.WriteAllText(Path.Combine(suite, $"{runner}.versions.md"), table);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static string Table(Func<string, double> change)
    {
        using var output = new StringWriter();
        _ = VersionTable.Write(("old", "new"), "case", ["Time"], ["one", "two"], ["time"], 6, 1.1,
            (name, _, _) => [new("time", "time", [.. Enumerable.Repeat(change(name), 6)])], output);
        return output.ToString();
    }

    private static string Incomparable()
    {
        using var output = new StringWriter();
        _ = VersionTable.WriteIncomparable("old", "case", "no such member", output);
        return output.ToString();
    }

    private static JsonElement Artifacts(params (string Commit, string Branch, int Repository, string Created, string Name)[] items) =>
        JsonSerializer.SerializeToElement(new
        {
            artifacts = items.Select(i => new
            {
                name = i.Name,
                created_at = i.Created,
                workflow_run = new { head_sha = i.Commit, head_branch = i.Branch, head_repository_id = i.Repository, repository_id = 1 },
            }),
        });

    private static string Commit(string root, string file, int daysAgo)
    {
        var path = Path.Combine(root, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, file);
        Git(root, null, "add", "--all");
        Git(root, DateTimeOffset.UtcNow.AddDays(-daysAgo).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            "-c", "user.name=Test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", file);
        return Machine.Output("git", "-C", root, "rev-parse", "HEAD")!;
    }

    private static void Git(string root, string? date, params string[] arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo("git", ["-C", root, .. arguments]) { UseShellExecute = false };
        if (date is not null)
        {
            info.Environment["GIT_AUTHOR_DATE"] = info.Environment["GIT_COMMITTER_DATE"] = date;
        }

        using var process = System.Diagnostics.Process.Start(info)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
