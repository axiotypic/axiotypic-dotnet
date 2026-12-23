// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.CommandLine;

/// <summary>What one run is given, and what <see cref="ObservedAction"/> sees of it.</summary>
internal sealed class RunConfiguration : InvocationConfiguration
{
    /// <summary>
    /// Ends when System.CommandLine has the task of the command. After a signal it waits only for a task that it has, and a
    /// second signal would end the process.
    /// </summary>
    public TaskCompletionSource HasTask { get; } = new();

    /// <summary>The token that the command got. A signal cancels it.</summary>
    public CancellationToken Token { get; set; }

    /// <summary>The command, unless its action is synchronous.</summary>
    public Task<int>? Command { get; set; }
}
