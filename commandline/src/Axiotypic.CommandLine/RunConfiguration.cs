// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.CommandLine;

/// <summary>What one run is given, and what <see cref="ObservedAction"/> sees of it.</summary>
internal sealed class RunConfiguration : InvocationConfiguration
{
    /// <summary>How long the command has to end after a cancellation.</summary>
    public required TimeSpan CancellationTimeout { get; init; }

    /// <summary>The token that the caller gave. A signal does not cancel it.</summary>
    public required CancellationToken CallerToken { get; init; }

    /// <summary>
    /// Ends when System.CommandLine has a task to wait for. If a signal came before that, a second one would end the
    /// process.
    /// </summary>
    public TaskCompletionSource HasTask { get; } = new();

    /// <summary>The token that the command got. A signal cancels it, and so does the caller's.</summary>
    public CancellationToken Token { get; set; }

    /// <summary>The command, unless its action is synchronous.</summary>
    public Task<int>? Command { get; set; }

    /// <summary>Ends when the command has ended, or has had its time after a cancellation.</summary>
    public TaskCompletionSource IsOver { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether a signal canceled the command, and not the caller.</summary>
    public bool HasSignal { get; set; }
}
