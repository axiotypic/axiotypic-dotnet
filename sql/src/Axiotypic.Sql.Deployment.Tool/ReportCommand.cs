// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary><c>report</c>: what a publish would do to a database, and whether the gates would let it.</summary>
internal static class ReportCommand
{
    public static Command Create()
    {
        var databaseId = new Option<string>("--database-id", "--database") { Description = "The database's id, which names its DACPAC in a bundle.", Required = true };
        var environment = new Option<string>("--environment") { Description = "The environment, which selects the profile.", Required = true };
        var databaseName = new Option<string>("--database-name") { Description = "The database's name on the server.", Required = true };
        var dacpac = new Option<string?>("--dacpac") { Description = "The DACPAC to report on. Give this or a release. Only a report on a release can be published." };
        var allowDestructive = new Option<bool>("--allow-destructive") { Description = "Allow drops and table rebuilds." };
        var allowDataLoss = new Option<bool>("--allow-data-loss") { Description = "Allow new column types, columns made NOT NULL and declared column retirements." };
        var output = new OutputOptions("Where to write the report, script and verdict. Defaults to artifacts/sql-report/<database-id>-<environment>.");
        var server = new ServerOptions();
        var release = new ReleaseOptions(dacpac);
        var command = new Command("report", "Report what a publish would do to a database, and evaluate the gates.")
        {
            databaseId, environment, databaseName, dacpac, allowDestructive, allowDataLoss,
        };
        output.AddTo(command);
        release.AddTo(command);
        server.AddTo(command);
        command.SetAction(async (parsed, cancellationToken) =>
        {
            var id = parsed.GetRequiredValue(databaseId);
            var environmentName = parsed.GetRequiredValue(environment);
            var (directory, log, asJson) = output.Read(parsed, $"{id}-{environmentName}");
            var deployer = new SqlDeployer(await server.SettingsAsync(parsed, cancellationToken).ConfigureAwait(false), log);
            var verdict = await deployer.ReportAsync(
                new ReportRequest
                {
                    DatabaseId = id,
                    Environment = environmentName,
                    Target = new SqlServerTarget(server.Server(parsed), parsed.GetValue(databaseName)!, server.SignIn(parsed)),
                    DacpacPath = parsed.GetValue(dacpac),
                    Release = release.Read(parsed),
                    AllowDestructive = parsed.GetValue(allowDestructive),
                    AllowDataLoss = parsed.GetValue(allowDataLoss),
                    OutputDirectory = directory,
                },
                cancellationToken).ConfigureAwait(false);
            return await Summary.WriteAsync(verdict, directory, parsed.InvocationConfiguration, asJson).ConfigureAwait(false);
        });
        return command;
    }
}
