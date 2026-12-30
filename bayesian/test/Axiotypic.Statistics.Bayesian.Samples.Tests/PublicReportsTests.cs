// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Processes;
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
        string[] expected = [
            "original, open: the report agrees with the record", "replication, open: the report agrees with the record",
            "original, restricted: the report agrees with the record", "replication, restricted: the report agrees with the record", "Checked."
        ];
        Assert.Equal(expected, await SampleProgram.OutputAsync(CSharp));
        Assert.Equal(expected, await SampleProgram.OutputAsync(FSharp));
    }

    [Theory]
    [InlineData(CSharp, "open")]
    [InlineData(CSharp, "restricted")]
    [InlineData(FSharp, "open")]
    [InlineData(FSharp, "restricted")]
    public async Task ASuppliedReportWithTheOtherAccessDoesNotPassTheCheck(string program, string changed)
    {
        // The report itself agrees with the record. Only the folder says which access it should have.
        using var copy = new TestDirectory();
        var reports = CopyFiles(SampleProgram.DirectoryFor("PublicReports"), Path.Combine(copy.FullName, "PublicReports"));
        var restricted = CopyFiles(Restricted, Path.Combine(reports, "restricted"));
        var bundle = CopyFiles(Bundle, Path.Combine(copy.FullName, "Replication", "bundle"));
        var (from, to) = changed == "open" ? (Restricted, bundle) : (Bundle, restricted);
        File.Copy(Path.Combine(from, s_reports[0]), Path.Combine(to, s_reports[0]), overwrite: true);

        var result = await RunCopyAsync(program, reports);
        Assert.Equal(1, result.ExitCode);
        var lines = result.StandardOutput.Split('\n');
        Assert.Equal(5, lines.Length);
        Assert.StartsWith($"original, {changed}: the report differs at line ", Assert.Single(lines, line => line.Contains("differs", StringComparison.Ordinal)),
            StringComparison.Ordinal);
        Assert.Equal(3, lines.Count(line => line.EndsWith("the report agrees with the record", StringComparison.Ordinal)));
        Assert.Equal("Not checked.", lines[^1]);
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
        Assert.Equal("Checked.", (await SucceedAsync(reader, "check", Bundle, target, access))[^1]);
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

    // The second pair of changes asks for all the digits and for the evidence. The report must not decide what the check prints.
    [Theory]
    [InlineData(CSharp, "\"estimate\": 1.24,", "\"estimate\": 1.42,", "\"estimate\": 1.14,", "\"estimate\": 1.1357,")]
    [InlineData(FSharp, "\"estimate\": 1.24,", "\"estimate\": 1.42,", "\"estimate\": 1.14,", "\"estimate\": 1.1357,")]
    [InlineData(CSharp, "\"significantDigits\": 3,", "\"significantDigits\": 17,", "\"seed\": \"4101\",", "\"seed\": \"4101\",\n    \"evidence\": \"any\",")]
    [InlineData(FSharp, "\"significantDigits\": 3,", "\"significantDigits\": 17,", "\"seed\": \"4101\",", "\"seed\": \"4101\",\n    \"evidence\": \"any\",")]
    public async Task AFailedCheckGivesOnlyThePlace(string program, string original, string changedOriginal, string replication, string changedReplication)
    {
        using var directory = new TestDirectory();
        var first = await CopyChangedAsync(s_reports[0], original, changedOriginal);
        var second = await CopyChangedAsync(s_reports[1], replication, changedReplication);

        var result = await CheckAsync(program, directory.FullName);
        Assert.Equal([
            $"original, restricted: the report differs at line {first}", $"replication, restricted: the report differs at line {second}", "Not checked."
        ], result.StandardOutput.Split('\n'));

        async Task<int> CopyChangedAsync(string name, string old, string changed)
        {
            var text = await ReadTextAsync(Restricted, name);
            Assert.Equal(2, text.Split(old).Length);
            var changedText = text.Replace(old, changed, StringComparison.Ordinal);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, name), changedText, Token);
            return 1 + text.AsSpan(0, text.AsSpan().CommonPrefixLength(changedText)).Count('\n');
        }
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task AFailedCheckDoesNotPrintAPrivateValueOfTheReport(string program)
    {
        // The first line that differs has the evidence, which this report should not have.
        using var directory = new TestDirectory();
        var evidence = Load(Bundle, "replication").Request.Parent!.Evidence;
        foreach (var name in s_reports)
        {
            var text = await ReadTextAsync(Restricted, name);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, name),
                text.Replace("\"seed\": \"4101\",", $"\"evidence\": \"{evidence}\", \"seed\": \"4101\",", StringComparison.Ordinal), Token);
        }

        var result = await CheckAsync(program, directory.FullName);
        Assert.Equal(2, result.StandardOutput.Split("differs at line").Length - 1);
        Assert.DoesNotContain(evidence, result.StandardOutput + result.StandardError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CSharp, 0)]
    [InlineData(CSharp, 1)]
    [InlineData(FSharp, 0)]
    [InlineData(FSharp, 1)]
    public async Task AFailedExportLeavesTheFolderAsItWas(string program, int present)
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.FullName, s_reports[present]);
        await File.WriteAllTextAsync(path, "an earlier report", Token);

        var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, "export", Bundle, directory.FullName, "open");
        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal([path], Directory.GetFiles(directory.FullName));
        Assert.Equal("an earlier report", await File.ReadAllTextAsync(path, Token));
        Assert.DoesNotContain("Exported", result.StandardOutput, StringComparison.Ordinal);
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

    private static string CopyFiles(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var path in Directory.GetFiles(source))
        {
            File.Copy(path, Path.Combine(target, Path.GetFileName(path)));
        }

        return target;
    }

    // Runs a copy of a program without arguments, so that it reads the copies of the reports beside it.
    private static async Task<ProcessTextResult> RunCopyAsync(string program, string directory)
    {
        var path = Path.Combine(directory, program);
        if (program == CSharp)
        {
            return await SampleProgram.RunAsync(Path.ChangeExtension(path, OperatingSystem.IsWindows() ? ".exe" : null), SampleProgram.DefaultLimit, Token);
        }

        // The copied script loads the libraries from their first place.
        var samples = Path.GetDirectoryName(SampleProgram.DirectoryFor("PublicReports"))!.Replace('\\', '/');
        var text = await File.ReadAllTextAsync(path, Token);
        await File.WriteAllTextAsync(path, text.Replace("#load \"../", $"#load \"{samples}/", StringComparison.Ordinal), Token);
        return await SampleProgram.RunAsync("dotnet", SampleProgram.DefaultLimit, Token, "fsi", "--warnaserror+", "--exec", path);
    }

    // Fails if the output has a private value of the two studies.
    private static async Task<ProcessTextResult> CheckAsync(string program, string target)
    {
        var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, "check", Bundle, target, "restricted");
        Assert.Equal(1, result.ExitCode);
        Assert.All(Secrets(Load(Bundle, "original")).Concat(Secrets(Load(Bundle, "replication"))),
            secret => Assert.DoesNotContain(secret, result.StandardOutput + result.StandardError, StringComparison.OrdinalIgnoreCase));
        return result;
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
