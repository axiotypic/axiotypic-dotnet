// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine;

/// <summary>
/// A command needs the user's consent and cannot ask for it, because input or error is redirected.
/// </summary>
/// <remarks>
/// <see cref="CommandLineRunner"/> shows only the message, which names the option to pass. The exit code is
/// <see cref="CommandLineRunner.FailureExitCode"/>.
/// </remarks>
public sealed class ConfirmationRequiredException : InvalidOperationException
{
    /// <summary>Initializes an exception.</summary>
    /// <param name="message">What the user can do instead.</param>
    public ConfirmationRequiredException(string message)
        : base(message)
    {
    }
}
