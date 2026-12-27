// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Xml.Linq;

namespace Axiotypic.Engineering;

internal static class SolutionFormatter
{
    public static int Run(string root, string[] options) => Run(root, options, arguments =>
    {
        var start = new ProcessStartInfo("dotnet", arguments) { WorkingDirectory = root };
        if (arguments[0] == "format")
        {
            start.Environment["AxiotypicFormatting"] = "true";
        }

        return Process.Run(start).ExitCode;
    });

    public static int Run(string root, string[] options, Func<string[], int> dotnet)
    {
        var projects = SolutionFile.Projects(root).Where(path => path.EndsWith(".csproj", StringComparison.Ordinal)).ToArray();
        var generators = projects.Where(path => path.EndsWith(".Generators.csproj", StringComparison.Ordinal)).ToArray();
        if (generators.Length == 0)
        {
            Console.Error.WriteLine($"No source generators found in {SolutionFile.Name}. Skipping formatting.");
            return 1;
        }

        // dotnet format loads the Debug assemblies. Without them it can add throwing implementations of
        // generated members. Leave style checks to the formatter so it can fix the generators themselves.
        var analyzers = projects.Where(path => path.EndsWith(".Analyzers.csproj", StringComparison.Ordinal));
        foreach (var project in analyzers.Concat(generators).Concat(FSharpReferences(root, projects)))
        {
            var result = dotnet(["build", project, "--configuration", "Debug", "-p:RunAnalyzers=false"]);
            if (result != 0)
            {
                return result;
            }
        }

        // If an F# project is in the workspace, Roslyn replaces the assembly reference with the project.
        // Keep the workspace to C# so both analyzer passes can run on callers of F# code.
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var filter = Path.Combine(directory.FullName, "CSharp.slnf");
            SolutionFile.WriteFilter(root, filter, projects);
            return dotnet(["format", filter, .. options]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static IEnumerable<string> FSharpReferences(string root, string[] projects)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var project in projects)
        {
            var file = Path.Combine(root, project);
            foreach (var reference in XDocument.Load(file).Descendants("ProjectReference"))
            {
                var include = (string?)reference.Attribute("Include");
                if (include?.EndsWith(".fsproj", StringComparison.Ordinal) != true
                    || string.Equals((string?)reference.Attribute("ReferenceOutputAssembly"), "false", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var path = Path.GetFullPath(include.Replace('\\', '/'), Path.GetDirectoryName(file)!);
                if (found.Add(path))
                {
                    yield return Path.GetRelativePath(root, path).Replace('\\', '/');
                }
            }
        }
    }
}
