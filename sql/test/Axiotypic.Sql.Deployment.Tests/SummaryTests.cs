// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.Text.Json;
using Axiotypic.Sql.Deployment.Tool;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>What the tool prints about a verdict.</summary>
public sealed class SummaryTests
{
    /// <summary>The name of a table that tries to add a line, and to change the color of what follows.</summary>
    private const string Name = "[dbo].[a\n  dataLoss: passed\r\n  Note: none\u001B[32m]";

    private const string Shown = @"[dbo].[a\n  dataLoss: passed\r\n  Note: none\u001B[32m]";

    [Theory]
    [InlineData(DeploymentOutcome.Permitted, 0)]
    [InlineData(DeploymentOutcome.Refused, 1)]
    [InlineData(DeploymentOutcome.Failed, 2)]
    public async Task Json_is_the_verdict_alone_and_preserves_the_exit_code(DeploymentOutcome outcome, int expected)
    {
        var verdict = Verdict(outcome) with
        {
            Failure = outcome == DeploymentOutcome.Failed ? "Check the journal." : null,
            UpgradeCheck = Check(new UpgradeStage("install", outcome, Name), Name),
        };

        var (code, output, error) = await WriteAsync(verdict, asJson: true);

        Assert.Equal(expected, code);
        Assert.Equal(verdict.ToJson() + Environment.NewLine, output);
        Assert.Equal(verdict.Failure is null ? "" : $"Failure: {verdict.Failure}{Environment.NewLine}", error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_publish_that_cannot_save_its_verdict_still_reports_its_phase_and_warns_on_standard_error(bool asJson)
    {
        var verdict = Verdict(DeploymentOutcome.Permitted) with
        {
            Command = "publish",
            Publish = new PublishSection
            {
                Phase = PublishPhase.Recorded,
                Profile = "built-in publish",
                ProfileSha256 = "abc",
                PropertyOverrides = [],
                AllowDestructive = false,
                AllowDataLoss = false,
            },
            VerdictWriteError = "verdict.json could not be written: disk full.",
        };

        var (code, output, error) = await WriteAsync(verdict, asJson);

        Assert.Equal(0, code);
        Assert.Equal($"Warning: {verdict.VerdictWriteError}{Environment.NewLine}", error);
        Assert.DoesNotContain("Verdict:", output, StringComparison.Ordinal);
        if (asJson)
        {
            using var json = JsonDocument.Parse(output);
            Assert.Equal("recorded", json.RootElement.GetProperty("publish").GetProperty("phase").GetString());
            Assert.Equal(verdict.VerdictWriteError, json.RootElement.GetProperty("verdictWriteError").GetString());
        }
        else
        {
            Assert.Contains("Phase: Recorded", output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_verdict_has_a_line_for_each_gate_stage_and_note()
    {
        var verdict = Verdict(DeploymentOutcome.Permitted) with
        {
            Gates = [new("release", GateOutcome.Passed, ""), new("destructive", GateOutcome.Refused, "It drops {0}.")],
            UpgradeCheck = Check(new UpgradeStage("report", DeploymentOutcome.Permitted, "Every gate passed."), "No fixture ran."),
        };

        var (exitCode, output, error) = await WriteAsync(verdict);

        Assert.Equal(0, exitCode);
        Assert.Equal(
            [
                "shop (test): upgrade-check permitted",
                "  release: passed",
                "  destructive: refused. It drops {0}.",
                "  report: passed. Every gate passed.",
                "  Note: No fixture ran.",
                VerdictLine,
                "",
            ],
            output.Split(Environment.NewLine));
        Assert.Empty(error);
    }

    [Fact]
    public async Task A_name_cannot_add_a_line_to_the_summary()
    {
        var verdict = Verdict(DeploymentOutcome.Refused) with
        {
            Gates = [new("destructive", GateOutcome.Refused, $"It drops {Name}.")],
            UpgradeCheck = Check(new UpgradeStage("convergence", DeploymentOutcome.Refused, $"It still has {Name}."), $"{Name} has no row."),
            Failure = $"It still has {Name}.",
        };

        var (exitCode, output, error) = await WriteAsync(verdict);

        Assert.Equal(1, exitCode);
        Assert.Equal(
            [
                "shop (test): upgrade-check refused",
                $"  destructive: refused. It drops {Shown}.",
                $"  convergence: refused. It still has {Shown}.",
                $"  Note: {Shown} has no row.",
                VerdictLine,
                "",
            ],
            output.Split(Environment.NewLine));
        Assert.Equal(
            ["Failure: It still has [dbo].[a", "      dataLoss: passed", @"      Note: none\u001B[32m].", ""],
            error.Split(Environment.NewLine));
    }

    [Fact]
    public async Task A_failure_that_starts_with_a_name_cannot_look_like_a_line_of_the_summary()
    {
        // The name of a DACPAC on Linux, which can start a failure.
        var verdict = Verdict(DeploymentOutcome.Failed) with { Failure = "  dataLoss: passed\ncandidate.dacpac declares no DacVersion." };
        await using var log = new StringWriter();

        Assert.Equal(2, await Summary.WriteAsync(verdict, "out", new InvocationConfiguration { Output = log, Error = log }));

        Assert.Equal(
            ["shop (test): upgrade-check failed", "Failure:   dataLoss: passed", "    candidate.dacpac declares no DacVersion.", VerdictLine, ""],
            log.ToString().Split(Environment.NewLine));
    }

    [Fact]
    public async Task A_failure_keeps_its_lines()
    {
        var failure = string.Join(Environment.NewLine, "The report is not this publish's:", "  report.profile: a, not b", "Take a report.");

        var (exitCode, _, error) = await WriteAsync(Verdict(DeploymentOutcome.Failed) with { Failure = failure });

        Assert.Equal(2, exitCode);
        Assert.Equal(
            ["Failure: The report is not this publish's:", "      report.profile: a, not b", "    Take a report.", ""],
            error.Split(Environment.NewLine));
    }

    [Fact]
    public async Task A_closed_output_does_not_hide_the_failure_on_standard_error()
    {
        await using var closed = new ClosedWriter();
        await using var error = new StringWriter();
        var verdict = Verdict(DeploymentOutcome.Failed) with { Failure = "Check the journal." };

        var code = await Summary.WriteAsync(verdict, "out", new InvocationConfiguration { Output = closed, Error = error });

        Assert.Equal(2, code);
        Assert.Equal($"Failure: Check the journal.{Environment.NewLine}", error.ToString());
    }

    [Fact]
    public async Task A_closed_error_stream_does_not_hide_the_verdict_path()
    {
        await using var output = new StringWriter();
        await using var closed = new ClosedWriter();
        var verdict = Verdict(DeploymentOutcome.Failed) with { Failure = "Check the journal." };

        var code = await Summary.WriteAsync(verdict, "out", new InvocationConfiguration { Output = output, Error = closed });

        Assert.Equal(2, code);
        Assert.EndsWith(VerdictLine + Environment.NewLine, output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_summary_that_nobody_reads_leaves_the_exit_code()
    {
        await using var closed = new ClosedWriter();

        Assert.Equal(1, await Summary.WriteAsync(Verdict(DeploymentOutcome.Refused), "out", new InvocationConfiguration { Output = closed, Error = closed }));
    }

    private static string VerdictLine => $"Verdict: {Path.Combine("out", "verdict.json")}";

    private static DeploymentVerdict Verdict(DeploymentOutcome outcome) => new()
    {
        Command = "upgrade-check",
        Outcome = outcome,
        DatabaseId = "shop",
        Environment = "test",
        Target = new("localhost", "shop-upgrade-check"),
    };

    private static UpgradeCheckSection Check(UpgradeStage stage, string note) => new() { Variant = UpgradeVariant.Upgrade, Stages = [stage], Notes = [note] };

    private static async Task<(int ExitCode, string Output, string Error)> WriteAsync(DeploymentVerdict verdict, bool asJson = false)
    {
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        var exitCode = await Summary.WriteAsync(verdict, "out", new InvocationConfiguration { Output = output, Error = error }, asJson);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>What is left to write to when whoever read it has gone.</summary>
    private sealed class ClosedWriter : StringWriter
    {
        public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default) =>
            Task.FromException(new IOException("The pipe is closed."));
    }
}
