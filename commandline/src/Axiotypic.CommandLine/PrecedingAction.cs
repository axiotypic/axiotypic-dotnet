// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Invocation;

namespace Axiotypic.CommandLine;

/// <summary>
/// Runs a synchronous action of an option or a directive that comes before the command. If the caller canceled meanwhile,
/// it throws, so that System.CommandLine starts nothing else. <see cref="ObservedAction"/> does so for an asynchronous one.
/// </summary>
internal sealed class PrecedingAction(SynchronousCommandLineAction action) : SynchronousCommandLineAction
{
    public override bool Terminating => action.Terminating;

    public override bool ClearsParseErrors => action.ClearsParseErrors;

    public override int Invoke(ParseResult parseResult)
    {
        var exitCode = action.Invoke(parseResult);
        (parseResult.InvocationConfiguration as RunConfiguration)?.CallerToken.ThrowIfCancellationRequested();
        return exitCode;
    }
}
