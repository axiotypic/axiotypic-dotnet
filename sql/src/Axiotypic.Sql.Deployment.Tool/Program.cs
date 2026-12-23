// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using Axiotypic.CommandLine;
using Axiotypic.Sql.Deployment;
using Axiotypic.Sql.Deployment.Tool;

var root = new RootCommand("Reviews and publishes SQL Server DACPACs.")
{
    ReportCommand.Create(),
    PublishCommand.Create(),
    UpgradeCheckCommand.Create(),
    StatusCommand.Create(),
};

return await new CommandLineRunner(root)
{
    ParseErrorExitCode = ExitCodes.Failed,
    FailureExitCode = ExitCodes.Failed,
    CancellationExitCode = ExitCodes.Failed,
    IsExpected = exception => exception is SqlDeploymentException,
    // A publish that has landed must still be confirmed and recorded after a signal.
    CancellationTimeout = TimeSpan.FromMinutes(5),
    // The tool has always read them, because System.CommandLine does unless it is told not to.
    AllowsResponseFiles = true,
}.RunAsync(args).ConfigureAwait(false);
