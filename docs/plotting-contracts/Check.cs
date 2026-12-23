#!/usr/bin/env -S dotnet --
#:include DesignPage.cs
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Compiles the C# and F# examples on the design pages and in the Plot README against the signatures in this directory, with warnings as
// errors. It reads the code blocks from the pages, so the examples have no second copy. An error names the page and
// line. It needs the SDK that global.json names, and it runs nothing that it compiles.

using System.Diagnostics;
using Axiotypic.Engineering;

// CI maps [CallerFilePath] to /_/, so ask the SDK where this file is.
var contracts = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var docs = Path.GetFullPath(Path.Combine(contracts, "..")).Replace('\\', '/');
string[] pages = ["typography.md", "drawing.md", "plotting-api.md", "../plot/src/Axiotypic.Plot/README.md"];

try
{
    foreach (var language in ExampleLanguage.All)
    {
        var target = Path.Combine(contracts, language.Project, "obj", "examples");
        if (Directory.Exists(target))
        {
            Directory.Delete(target, recursive: true);
        }

        Directory.CreateDirectory(target);
        foreach (var name in pages)
        {
            var page = DesignPage.Read($"{docs}/{name}");
            var examples = page.WriteExamples(language);
            Console.WriteLine($"{name}: {examples.Count} {language.Fence} examples");
            if (name == "plotting-api.md")
            {
                examples.Add(page.WriteInputPaths(language, out var count));
                Console.WriteLine($"{name}: {count} {language.Fence} input paths");
            }

            foreach (var example in examples)
            {
                File.WriteAllText(Path.Combine(target, example.FileName), example.Text);
            }
        }
    }
}
catch (InvalidDataException exception)
{
    Console.Error.WriteLine($"error: {exception.Message}");
    return 1;
}

// The F# project references the C# one, so this compiles both.
using var build = Process.Start("dotnet", ["build", Path.Combine(contracts, "FSharp"), "--configuration", "Release"]);
build.WaitForExit();
if (build.ExitCode != 0)
{
    Console.Error.WriteLine("error: The examples do not compile.");
}

return build.ExitCode;
