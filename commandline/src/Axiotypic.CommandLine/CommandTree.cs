// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Completions;
using System.CommandLine.Help;
using System.CommandLine.Parsing;

namespace Axiotypic.CommandLine;

/// <summary>Goes through a tool's commands, and reads command lines with them.</summary>
internal static class CommandTree
{
    /// <summary>A command and everything below it, each once.</summary>
    public static IEnumerable<Command> All(Command root)
    {
        // Subcommands can have more than one parent, and the graph can even contain a cycle.
        var seen = new HashSet<Command>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Command>();
        pending.Push(root);
        while (pending.TryPop(out var command))
        {
            if (!seen.Add(command))
            {
                continue;
            }

            yield return command;
            foreach (var child in command.Subcommands)
            {
                pending.Push(child);
            }
        }
    }

    /// <summary>Reads a command line. A validator that cannot read a mistyped value does not hide the error in it.</summary>
    /// <remarks>
    /// System.CommandLine runs a command's validators before it reports a value that is missing or has the wrong type. A
    /// validator that asks for such a value gets an <see cref="InvalidOperationException"/>, which ends the parse. A bug in a
    /// validator can throw the same type. So parse again without the validators: if the command line is wrong even then, those
    /// errors are what the user needs. A request for help, the version or completion needs no value at all, so no exception
    /// from a validator may stop it.
    /// </remarks>
    /// <returns>The result, and whether a validator failed. Only a request for information can then run.</returns>
    public static (ParseResult Result, bool ValidatorFailed) Parse(RootCommand root, IReadOnlyList<string> args, ParserConfiguration configuration)
    {
        try
        {
            return (root.Parse(args, configuration), false);
        }
        catch (Exception exception)
        {
            var result = ParseAgain(root, () => root.Parse(args, configuration), exception);
            if (result is not null && (AsksForInformation(root, result) || (exception is InvalidOperationException && result.Errors.Count > 0)))
            {
                return (result, true);
            }

            throw;
        }
    }

    /// <summary>Reads an unfinished command line. No command runs from it, so a validator that throws does not matter.</summary>
    public static ParseResult ParseUnfinished(Command root, string line, ParserConfiguration configuration)
    {
        try
        {
            return root.Parse(line, configuration);
        }
        catch (Exception exception)
        {
            if (ParseAgain(root, () => root.Parse(line, configuration), exception) is { } result)
            {
                return result;
            }

            throw;
        }
    }

    private static ParseResult? ParseAgain(Command root, Func<ParseResult> parse, Exception first)
    {
        try
        {
            return ValidatorScope.Without(root, parse);
        }
#pragma warning disable CA1031 // A parser of the tool can throw anything. The first exception is the one to report.
        catch (Exception) when (first is not InvalidOperationException)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    /// <summary>Whether the user asked for help, the version or completion.</summary>
    /// <remarks>
    /// The action alone does not show that, because a command or another option can have the same one. An action that does
    /// not clear parse errors expects a command line that is right. Look at what the user typed, and not through the root's
    /// options: if two roots share a command, System.CommandLine finds the help option of the first one.
    /// </remarks>
    private static bool AsksForInformation(RootCommand root, ParseResult result)
    {
        if (result.Action is not { ClearsParseErrors: true } action)
        {
            return false;
        }

        for (SymbolResult? command = result.CommandResult; command is not null; command = command.Parent)
        {
            if (((CommandResult)command).Children.OfType<OptionResult>().Any(typed =>
                typed is { Implicit: false, Option: HelpOption or VersionOption } && typed.Option.Action == action))
            {
                return true;
            }
        }

        return root.Directives.Any(directive => directive is SuggestDirective && directive.Action == action && result.GetResult(directive) is not null);
    }
}
