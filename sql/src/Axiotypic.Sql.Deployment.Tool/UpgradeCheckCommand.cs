// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary><c>upgrade-check</c>: whether a DACPAC can be published over the release before it.</summary>
internal static class UpgradeCheckCommand
{
    public static Command Create()
    {
        var database = new Option<string>("--database") { Description = "The database's id. The check drops and recreates the database of this name and the settings' suffix, -upgrade-check by default.", Required = true };
        var environment = new Option<string>("--environment") { Description = "The environment whose profiles the check uses.", Required = true };
        var dacpac = new Option<string>("--dacpac") { Description = "The DACPAC to check.", Required = true };
        var previous = new Option<string?>("--previous") { Description = "The DACPAC of the release before it. Without one, the database is new." };
        var steps = new Option<string?>("--steps") { Description = "The step directory beside the SQL project, whose fixtures test each new once-only step." };
        var output = new Option<string?>("--output") { Description = "Where to write the logs, reports and verdict. Defaults to artifacts/sql-upgrade-check/<database>." };
        var server = new ServerOptions();
        var command = new Command("upgrade-check", "Check on a throwaway database that a DACPAC can be published over the release before it.")
        {
            database, environment, dacpac, previous, steps, output,
        };
        server.AddTo(command);
        command.SetAction(async (parsed, cancellationToken) =>
        {
            var directory = Path.GetFullPath(parsed.GetValue(output) ?? Path.Combine("artifacts", "sql-upgrade-check", parsed.GetValue(database)!));
            var deployer = new SqlDeployer(
                await server.SettingsAsync(parsed, cancellationToken).ConfigureAwait(false), parsed.InvocationConfiguration.Output);
            var verdict = await deployer.CheckUpgradeAsync(
                new UpgradeCheckRequest
                {
                    Database = parsed.GetValue(database)!,
                    Environment = parsed.GetValue(environment)!,
                    Server = server.Server(parsed),
                    SignIn = server.SignIn(parsed),
                    DacpacPath = parsed.GetValue(dacpac)!,
                    PreviousDacpacPath = parsed.GetValue(previous),
                    StepDirectory = parsed.GetValue(steps),
                    OutputDirectory = directory,
                },
                cancellationToken).ConfigureAwait(false);
            return await Summary.WriteAsync(verdict, directory, parsed.InvocationConfiguration).ConfigureAwait(false);
        });
        return command;
    }
}
