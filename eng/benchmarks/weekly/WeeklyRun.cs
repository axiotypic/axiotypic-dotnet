// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Benchmarking.Weekly;

/// <summary>The commit that a run compares with.</summary>
/// <param name="Commit">The full hash.</param>
/// <param name="Origin">Why this commit, for the report.</param>
/// <param name="LibraryChanged">Whether a library, or what every library builds with, has changed since.</param>
internal sealed record Baseline(string Commit, string Origin, bool LibraryChanged);

/// <summary>What one job found, and the cases or models that it names.</summary>
internal sealed record Outcome(string? Slower, string? Incomparable, bool Finished);

/// <summary>The parts of the weekly check that need more than one job or run.</summary>
internal static class WeeklyRun
{
    /// <summary>
    /// The name of the artifact that a scheduled run leaves when every job finished its table. A run in which a job broke
    /// leaves none, so the next run compares with the same commit again, and no change falls between two runs.
    /// </summary>
    internal const string Marker = "benchmarks-weekly-complete";

    // The libraries, and the files at the root that set their packages and compiler options.
    private static readonly string[] s_sources = [":(top,glob)*/src/**", ":(top,exclude)eng", ":(top,glob)Directory.*"];

    /// <summary>
    /// Chooses the commit of the last complete weekly run. Before the first one, it is the last commit that is a week old.
    /// </summary>
    /// <param name="artifacts">The answer of GitHub, which lists the markers.</param>
    /// <param name="directory">A directory in the repository, with the whole history of the branch.</param>
    internal static Baseline ChooseBaseline(JsonElement artifacts, string directory)
    {
        var commit = LastComplete(artifacts);
        var origin = "the commit that the last complete weekly run timed";
        // After a change of history, the commit of an earlier run can be gone.
        if (commit is null || Git("merge-base", "--is-ancestor", commit, "HEAD") is null)
        {
            commit = Git("rev-list", "-1", "--before=7 days ago", "HEAD") is { Length: > 0 } old ? old
                : throw new InvalidOperationException("The history has no commit that is a week old. Fetch all of it.");
            origin = "the last commit that is a week old, because no earlier weekly run is complete";
        }

        return new(commit, origin, Git(["diff", "--quiet", commit, "HEAD", "--", .. s_sources]) is null);

        string? Git(params string[] arguments) => Machine.Output("git", ["-C", directory, .. arguments]);
    }

    /// <summary>The commit of the newest marker from the main branch of the repository itself, or null.</summary>
    internal static string? LastComplete(JsonElement artifacts) =>
        (from artifact in artifacts.GetProperty("artifacts").EnumerateArray()
         let run = artifact.GetProperty("workflow_run")
         where artifact.GetProperty("name").GetString() == Marker && run.ValueKind == JsonValueKind.Object
             && run.GetProperty("head_branch").GetString() == "main"
             // A fork can call its branch main too.
             && run.GetProperty("head_repository_id").GetInt64() == run.GetProperty("repository_id").GetInt64()
         orderby artifact.GetProperty("created_at").GetDateTimeOffset() descending
         select run.GetProperty("head_sha").GetString()).FirstOrDefault();

    /// <summary>Reads what a job found from its table. A job that broke left no table, or one without its last lines.</summary>
    internal static Outcome Read(string? table)
    {
        var lines = table?.Split('\n').Select(line => line.Trim()).ToArray() ?? [];
        var (slower, incomparable) = (After(VersionTable.SlowerLine), After(VersionTable.IncomparableLine));
        return new(slower, incomparable, slower is not null || incomparable is not null || After(VersionTable.PassedLine) is not null);

        string? After(string start) => lines.FirstOrDefault(line => line.StartsWith(start, StringComparison.Ordinal))?[start.Length..].TrimEnd('.');
    }

    /// <summary>Writes one row for each job. Returns whether every job finished.</summary>
    internal static bool WriteSummary(string directory, string[] runners, string[] suites, TextWriter output)
    {
        var finished = true;
        ReportTables.Head("What each job found", ["Suite", "Runner", "Result"], 3, output);
        foreach (var suite in suites)
        {
            foreach (var runner in runners)
            {
                var path = Path.Combine(directory, suite, $"{runner}.versions.md");
                var outcome = Read(File.Exists(path) ? File.ReadAllText(path) : null);
                finished &= outcome.Finished;
                output.WriteLine($"| {suite} | {runner} | {Describe(outcome)} |");
            }
        }

        output.WriteLine();
        return finished;
    }

    private static string Describe(Outcome outcome)
    {
        if (!outcome.Finished)
        {
            return "**The job broke.** It says nothing about the speed. See its log.";
        }

        string[] parts =
        [
            .. outcome.Slower is { } slower ? [$"**Slower:** {slower}"] : Array.Empty<string>(),
            .. outcome.Incomparable is { } incomparable ? [$"**Not compared:** {incomparable}"] : Array.Empty<string>(),
        ];
        return parts is [] ? "No slowdown" : string.Join(". ", parts);
    }
}
