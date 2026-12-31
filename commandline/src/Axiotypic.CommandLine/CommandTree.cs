// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Completions;
using System.CommandLine.Help;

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
    public static ParseResult Parse(RootCommand root, IReadOnlyList<string> args, ParserConfiguration configuration)
    {
        // Runs can overlap, even those of two runners with the same commands. None may parse while the validators are away.
        lock (root)
        {
            try
            {
                return root.Parse(args, configuration);
            }
            catch (Exception exception)
            {
                ParseResult? result = null;
                try
                {
                    result = WithoutValidators(root, () => root.Parse(args, configuration));
                }
#pragma warning disable CA1031 // A parser of the tool can throw anything. The first exception is the one to report.
                catch (Exception) when (exception is not InvalidOperationException)
#pragma warning restore CA1031
                {
                }

                if (result is not null && (IsInformation(root, result) || (exception is InvalidOperationException && result.Errors.Count > 0)))
                {
                    return result;
                }

                throw;
            }
        }
    }

    /// <summary>Whether the command line asks for help, the version or completion, and so runs no command.</summary>
    private static bool IsInformation(RootCommand root, ParseResult result) => result.Action is { } action
        && (All(root).SelectMany(command => command.Options).Any(option => option is HelpOption or VersionOption && option.Action == action)
            || root.Directives.Any(directive => directive is SuggestDirective && directive.Action == action));

    /// <summary>Calls a function that parses, while the validators are away. No other run can parse until it returns.</summary>
    public static T WithoutValidators<T>(RootCommand root, Func<T> parse)
    {
        lock (root)
        {
            var restore = new List<Action>();
            try
            {
                foreach (var command in All(root))
                {
                    Remove(command.Validators, restore);
                    foreach (var option in command.Options)
                    {
                        // The validator of this one refuses other arguments and reads no value.
                        if (option is not VersionOption)
                        {
                            Remove(option.Validators, restore);
                        }
                    }

                    foreach (var argument in command.Arguments)
                    {
                        Remove(argument.Validators, restore);
                    }
                }

                return parse();
            }
            finally
            {
                restore.ForEach(action => action());
            }
        }
    }

    private static void Remove<T>(List<Action<T>> validators, List<Action> restore)
    {
        // Commands can share an option or an argument. The second look at one finds nothing to remove.
        if (validators.Count > 0)
        {
            var removed = validators.ToArray();
            restore.Add(() => validators.AddRange(removed));
            validators.Clear();
        }
    }
}
