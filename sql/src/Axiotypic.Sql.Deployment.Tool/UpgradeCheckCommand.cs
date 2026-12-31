// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using Axiotypic.CommandLine;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary><c>upgrade-check</c>: whether a DACPAC can be published over the release before it.</summary>
internal static class UpgradeCheckCommand
{
    public static Command Create() =>
        Create((settings, request, log, token) => new SqlDeployer(settings, log).CheckUpgradeAsync(request, token));

    internal static Command Create(
        Func<SqlDeploymentSettings, UpgradeCheckRequest, TextWriter, CancellationToken, Task<DeploymentVerdict>> check,
        Func<string, CancellationToken, Task<bool>>? ask = null)
    {
        var databaseId = new Option<string>("--database-id", "--database") { Description = "The database's id. The check drops and recreates the database of this name and the settings' suffix, -upgrade-check by default.", Required = true };
        var environment = new Option<string>("--environment") { Description = "The environment whose profiles the check uses.", Required = true };
        var dacpac = new Option<string>("--dacpac") { Description = "The DACPAC to check.", Required = true };
        var previous = new Option<string?>("--previous") { Description = "The DACPAC of the release before it. Without one, the database is new." };
        var steps = new Option<string?>("--steps") { Description = "The step directory beside the SQL project, whose fixtures test each new once-only step." };
        var output = new OutputOptions("Where to write the logs, reports and verdict. Defaults to artifacts/sql-upgrade-check/<database-id>.");
        var yes = new Option<bool>("--yes") { Description = "Drop and recreate the throwaway database without asking. Required when standard input or standard error is redirected." };
        var server = new ServerOptions();
        var command = new Command("upgrade-check", "Check on a throwaway database that a DACPAC can be published over the release before it.")
        {
            databaseId, environment, dacpac, previous, steps, yes,
        };
        output.AddTo(command);
        server.AddTo(command);
        command.SetAction(async (parsed, cancellationToken) =>
        {
            var id = parsed.GetRequiredValue(databaseId);
            var (directory, log, asJson) = output.Read(parsed, id);
            var settings = await server.SettingsAsync(parsed, cancellationToken).ConfigureAwait(false);
            var host = server.Server(parsed);
            var question = $"Drop and recreate database '{id}{settings.UpgradeCheck.DatabaseSuffix}' on server '{host}'?";
            var confirmed = ask is null
                ? await Confirmation.AskAsync(parsed, question, yes, cancellationToken: cancellationToken).ConfigureAwait(false)
                : await ask(question, cancellationToken).ConfigureAwait(false);
            if (!confirmed)
            {
                return ExitCodes.Failed;
            }

            // Cancellation can arrive just as the answer does. The check also clears old files from its output directory.
            cancellationToken.ThrowIfCancellationRequested();
            var request = new UpgradeCheckRequest
            {
                DatabaseId = id,
                Environment = parsed.GetValue(environment)!,
                Server = host,
                SignIn = server.SignIn(parsed),
                DacpacPath = parsed.GetValue(dacpac)!,
                PreviousDacpacPath = parsed.GetValue(previous),
                StepDirectory = parsed.GetValue(steps),
                OutputDirectory = directory,
            };
            var verdict = await check(settings, request, log, cancellationToken).ConfigureAwait(false);
            return await Summary.WriteAsync(verdict, directory, parsed.InvocationConfiguration, asJson).ConfigureAwait(false);
        });
        return command;
    }
}
