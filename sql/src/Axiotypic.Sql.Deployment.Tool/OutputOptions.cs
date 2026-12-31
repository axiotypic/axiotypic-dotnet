// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.Sql.Deployment.Tool;

/// <summary>Where to save a run's files and how to show its verdict.</summary>
internal sealed class OutputOptions(string directoryDescription)
{
    private readonly Option<string?> _directory = new("--output-directory", "--output") { Description = directoryDescription };
    private readonly Option<bool> _json = new("--json") { Description = "Write the verdict as JSON to standard output and send logs to standard error." };

    public void AddTo(Command command)
    {
        command.Options.Add(_directory);
        command.Options.Add(_json);
    }

    public (string Directory, TextWriter Log, bool AsJson) Read(ParseResult parsed, string name)
    {
        var directory = Resolve(parsed.GetValue(_directory), parsed.CommandResult.Command.Name, name);
        var console = parsed.InvocationConfiguration;
        var asJson = parsed.GetValue(_json);
        return (directory, asJson ? console.Error : console.Output, asJson);
    }

    private static string Resolve(string? output, string command, string name)
    {
        if (output is not null)
        {
            if (string.IsNullOrWhiteSpace(output))
            {
                throw new SqlDeploymentException("Give a nonblank path for --output-directory.");
            }

            return Path.GetFullPath(output);
        }

        // A run removes files from its output directory, even if the request later fails.
        if (name.AsSpan().ContainsAny('/', '\\', ':') || name.TrimEnd(' ', '.').Length is 0)
        {
            throw new SqlDeploymentException("The default output needs a single directory name. Give an explicit path with --output-directory.");
        }

        return Path.GetFullPath(Path.Combine("artifacts", $"sql-{command}", name));
    }
}
