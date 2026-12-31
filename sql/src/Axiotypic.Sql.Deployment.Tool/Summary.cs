// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using Axiotypic.CommandLine;
using Axiotypic.Content;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary>
/// Writes the verdict as text or JSON. A closed output stream must not change the exit code of a completed publish.
/// </summary>
/// <remarks>
/// Messages quote the names of objects, which can hold line breaks and other control characters. No name can add a line that
/// looks like one of the summary's.
/// </remarks>
internal static class Summary
{
    private static readonly ResultWriter<DeploymentVerdict> s_verdict = new()
    {
        Content = (verdict, options) => ResultContent.Lines(Verdict(verdict, options)),
        Json = DeploymentVerdict.JsonTypeInfo,
    };

    private static readonly ResultWriter<string> s_failure = new()
    {
        Content = (failure, options) => ResultContent.Lines(Failure(failure, options)),
    };

    private static readonly ResultWriter<string> s_message = new()
    {
        Content = (message, options) => options.GetContent(options.Text(message)),
    };

    public static async Task<int> WriteAsync(DeploymentVerdict verdict, string directory, InvocationConfiguration console, bool asJson = false)
    {
        await TryWriteAsync(s_verdict, verdict, asJson ? OutputFormat.Json : OutputFormat.Text, console.Output).ConfigureAwait(false);
        if (verdict.Failure is { } failure)
        {
            await TryWriteAsync(s_failure, failure, OutputFormat.Text, console.Error).ConfigureAwait(false);
        }

        if (verdict.VerdictWriteError is { } warning)
        {
            await TryWriteAsync(s_message, $"Warning: {warning}", OutputFormat.Text, console.Error).ConfigureAwait(false);
        }
        else if (!asJson)
        {
            await TryWriteAsync(s_message, $"Verdict: {Path.Combine(directory, "verdict.json")}", OutputFormat.Text, console.Output).ConfigureAwait(false);
        }

        return ExitCodes.For(verdict.Outcome);
    }

    private static async Task TryWriteAsync<T>(ResultWriter<T> writer, T value, OutputFormat format, TextWriter output)
    {
        try
        {
            await writer.WriteAsync(value, format, output).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The other stream may still be open, especially when standard output goes to a pipe.
        }
    }

    private static IEnumerable<RichText> Verdict(DeploymentVerdict verdict, ContentOptions options)
    {
        yield return options.Text($"{verdict.DatabaseId} ({verdict.Environment}): {verdict.Command} {Name(verdict.Outcome)}");
        if (verdict.Command == "publish")
        {
            yield return options.Text($"  Phase: {verdict.Publish?.Phase.ToString() ?? "none"}");
        }

        foreach (var gate in verdict.Gates)
        {
            yield return Check(gate.Name, gate.Outcome is GateOutcome.Passed ? "passed" : "refused", gate.Message);
        }

        foreach (var stage in verdict.UpgradeCheck?.Stages ?? [])
        {
            yield return Check(stage.Name, stage.Outcome is DeploymentOutcome.Permitted ? "passed" : Name(stage.Outcome), stage.Message);
        }

        foreach (var note in verdict.UpgradeCheck?.Notes ?? [])
        {
            yield return options.Text($"  Note: {note}");
        }

        RichText Check(string name, string outcome, string message) =>
            options.Text($"  {name}: {outcome}{(message.Length > 0 ? $". {message}" : "")}");
    }

    /// <summary>
    /// Some failures list what is wrong on lines of their own. A failure can start with the name of a file, and any of its
    /// lines can come from a name. So the first line has a prefix, and each other has a deeper indent than a line of the
    /// summary.
    /// </summary>
    private static IEnumerable<RichText> Failure(string failure, ContentOptions options)
    {
        var lines = failure.Split(["\r\n", "\n"], StringSplitOptions.None);
        yield return options.Text($"Failure: {lines[0]}");
        foreach (var line in lines.Skip(1))
        {
            yield return options.Text($"    {line}");
        }
    }

    private static string Name(DeploymentOutcome outcome) => outcome switch
    {
        DeploymentOutcome.Permitted => "permitted",
        DeploymentOutcome.Refused => "refused",
        _ => "failed",
    };
}
