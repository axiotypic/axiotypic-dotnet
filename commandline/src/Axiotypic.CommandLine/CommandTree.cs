// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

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
    /// errors are what the user needs.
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
            catch (InvalidOperationException)
            {
                var result = ParseWithoutValidators(root, args, configuration);
                if (result.Errors.Count == 0)
                {
                    throw;
                }

                return result;
            }
        }
    }

    private static ParseResult ParseWithoutValidators(RootCommand root, IReadOnlyList<string> args, ParserConfiguration configuration)
    {
        var restore = new List<Action>();
        try
        {
            foreach (var command in All(root))
            {
                Remove(command.Validators);
                foreach (var option in command.Options)
                {
                    Remove(option.Validators);
                }

                foreach (var argument in command.Arguments)
                {
                    Remove(argument.Validators);
                }
            }

            return root.Parse(args, configuration);
        }
        finally
        {
            restore.ForEach(action => action());
        }

        void Remove<T>(List<Action<T>> validators)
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
}
