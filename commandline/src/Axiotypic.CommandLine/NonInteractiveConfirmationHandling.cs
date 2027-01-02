// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine;

/// <summary>
/// What <see cref="Confirmation"/> does when the user did not pass the option and the command cannot ask.
/// </summary>
public enum NonInteractiveConfirmationHandling
{
    /// <summary>Throw a <see cref="ConfirmationRequiredException"/> that names the option to pass.</summary>
    RequireExplicitYes,

    /// <summary>Do not go on, as if the user had answered no. Nothing is written, so the command should say what it skipped.</summary>
    Decline,

    /// <summary>Go on, as if the user had answered yes. Choose this only for an action that is safe without consent.</summary>
    AssumeYes,
}
