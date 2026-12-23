// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using Axiotypic.CommandLine;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary><c>status</c>: what a database's journals say has been applied to it.</summary>
internal static class StatusCommand
{
    private const int Shown = 5;

    private static readonly ResultWriter<DatabaseStatus> s_result = new() { Text = Write, Json = DatabaseStatus.JsonTypeInfo };

    public static Command Create()
    {
        var databaseName = new Option<string>("--database-name") { Description = "The database's name on the server.", Required = true };
        var json = new Option<bool>("--json") { Description = "Write every journal row as JSON." };
        var server = new ServerOptions();
        var command = new Command("status", "Show the releases and once-only steps that a database's journals say were applied.") { databaseName, json };
        server.AddTo(command);
        command.SetAction(async (parsed, cancellationToken) =>
        {
            var deployer = new SqlDeployer(await server.SettingsAsync(parsed, cancellationToken).ConfigureAwait(false));
            var status = await deployer.GetStatusAsync(
                new SqlServerTarget(server.Server(parsed), parsed.GetValue(databaseName)!, server.SignIn(parsed)), cancellationToken).ConfigureAwait(false);
            await s_result.WriteAsync(
                status, parsed.GetValue(json) ? OutputFormat.Json : OutputFormat.Text, parsed.InvocationConfiguration.Output, cancellationToken).ConfigureAwait(false);
            return ExitCodes.Permitted;
        });
        return command;
    }

    private static void Write(DatabaseStatus status, LineWriter text)
    {
        text.WriteLine($"{status.Target.DatabaseName} on {status.Target.Server}");
        if (!status.HasReleaseJournal || status.Releases.Count is 0)
        {
            text.WriteLine($"  {(status.HasReleaseJournal ? "No release has been recorded." : "It has no release journal.")}");
        }

        foreach (var release in status.Releases.Take(Shown))
        {
            text.WriteLine($"  {release.Release ?? "(no tag)"} of {release.Repository ?? "(no repository)"}, {release.AppliedAt.UtcDateTime:yyyy-MM-dd HH:mm:ss'Z'}, commit {release.Commit}");
            text.WriteLine($"    DACPAC SHA-256 {release.DacpacSha256 ?? "(not recorded)"}{(release.RunUrl is { } url ? $", {url}" : "")}");
        }

        WriteRest(text, status.Releases.Count, "release(s)");
        foreach (var step in status.Steps.Take(Shown))
        {
            text.WriteLine($"  Step {step.Id}, {step.AppliedAt.UtcDateTime:yyyy-MM-dd HH:mm:ss'Z'}");
        }

        WriteRest(text, status.Steps.Count, "step(s)");
    }

    private static void WriteRest(LineWriter text, int count, string what)
    {
        if (count > Shown)
        {
            text.WriteLine($"  and {count - Shown} earlier {what}. Use --json for all of them.");
        }
    }
}
