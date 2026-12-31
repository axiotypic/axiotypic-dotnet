// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Parsing;

namespace Axiotypic.CommandLine;

/// <summary>Parses one command line without its validators.</summary>
/// <remarks>
/// Another run can parse with the same commands at any time, even with another root, so no validator may ever be missing from
/// them. Each validator is instead wrapped in one that still calls it, unless it is asked about the very command line that a
/// scope belongs to. The wrappers stay, as the actions of <see cref="ObservedAction"/> do.
/// </remarks>
internal sealed class ValidatorScope
{
    private static readonly Lock s_gate = new();

    // System.CommandLine's own check that the version has no other arguments. It reads no value. Every instance has the same one.
    private static readonly Action<OptionResult>[] s_versionValidators = [.. new VersionOption().Validators];

    // A parse stays on its thread. Code of the tool that it calls can use others, and they keep their validators.
    [ThreadStatic]
    private static ValidatorScope? s_current;

    private SymbolResult? _root;

    /// <summary>Calls a function that parses one command line, and ignores the validators for that one only.</summary>
    public static ParseResult Without(Command root, Func<ParseResult> parse)
    {
        lock (s_gate)
        {
            foreach (var command in CommandTree.All(root))
            {
                Wrap(command.Validators);
                if (command.Validators.Count == 0)
                {
                    command.Validators.Add(new Validator<CommandResult>(_ => { }).Validate);
                }

                foreach (var option in command.Options)
                {
                    Wrap(option.Validators);
                }

                foreach (var argument in command.Arguments)
                {
                    Wrap(argument.Validators);
                }
            }
        }

        var previous = s_current;
        s_current = new();
        try
        {
            return parse();
        }
        finally
        {
            s_current = previous;
        }
    }

    private static void Wrap<T>(List<Action<T>> validators)
        where T : SymbolResult
    {
        for (var i = 0; i < validators.Count; i++)
        {
            var own = validators[i];
            if (own.Target is not Validator<T> && !(own is Action<OptionResult> option && s_versionValidators.Contains(option)))
            {
                // Another thread sees the validator or its wrapper here, and never neither.
                validators[i] = new Validator<T>(own).Validate;
            }
        }
    }

    /// <summary>Whether a result is from the command line that this scope is for.</summary>
    /// <remarks>
    /// A parser of the tool can parse another command line on the same thread. The validators of the innermost command run
    /// before any code of the tool, and each command has one, so the first result is always from the right command line.
    /// </remarks>
    private bool Has(SymbolResult result)
    {
        while (result.Parent is { } parent)
        {
            result = parent;
        }

        _root ??= result;
        return ReferenceEquals(_root, result);
    }

    private sealed class Validator<T>(Action<T> own)
        where T : SymbolResult
    {
        public void Validate(T result)
        {
            if (s_current?.Has(result) != true)
            {
                own(result);
            }
        }
    }
}
