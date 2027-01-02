// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using Axiotypic.CommandLine;
using Axiotypic.Content;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary><c>status</c>: what a database's journals say has been applied to it.</summary>
internal static class StatusCommand
{
    private const int Shown = 5;

    private const string UtcFormat = "yyyy-MM-dd HH:mm:ss'Z'";

    private static readonly ResultWriter<DatabaseStatus> s_preview = new()
    {
        Content = (status, options) => ResultContent.Lines(Preview(status, options)),
    };

    private static readonly ResultWriter<DatabaseStatus> s_report = new()
    {
        Content = Describe,
        Json = DatabaseStatus.JsonTypeInfo,
    };

    internal static Task WriteAsync(DatabaseStatus status, OutputFormat format, TextWriter output, CancellationToken cancellationToken)
    {
        var writer = format == OutputFormat.Text ? s_preview : s_report;
        return writer.WriteAsync(status, format, output, cancellationToken);
    }

    public static Command Create()
    {
        var databaseName = new Option<string>("--database-name") { Description = "The database's name on the server.", Required = true };
        var output = s_report.CreateOption(OutputFormat.Text);
        var json = new Option<bool>("--json") { Description = "Write every journal row as JSON. Same as --output json." };
        var server = new ServerOptions();
        var command = new Command("status", "Show the releases and once-only steps that a database's journals say were applied.")
        {
            databaseName,
            output,
            json,
        };
        server.AddTo(command);
        command.Validators.Add(result =>
        {
            // Command validators run before the options report missing, repeated or unknown values.
            if (result.GetResult(output) is { Implicit: false, Tokens: [var value] }
                && OutputFormat.TryParse(value.Value, out var format) && s_report.Supports(format) && format != OutputFormat.Json
                && result.GetResult(json) is { Tokens.Count: <= 1 } flag && flag.GetValueOrDefault<bool>())
            {
                result.AddError($"--json conflicts with --output {format}. Choose one format.");
            }
        });
        command.SetAction(async (parsed, cancellationToken) =>
        {
            var deployer = new SqlDeployer(await server.SettingsAsync(parsed, cancellationToken).ConfigureAwait(false));
            var status = await deployer.GetStatusAsync(
                new SqlServerTarget(server.Server(parsed), parsed.GetValue(databaseName)!, server.SignIn(parsed)), cancellationToken).ConfigureAwait(false);
            var format = parsed.GetValue(json) ? OutputFormat.Json : parsed.GetRequiredValue(output);
            await WriteAsync(status, format, parsed.InvocationConfiguration.Output, cancellationToken).ConfigureAwait(false);
            return ExitCodes.Permitted;
        });
        return command;
    }

    internal static RichContent Describe(DatabaseStatus status, ContentOptions options) =>
        RichContent.Create(
            new HeadingBlock(1, $"{status.Target.DatabaseName} on {status.Target.Server}"),
            new HeadingBlock(2, "Releases"),
            Journal(options, status.Releases, status.HasReleaseJournal ? "No release has been recorded." : "It has no release journal.",
                new("Release", release => release.Tag ?? "(no tag)"),
                new("Repository", release => release.Repository ?? "(no repository)"),
                new("Applied (UTC)", release => release.AppliedAt.UtcDateTime) { Format = UtcFormat },
                new("Commit", release => release.Commit),
                new("DACPAC SHA-256", release => release.DacpacSha256 ?? "(not recorded)"),
                new("Run URL", release => release.RunUrl)),
            new HeadingBlock(2, "Once-only steps"),
            Journal(options, status.Steps, status.HasStepJournal ? "No step has been recorded." : "It has no step journal.",
                new("Step", step => step.Id),
                new("Side", step => step.Side),
                new("Applied (UTC)", step => step.AppliedAt.UtcDateTime) { Format = UtcFormat },
                new("Applied by", step => step.AppliedBy),
                new("DACPAC version", step => step.DacpacVersion),
                new("Script hash", step => step.ScriptHash)));

    private static TableBlock Journal<TRow>(ContentOptions options, IReadOnlyList<TRow> rows, string empty, params ContentColumn<TRow>[] columns)
    {
        // Both journals list the newest entries first.
        var shown = Math.Min(rows.Count, options.MaxRows ?? rows.Count);
        return new TableBlock(TableBlock.Create(options, rows.Take(shown), columns))
        {
            EmptyText = empty,
            OmittedRows = shown < rows.Count ? new OmittedRows(shown, rows.Count - shown) : null,
        };
    }

    private static IEnumerable<RichText> Preview(DatabaseStatus status, ContentOptions options)
    {
        yield return options.Text($"{status.Target.DatabaseName} on {status.Target.Server}");
        if (!status.HasReleaseJournal || status.Releases.Count is 0)
        {
            yield return options.Text($"  {(status.HasReleaseJournal ? "No release has been recorded." : "It has no release journal.")}");
        }

        foreach (var release in status.Releases.Take(Shown))
        {
            yield return options.Text($"  {release.Tag ?? "(no tag)"} of {release.Repository ?? "(no repository)"}, {release.AppliedAt.UtcDateTime:yyyy-MM-dd HH:mm:ss'Z'}, commit {release.Commit}");
            yield return options.Text($"    DACPAC SHA-256 {release.DacpacSha256 ?? "(not recorded)"}{(release.RunUrl is { } url ? $", {url}" : "")}");
        }

        if (status.Releases.Count > Shown)
        {
            yield return options.Text($"  and {status.Releases.Count - Shown} earlier release(s). Use --json for all of them.");
        }

        foreach (var step in status.Steps.Take(Shown))
        {
            yield return options.Text($"  Step {step.Id}, {step.AppliedAt.UtcDateTime:yyyy-MM-dd HH:mm:ss'Z'}");
        }

        if (status.Steps.Count > Shown)
        {
            yield return options.Text($"  and {status.Steps.Count - Shown} earlier step(s). Use --json for all of them.");
        }
    }
}
