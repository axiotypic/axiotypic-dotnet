// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Processes.Tests;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class PublicReportsTests
{
    private const string CSharp = "PublicReports.cs";
    private const string FSharp = "PublicReports.fsx";

    private static readonly string[] s_reports = ["original.report.json", "replication.report.json"];

    private static string Bundle => Path.Combine(SampleProgram.DirectoryFor("Replication"), "bundle");

    private static string Restricted => Path.Combine(SampleProgram.DirectoryFor("PublicReports"), "restricted");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BothProgramsCheckTheSuppliedReports()
    {
        // The programs check the open reports and then the restricted ones.
        string[] folder = ["original: the report agrees with the record", "replication: the report agrees with the record", "Checked."];
        string[] expected = [.. folder, .. folder];
        Assert.Equal(expected, await SampleProgram.OutputAsync(CSharp));
        Assert.Equal(expected, await SampleProgram.OutputAsync(FSharp));
    }

    [Theory]
    [InlineData(CSharp, FSharp, "restricted")]
    [InlineData(FSharp, CSharp, "restricted")]
    [InlineData(CSharp, FSharp, "open")]
    [InlineData(FSharp, CSharp, "open")]
    public async Task AReaderSeesThePreviewOfTheAuthors(string authors, string reader, string access)
    {
        using var parent = new TestDirectory();
        var target = Path.Combine(parent.FullName, "public");
        var preview = await SucceedAsync(authors, "preview", Bundle, access);
        Assert.False(Directory.Exists(target));

        await SucceedAsync(authors, "export", Bundle, target, access);
        Assert.Equal(s_reports, Directory.GetFiles(target).Select(Path.GetFileName).Order());
        foreach (var name in s_reports)
        {
            Assert.Equal(await ReadTextAsync(access == "open" ? Bundle : Restricted, name), await ReadTextAsync(target, name));
        }

        Assert.Equal(preview, await SucceedAsync(reader, "read", target));
        Assert.Equal("Checked.", (await SucceedAsync(reader, "check", Bundle, target))[^1]);
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task ARestrictedReportOfABlockedMethodHasNothingPrivate(string program)
    {
        // With the seed of the original, the sampler of the replication is blocked. The draws of the original are changed, and those
        // of the replication are left from another run.
        using var directory = new TestDirectory();
        foreach (var name in new[] { "study.plan.json", "original.csv", "original.run" })
        {
            File.Copy(Path.Combine(Bundle, name), Path.Combine(directory.FullName, name));
        }

        await SucceedAsync("Replication.cs", "replicate", directory.FullName, "4101");
        foreach (var study in new[] { "original", "replication" })
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, study + ".posterior"), "changed draws", Token);
        }

        var target = Path.Combine(directory.FullName, "public");
        await SucceedAsync(program, "export", directory.FullName, target, "restricted");
        Assert.Equal(s_reports, Directory.GetFiles(target).Select(Path.GetFileName).Order());

        var published = await ReadTextAsync(target, s_reports[0]) + await ReadTextAsync(target, s_reports[1]);
        var secrets = Secrets(Load(directory.FullName, "original")).Concat(Secrets(Load(directory.FullName, "replication"))).ToArray();
        Assert.Contains(secrets, secret => secret.StartsWith("StreamOverlap: ", StringComparison.Ordinal));
        Assert.All(secrets.Append("changed draws").Append("orderedDrawsSha256").Append("trialsPerCell"),
            secret => Assert.DoesNotContain(secret, published, StringComparison.OrdinalIgnoreCase));

        // The reader still learns that the method was blocked, and that the report does not say why.
        var lines = await SucceedAsync(program, "read", target);
        Assert.Contains(lines, line => line.StartsWith("nuts    B-A-at-12  Blocked", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("Reason", StringComparison.Ordinal) && line.Contains("was blocked", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task AChangedReportDoesNotPassTheCheck(string program)
    {
        using var directory = new TestDirectory();
        await CopyChangedAsync(s_reports[0], "\"estimate\": 1.24,", "\"estimate\": 1.42,");
        await CopyChangedAsync(s_reports[1], "\"estimate\": 1.14,", "\"estimate\": 1.1357,");

        var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, "check", Bundle, directory.FullName);
        Assert.Equal(1, result.ExitCode);
        var lines = result.StandardOutput.Split('\n');
        Assert.Equal([
            "original: the report differs from the record", "  report: \"estimate\": 1.42,", "  record: \"estimate\": 1.24,"
        ], lines[..3]);

        // The report says that it has three digits, so the reader refuses a number with five.
        Assert.StartsWith("replication: the report cannot be checked. ", lines[3], StringComparison.Ordinal);
        Assert.Equal("Not checked.", lines[^1]);

        async Task CopyChangedAsync(string name, string old, string changed)
        {
            var text = await ReadTextAsync(Restricted, name);
            Assert.Equal(2, text.Split(old).Length);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, name), text.Replace(old, changed, StringComparison.Ordinal), Token);
        }
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task AnExportDoesNotReplaceAFile(string program)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.FullName, s_reports[0]);
        await File.WriteAllTextAsync(path, "an earlier report", Token);

        var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, "export", Bundle, directory.FullName, "open");
        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal("an earlier report", await File.ReadAllTextAsync(path, Token));
        Assert.Single(Directory.GetFiles(directory.FullName));
    }

    // What the record has and a restricted report leaves out. The exact numbers have more digits than the report.
    private static IEnumerable<string> Secrets(RunRecord record)
    {
        yield return record.RowFingerprint.Split(':')[^1];
        yield return record.ObservedCellFingerprint!.Split(':')[^1];
        if (record.Request.Parent is { } parent)
        {
            yield return parent.Evidence;
        }

        foreach (var outcome in record.Outcomes)
        {
            if (outcome.Reason is { } reason)
            {
                yield return reason;
            }

            if (outcome.Details.TryGetText("orderedDrawsSha256", out var draws))
            {
                yield return draws!;
            }

            foreach (var effect in outcome.Effects)
            {
                yield return effect.Estimate.ToString("R", CultureInfo.InvariantCulture);
            }
        }
    }

    private static RunRecord Load(string folder, string study)
    {
        using var file = File.OpenRead(Path.Combine(folder, study + ".run"));
        return RunRecord.Load(file);
    }

    private static async Task<string> ReadTextAsync(string folder, string name) =>
        (await File.ReadAllTextAsync(Path.Combine(folder, name), Token)).ReplaceLineEndings("\n");

    private static async Task<string[]> SucceedAsync(string program, params string[] arguments)
    {
        var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, arguments);
        result.EnsureSuccess();
        return result.StandardOutput.Split('\n');
    }
}
