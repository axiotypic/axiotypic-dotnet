// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using Axiotypic.Sql.Deployment;
using Axiotypic.Sql.Deployment.Tool;

var root = new RootCommand("Reviews and publishes SQL Server DACPACs.")
{
    ReportCommand.Create(),
    PublishCommand.Create(),
    UpgradeCheckCommand.Create(),
    StatusCommand.Create(),
};

try
{
    var parsed = root.Parse(args);

    // The default exit code for a bad command line is 1, which here means that a gate refused.
    if (parsed.Errors.Count > 0)
    {
        foreach (var error in parsed.Errors)
        {
            await Console.Error.WriteLineAsync(error.Message).ConfigureAwait(false);
        }

        return ExitCodes.Failed;
    }

    // A termination signal cancels the command. A publish that has landed must still be confirmed and recorded, which
    // takes longer than the two seconds that a command has by default.
    return await parsed.InvokeAsync(new InvocationConfiguration
    {
        ProcessTerminationTimeout = TimeSpan.FromMinutes(5),
        EnableDefaultExceptionHandler = false,
    }).ConfigureAwait(false);
}
catch (SqlDeploymentException exception)
{
    await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
    return ExitCodes.Failed;
}
catch (OperationCanceledException)
{
    await Console.Error.WriteLineAsync("Canceled.").ConfigureAwait(false);
    return ExitCodes.Failed;
}
#pragma warning disable CA1031 // The process boundary: whatever escaped, the run failed.
catch (Exception exception)
#pragma warning restore CA1031
{
    await Console.Error.WriteLineAsync($"axiotypic-sql failed: {exception.GetType().Name}: {exception.Message}").ConfigureAwait(false);
    return ExitCodes.Failed;
}
