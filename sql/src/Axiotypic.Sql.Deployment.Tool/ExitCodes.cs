// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary>What the process says about a run. A script can tell a refusal from a failure.</summary>
internal static class ExitCodes
{
    /// <summary>Every gate passed, and the work was done.</summary>
    public const int Permitted = 0;

    /// <summary>A gate refused.</summary>
    public const int Refused = 1;

    /// <summary>The run could not reach a conclusion, or the command line was wrong.</summary>
    public const int Failed = 2;

    public static int For(DeploymentOutcome outcome) => outcome switch
    {
        DeploymentOutcome.Permitted => Permitted,
        DeploymentOutcome.Refused => Refused,
        _ => Failed,
    };
}
