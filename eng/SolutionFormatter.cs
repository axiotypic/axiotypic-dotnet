// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;

namespace Axiotypic.Engineering;

internal static class SolutionFormatter
{
    public static int Run(string root, string[] options, Func<string[], int> dotnet)
    {
        const string solution = "Axiotypic.slnx";
        var generators = XDocument.Load(Path.Combine(root, solution)).Descendants("Project")
            .Attributes("Path")
            .Select(path => path.Value)
            .Where(path => path.EndsWith(".Generators.csproj", StringComparison.Ordinal))
            .ToArray();
        if (generators.Length == 0)
        {
            Console.Error.WriteLine($"No source generators found in {solution}. Skipping formatting.");
            return 1;
        }

        // dotnet format loads the Debug assemblies. Without them it can add throwing implementations of
        // generated members. Leave style checks to the formatter so it can fix the generators themselves.
        foreach (var project in generators)
        {
            var result = dotnet(["build", project, "--configuration", "Debug", "-p:RunAnalyzers=false"]);
            if (result != 0)
            {
                return result;
            }
        }

        return dotnet(["format", solution, .. options]);
    }
}
