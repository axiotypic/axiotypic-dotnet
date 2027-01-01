// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Benchmarking;
using Axiotypic.Benchmarking.Weekly;
using Axiotypic.Processes.Tests;

namespace Axiotypic.Engineering;

/// <summary>Checks how the weekly benchmark run chooses its baseline and tells a slowdown from a job that broke.</summary>
public sealed class WeeklyBenchmarkTests
{
    [Fact]
    public void TheBaselineComesFromTheLastCompleteRunOnMainBeforeThisOne()
    {
        // GitHub lists the newest upload first. The first run was repeated after the second one, so its marker is newer.
        var artifacts = Artifacts(
            ("incomplete", "main", 1, 50, "benchmarks"),
            ("fork", "main", 2, 40, WeeklyRun.Marker),
            ("branch", "topic", 1, 30, WeeklyRun.Marker),
            ("first", "main", 1, 10, WeeklyRun.Marker),
            ("second", "main", 1, 20, WeeklyRun.Marker));

        Assert.Equal("second", WeeklyRun.LastComplete(artifacts, 60));
        // A run that starts again does not compare with itself or with a later run.
        Assert.Equal("first", WeeklyRun.LastComplete(artifacts, 20));
        Assert.Null(WeeklyRun.LastComplete(artifacts, 10));
        Assert.Null(WeeklyRun.LastComplete(Artifacts(), 60));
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
            var baseline = WeeklyRun.ChooseBaseline(Artifacts(), Runs(), 60, root);
            Assert.Equal((second, false), (baseline.Commit, baseline.LibraryChanged));
            Assert.Contains("a week old", baseline.Origin, StringComparison.Ordinal);

            Assert.Equal((first, true), Choose(first));
            Assert.Equal((third, false), Choose(third));
            Assert.Equal((second, false), Choose(new string('0', 40)));
            _ = Commit(root, "Directory.Packages.props", 1);
            Assert.Equal((tools, true), Choose(tools));

            (string, bool) Choose(string timed)
            {
                var chosen = WeeklyRun.ChooseBaseline(Artifacts((timed, "main", 1, 10, WeeklyRun.Marker)), Runs(), 60, root);
                return (chosen.Commit, chosen.LibraryChanged);
            }
        }
        finally
        {
            DeleteRepository(directory);
        }
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void TheFirstBaselineStaysUntilARunIsComplete()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var root = directory.FullName;
            Git(root, null, "init", "--quiet", "--initial-branch=main");
            var before = Commit(root, "numerics/src/Library/One.cs", 19);
            var timed = Commit(root, "numerics/src/Library/Two.cs", 12);
            // The first run started a week ago and broke. The change is now a week old itself.
            var runs = Runs((20, timed, 0), (10, timed, 7));

            var baseline = WeeklyRun.ChooseBaseline(Artifacts(), runs, 20, root);

            Assert.Equal((before, true), (baseline.Commit, baseline.LibraryChanged));
            // Without the list of runs, the change would count as compared.
            var moved = WeeklyRun.ChooseBaseline(Artifacts(), Runs(), 20, root);
            Assert.Equal((timed, false), (moved.Commit, moved.LibraryChanged));
        }
        finally
        {
            DeleteRepository(directory);
        }
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void AProcessThatEndsEarlyBreaksTheJob()
    {
        using var output = new StringWriter();

        var error = Assert.Throws<WorkerEndedException>(() => VersionTable.Write(("old", "new"), "case", ["Time"], ["one", "two"],
            ["time"], 6, 1.1, (_, _, _) =>
            {
                using var worker = new WorkerProcess("new", new(TestProgram.FullPath, ["exit:7"]));
                _ = worker.Send(new { command = "time" });
                return null;
            }, output));

        Assert.Contains("the new process ended", error.Message, StringComparison.Ordinal);
        Assert.False(WeeklyRun.Read(output.ToString()).Finished);
        Assert.True(WeeklyRun.Read(Table(_ => throw new InvalidDataException("different answers"))).Finished);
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

    private static JsonElement Artifacts(params (string Commit, string Branch, int Repository, long Run, string Name)[] items) =>
        JsonSerializer.SerializeToElement(new
        {
            artifacts = items.Select(i => new
            {
                name = i.Name,
                workflow_run = new { id = i.Run, head_sha = i.Commit, head_branch = i.Branch, head_repository_id = i.Repository, repository_id = 1 },
            }),
        });

    private static JsonElement Runs(params (long Run, string Commit, int DaysAgo)[] items) =>
        JsonSerializer.SerializeToElement(new
        {
            workflow_runs = items.Select(i => new { id = i.Run, head_sha = i.Commit, created_at = DateTimeOffset.UtcNow.AddDays(-i.DaysAgo) }),
        });

    internal static void DeleteRepository(DirectoryInfo directory)
    {
        // Git makes the files of its objects read-only, and Windows refuses to delete those.
        foreach (var file in directory.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.Attributes = FileAttributes.Normal;
        }

        directory.Delete(recursive: true);
    }

    internal static string Commit(string root, string file, int daysAgo)
    {
        var path = Path.Combine(root, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, file);
        Git(root, null, "add", "--all");
        Git(root, DateTimeOffset.UtcNow.AddDays(-daysAgo).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            "-c", "user.name=Test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", file);
        return Machine.Output("git", "-C", root, "rev-parse", "HEAD")!;
    }

    internal static void Git(string root, string? date, params string[] arguments)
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
