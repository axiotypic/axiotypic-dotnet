// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tool;

internal static class OutputDirectory
{
    public static string Resolve(string? output, string command, string name)
    {
        if (output is not null)
        {
            return Path.GetFullPath(output);
        }

        // A run removes files from its output directory, even if the request later fails.
        if (name.AsSpan().ContainsAny('/', '\\', ':') || name.TrimEnd(' ', '.').Length is 0)
        {
            throw new SqlDeploymentException("The default output needs a single directory name. Give an explicit path with --output.");
        }

        return Path.GetFullPath(Path.Combine("artifacts", $"sql-{command}", name));
    }
}
