// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary>
/// Writes a verdict for a person to read. The exit code is the verdict's even when nobody reads it: a pipeline must not
/// take a publish that landed for one that failed because its log was closed.
/// </summary>
internal static class Summary
{
    public static async Task<int> WriteAsync(DeploymentVerdict verdict, string output)
    {
        try
        {
            await WriteTextAsync(verdict, output).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // There is nowhere left to say so.
        }

        return ExitCodes.For(verdict.Outcome);
    }

    private static async Task WriteTextAsync(DeploymentVerdict verdict, string output)
    {
        await Console.Out.WriteLineAsync($"{verdict.Database} ({verdict.Environment}): {verdict.Command} {Name(verdict.Outcome)}").ConfigureAwait(false);
        foreach (var gate in verdict.Gates)
        {
            await WriteLineAsync(gate.Name, gate.Outcome is GateOutcome.Passed ? "passed" : "refused", gate.Message).ConfigureAwait(false);
        }

        foreach (var stage in verdict.UpgradeCheck?.Stages ?? [])
        {
            await WriteLineAsync(stage.Name, stage.Outcome is DeploymentOutcome.Permitted ? "passed" : Name(stage.Outcome), stage.Message).ConfigureAwait(false);
        }

        foreach (var note in verdict.UpgradeCheck?.Notes ?? [])
        {
            await Console.Out.WriteLineAsync($"  Note: {note}").ConfigureAwait(false);
        }

        if (verdict.Failure is { } failure)
        {
            await Console.Error.WriteLineAsync(failure).ConfigureAwait(false);
        }

        await Console.Out.WriteLineAsync($"Verdict: {Path.Combine(output, "verdict.json")}").ConfigureAwait(false);
    }

    private static Task WriteLineAsync(string name, string outcome, string message) =>
        Console.Out.WriteLineAsync($"  {name}: {outcome}{(message.Length > 0 ? $". {message}" : "")}");

    private static string Name(DeploymentOutcome outcome) => outcome switch
    {
        DeploymentOutcome.Permitted => "permitted",
        DeploymentOutcome.Refused => "refused",
        _ => "failed",
    };
}
