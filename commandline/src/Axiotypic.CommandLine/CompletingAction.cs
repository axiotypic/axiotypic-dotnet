// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Completions;
using System.CommandLine.Invocation;
using System.CommandLine.Parsing;
using System.Globalization;

namespace Axiotypic.CommandLine;

/// <summary>
/// Completes a command line even if a validator throws. System.CommandLine's own action parses the unfinished line, and a
/// validator that reads a value which is not there yet would end it. This does the same in two steps, so that the tool's
/// completion sources run after the parse, with every validator in force.
/// </summary>
internal sealed class CompletingAction(SuggestDirective directive, SynchronousCommandLineAction action) : SynchronousCommandLineAction
{
    public override bool Terminating => action.Terminating;

    public override bool ClearsParseErrors => action.ClearsParseErrors;

    /// <summary>Whether an action is System.CommandLine's own. One of the tool can do something else.</summary>
    public static bool CanReplace(SynchronousCommandLineAction action) => action.GetType().Assembly == typeof(SuggestDirective).Assembly;

    public override int Invoke(ParseResult parseResult)
    {
        if (parseResult.InvocationConfiguration is not RunConfiguration run)
        {
            return action.Invoke(parseResult);
        }

        // The shell gives the position of the cursor in the directive and the line as the last argument.
        var position = parseResult.GetResult(directive)?.Values.SingleOrDefault();
        var line = parseResult.Tokens.LastOrDefault(token => token.Type != TokenType.Directive)?.Value ?? "";
        var unfinished = CommandTree.ParseUnfinished(parseResult.RootCommandResult.Command, line, parseResult.Configuration);
        var completions = unfinished.GetCompletions(string.IsNullOrEmpty(position) ? 0 : int.Parse(position, CultureInfo.InvariantCulture));
        run.Output.WriteLine(string.Join(Environment.NewLine, completions));
        return 0;
    }
}
