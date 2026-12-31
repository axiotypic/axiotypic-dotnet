// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Invocation;
using System.Globalization;

namespace Axiotypic.CommandLine;

/// <summary>
/// Completes a command line without the validators. System.CommandLine parses the unfinished line inside its action, and a
/// validator that reads a value which is not there yet would throw.
/// </summary>
internal sealed class CompletingAction(RootCommand root, SynchronousCommandLineAction action) : SynchronousCommandLineAction
{
    public override bool Terminating => action.Terminating;

    public override bool ClearsParseErrors => action.ClearsParseErrors;

    public override int Invoke(ParseResult parseResult)
    {
        var configuration = parseResult.InvocationConfiguration;
        var output = configuration.Output;
        // Other runs cannot parse while the validators are away. Do not make them wait for the output too.
        using var completions = new StringWriter(CultureInfo.InvariantCulture) { NewLine = output.NewLine };
        configuration.Output = completions;
        try
        {
            var exitCode = CommandTree.WithoutValidators(root, () => action.Invoke(parseResult));
            output.Write(completions.ToString());
            return exitCode;
        }
        finally
        {
            configuration.Output = output;
        }
    }
}
