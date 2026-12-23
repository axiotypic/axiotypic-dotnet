// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary><c>publish</c>: publishes a release that was reviewed, and records it in the database.</summary>
internal static class PublishCommand
{
    public static Command Create()
    {
        var database = new Option<string>("--database") { Description = "The database's id, which names its DACPAC in the bundle.", Required = true };
        var environment = new Option<string>("--environment") { Description = "The environment, which selects the profile.", Required = true };
        var databaseName = new Option<string>("--database-name") { Description = "The database's name on the server. It must exist.", Required = true };
        var reviewed = new Option<string>("--reviewed") { Description = "The output directory of the report that was reviewed.", Required = true };
        var allowDestructive = new Option<bool>("--allow-destructive") { Description = "Allow drops and table rebuilds, as the reviewed report did." };
        var allowDataLoss = new Option<bool>("--allow-data-loss") { Description = "Allow the data loss that the reviewed report did." };
        var runUrl = new Option<string?>("--run-url") { Description = "The URL of the run that publishes, for the journal." };
        var output = new Option<string?>("--output") { Description = "Where to write the logs, reports and verdict. Defaults to artifacts/sql-publish/<database>-<environment>." };
        var server = new ServerOptions();
        var release = new ReleaseOptions(required: true);
        var command = new Command("publish", "Publish a reviewed release to a database, and record it there.")
        {
            database, environment, databaseName, reviewed, allowDestructive, allowDataLoss, runUrl, output,
        };
        release.AddTo(command);
        server.AddTo(command);
        command.SetAction(async (parsed, cancellationToken) =>
        {
            var directory = Path.GetFullPath(
                parsed.GetValue(output) ?? Path.Combine("artifacts", "sql-publish", $"{parsed.GetValue(database)}-{parsed.GetValue(environment)}"));
            var deployer = new SqlDeployer(
                await server.SettingsAsync(parsed, cancellationToken).ConfigureAwait(false), parsed.InvocationConfiguration.Output);
            var verdict = await deployer.PublishAsync(
                new PublishRequest
                {
                    Database = parsed.GetValue(database)!,
                    Environment = parsed.GetValue(environment)!,
                    Target = new SqlServerTarget(server.Server(parsed), parsed.GetValue(databaseName)!, server.SignIn(parsed)),
                    Release = release.Read(parsed)!,
                    ReviewedDirectory = parsed.GetValue(reviewed)!,
                    AllowDestructive = parsed.GetValue(allowDestructive),
                    AllowDataLoss = parsed.GetValue(allowDataLoss),
                    RunUrl = parsed.GetValue(runUrl),
                    OutputDirectory = directory,
                },
                cancellationToken).ConfigureAwait(false);
            return await Summary.WriteAsync(verdict, directory, parsed.InvocationConfiguration).ConfigureAwait(false);
        });
        return command;
    }
}
