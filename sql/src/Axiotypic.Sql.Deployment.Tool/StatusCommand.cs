// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.Globalization;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary><c>status</c>: what a database's journals say has been applied to it.</summary>
internal static class StatusCommand
{
    private const int Shown = 5;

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
            await (parsed.GetValue(json) ? Console.Out.WriteLineAsync(status.ToJson().AsMemory(), cancellationToken) : WriteAsync(status)).ConfigureAwait(false);
            return ExitCodes.Permitted;
        });
        return command;
    }

    private static async Task WriteAsync(DatabaseStatus status)
    {
        await Console.Out.WriteLineAsync($"{status.Target.DatabaseName} on {status.Target.Server}").ConfigureAwait(false);
        if (!status.HasReleaseJournal || status.Releases.Count is 0)
        {
            await Console.Out.WriteLineAsync(status.HasReleaseJournal ? "  No release has been recorded." : "  It has no release journal.").ConfigureAwait(false);
        }

        foreach (var release in status.Releases.Take(Shown))
        {
            await Console.Out.WriteLineAsync($"  {release.Release ?? "(no tag)"} of {release.Repository ?? "(no repository)"}, {Instant(release.AppliedAt)}, commit {release.Commit}").ConfigureAwait(false);
            await Console.Out.WriteLineAsync($"    DACPAC SHA-256 {release.DacpacSha256 ?? "(not recorded)"}{(release.RunUrl is { } url ? $", {url}" : "")}").ConfigureAwait(false);
        }

        await WriteRestAsync(status.Releases.Count, "release(s)").ConfigureAwait(false);
        foreach (var step in status.Steps.Take(Shown))
        {
            await Console.Out.WriteLineAsync($"  Step {step.Id}, {Instant(step.AppliedAt)}").ConfigureAwait(false);
        }

        await WriteRestAsync(status.Steps.Count, "step(s)").ConfigureAwait(false);
    }

    private static Task WriteRestAsync(int count, string what) =>
        count > Shown ? Console.Out.WriteLineAsync($"  and {count - Shown} earlier {what}. Use --json for all of them.") : Task.CompletedTask;

    private static string Instant(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
